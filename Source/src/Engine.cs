using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TkaScribe;
internal sealed class Engine : IAsyncDisposable
{
    readonly Guid session=Guid.NewGuid();
    IFrameQueue[] queues=[NewQueue(),NewQueue()];
    internal static FrameQueue NewQueue()=>new(16000*QueueSeconds,QueueSeconds*4);
    readonly SemaphoreSlim wake=new(0);
    readonly List<Capture> captures=new();
    readonly object captureLock=new();
    readonly Action<TranscriptEvent> result;
    readonly ParagraphComposer paragraphs;
    readonly Action<string> status;
    readonly CancellationTokenSource cancellation=new();
    readonly bool[] activeStreams=[false,false];
    NamedPipeServerStream? pipe;
    Process? worker;ProcessJob? workerJob;
    Task? writerTask,readerTask,resourceTask,errorTask;
    long origin;
    bool stopping,deferredRecognition;TimeSpan finalizationTimeout=TimeSpan.FromSeconds(8);
    bool disposed;
    readonly Stopwatch watch=Stopwatch.StartNew();
    Diagnostics? metrics;readonly LevelNormalizer[] normalizers=[new(),new()];
    // Second pass: requests for paragraphs that are recognised once more in one piece (see ParagraphComposer.RequestRefine and Worker).
    readonly System.Collections.Concurrent.ConcurrentQueue<(int Stream,long Id,double From,double To)> refineQueue=new();bool refineActive;int refined;
    // Paragraphs whose text was replaced by the second pass (tests and diagnostics).
    internal int RefinedParagraphs=>Volatile.Read(ref refined);
    // Frames sent to the recognizer and acknowledged by it, and when the last acknowledgement arrived (stall detection, see ProcessProbe.IsStalled).
    long framesSent,acknowledged,lastAckTicks=Stopwatch.GetTimestamp();
    // 0.15.3.1: how long audio waits without an answer, counted only while the PC was awake (AnswerWatch); written by the resource task. "writing" is
    // set while something is handed to the worker: a worker that hangs then is noticed too, although no frame counts as sent (Whole).
    readonly AnswerWatch answers=new();double silentSeconds;int writing;
    internal double SecondsWithoutAnswer=>Volatile.Read(ref silentSeconds);
    Exception? failure;
    // Echo cancellation of the microphone with the computer audio as reference (EchoCanceller.cs); only while both sources record.
    // Microphone frames wait in micPending until the reference for their time has arrived, at most EchoWaitMs.
    EchoStage? echo;readonly object echoGate=new();readonly List<Frame> micPending=new();internal const int EchoWaitMs=120;long echoTimelineNs=long.MinValue;
    internal bool EchoActive=>echo!=null;
    // Tests: echo cancellation without a recognizer; the frames that would go to the recognizer are taken from the queues.
    internal void UseEchoForTest(long originNs){echo=new();origin=originNs;}
    internal bool TakeForTest(int stream,out Frame? frame)=>queues[stream].TryDequeue(out frame);
    internal (double? DelayMs,double ErleDb) EchoState{get{lock(echoGate)return echo==null?(null,0):(echo.DelaySamples is int d?(d+DelayEstimator.Margin)/16.0:null,echo.Canceller.RecentErleDb);}}
    internal long OriginNs=>origin;
    // Audio waiting to be sent to the recognizer; file transcription feeds only as fast as the recognizer takes it.
    internal int PendingSamples=>queues.Sum(q=>q.BufferedSamples);
    internal TimeSpan FinalizationTimeout{get=>finalizationTimeout;set=>finalizationTimeout=value;}
    internal Guid SessionId=>session;
    public bool Failed=>failure!=null;
    public string PerformanceDescription {get;private set;}="Automatic performance";
    public Action<Frame>? AudioSink {get;set;}
    // The devices are closed and all audio has reached AudioSink; recognition may still be working (end of a recording).
    internal Action? CapturesClosed {get;set;}
    public Action<long,DateTimeOffset>? Ready {get;set;}
    public Action<int,float[]>? Meter {get;set;}
    // A second engine for dictation runs next to a recording (2026-12-02): it keeps its own process role and does not take over the session log.
    internal string ProbeRole {get;init;}="recognition";
    internal bool OwnsDiagnostics {get;init;}=true;
    // While a dictation uses the microphone during a recording, the recording takes silence from it (the timeline and the MP3 length stay right).
    internal volatile bool MuteMicrophone;
    public Engine(Action<TranscriptEvent> result,Action<string> status,bool composeParagraphs=true) {paragraphs=new(result);this.result=composeParagraphs?paragraphs.Apply:result;this.status=status;}
    public async Task Start(string model,bool mic,bool loopback,bool fileBenchmark=false,int cpuThreads=0,string language="auto",string? microphoneId=null,string? playbackId=null,bool drafts=false,bool microphoneFilter=false,bool levelAdjustment=true,string[]? glossary=null,ModelOptions? configuration=null,bool echoCancellation=false)
    {
        echo=echoCancellation&&mic&&loopback?new EchoStage():null;
        if(!mic&&!loopback&&!fileBenchmark) throw new InvalidOperationException("Enable at least one audio source.");
        configuration??=new(){SelectedModel=Models.IdFor(model)};configuration.Validate();if(Models.IdFor(model)!=configuration.SelectedModel)throw new InvalidDataException("Model file and settings do not match.");
        if(Models.IsChunked(configuration.SelectedModel)){queues=[new RecognitionSpool(),new RecognitionSpool()];deferredRecognition=true;}
        if(Acceleration.MissingInstructions(configuration.SelectedModel,System.Runtime.Intrinsics.X86.Avx2.IsSupported) is {} missing)throw new NotSupportedException(missing);
        refineActive=configuration.Parakeet.SecondPass&&Models.IsParakeet(configuration.SelectedModel)&&!deferredRecognition;if(refineActive)paragraphs.RequestRefine=QueueRefine;
        // Nemotron gets the glossary while it recognizes; the text of the other models is compared with it afterwards (0.15.3.3: also in meetings and files).
        paragraphs.Correct=configuration.SelectedModel!="nemotron"&&glossary is {Length:>0} terms?(text,words)=>GlossaryMatcher.Apply(text,words,terms):null;
        status("Verifying model checksum …");
        bool modelMatches=await FileVerification.MatchesAsync(model,Models.Hash(configuration.SelectedModel),cancellation.Token);
        if(!modelMatches) throw new InvalidDataException("Model checksum mismatch.");
        if(Models.IsQwenAsr(configuration.SelectedModel)){var projector=ModelStore.Get(configuration.SelectedModel).Files[1];if(!await FileVerification.MatchesAsync(Path.Combine(Path.GetDirectoryName(model)!,projector.Name),projector.Sha256,cancellation.Token))throw new InvalidDataException("Model checksum mismatch (audio projector).");}
        configuration=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(configuration))!;
        var plan=await Acceleration.Select(model,Models.IsChunked(configuration.SelectedModel)?configuration.TranslationOptions.CpuThreads:cpuThreads,status,cancellation.Token,configuration.Backend);
        var files=new List<string>{model};if(Models.IsQwenAsr(configuration.SelectedModel))files.Add(Path.Combine(Path.GetDirectoryName(model)!,ModelStore.Get(configuration.SelectedModel).Files[1].Name));
        if(MemoryCheck.Warning(ModelCatalog.Get(configuration.SelectedModel).ShortName,MemoryCheck.Need(files)) is {} memory){if(OwnsDiagnostics)Diagnostics.Mark("memory_tight",ProbeRole);status(memory);}
        workerModel=model;workerLanguage=language;workerDrafts=drafts;workerConfiguration=configuration;workerGlossary=glossary??[];
        var reader=await Launch(plan,true);
        PerformanceDescription=currentPlan.Description;if(worker!=null)ProcessProbe.Track(ProbeRole,worker);
        if(disposed)throw new ObjectDisposedException(nameof(Engine));
        cancellation.Token.ThrowIfCancellationRequested();
        origin=Clock.Ns;
        Ready?.Invoke(origin,DateTimeOffset.UtcNow);
        metrics=new(session,status,ProbeRole=="dictation");if(OwnsDiagnostics)Diagnostics.Current=metrics;
        // Sleep, resume, lock and unlock are marked in the session log: they are the first suspects when the recognizer stops for minutes without using the processor.
        Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerMode;Microsoft.Win32.SystemEvents.SessionSwitch+=OnSessionSwitch;
        metrics.Record(new{kind="acceleration",model=configuration.SelectedModel,backend=currentPlan.Backend,threads=currentPlan.Threads,device=currentPlan.DeviceName,calibrationMs=currentPlan.Milliseconds});
        Handshake();
        writerTask=Task.Run(async()=> {
            var filter=new AudioPreprocessor();
            while(!cancellation.IsCancellationRequested) {
                await wake.WaitAsync(cancellation.Token);
                if(Volatile.Read(ref recognitionLost))break;
                for(int s=0;s<2;s++) {
                    Frame? frame=null;
                    queues[s].TryDequeue(out frame);
                    if(frame==null) continue;
                    double lag=(Clock.Ns-frame.StartNs)/1e6;
                    if(lag>3000) status($"Source {s} backlog: {lag/1000:F1} s");
                    if(microphoneFilter&&frame.Stream==0){if(frame.Reset)filter.Reset();frame=frame with{Samples=filter.Process(frame.Samples)};}
                    if(levelAdjustment){if(frame.Reset)normalizers[s].Reset();frame=frame with{Samples=normalizers[s].Process(frame.Samples)};}
                    Send(frame);
                    metrics.Record(new {elapsedMs=watch.Elapsed.TotalMilliseconds,stream=s,sequence=frame.Sequence,queueMs=lag,kind="frame"});
                }
                while(refineQueue.TryDequeue(out var request))Send(w=>{w.Write(-2);w.Write(request.Id);w.Write(BitConverter.DoubleToInt64Bits(request.From));w.Write(request.Stream);w.Write((int)Math.Round(request.To));});
                if(stopping && queues.All(q=>q.IsEmpty) && refineQueue.IsEmpty) { Send(w=>w.Write(-1));break; }
            }
        });
        readerTask=Task.Run(async()=> {
            var lines=reader;
            while(true){
                string? reason=null;
                try{
                    while(await lines.ReadLineAsync(cancellation.Token) is { } line) {
                        if(line.StartsWith("ERROR ")) {reason=line;break;}
                        using(var document=JsonDocument.Parse(line)) {
                            if(document.RootElement.TryGetProperty("type",out var type)&&type.GetString()=="ack") {
                                var ack=document.RootElement;double backlog=(Clock.Ns-ack.GetProperty("audioEndNs").GetInt64())/1e6;
                                int stream=ack.GetProperty("streamId").GetInt32();long sequence=ack.GetProperty("sequence").GetInt64();
                                Confirmed(stream,sequence);if(completing is {} c&&c.Stream==stream&&c.Sequence==sequence)c.Done.TrySetResult();
                                Interlocked.Increment(ref acknowledged);Interlocked.Exchange(ref lastAckTicks,Stopwatch.GetTimestamp());metrics.Record(new{kind="processed",stream,sequence,backlogMs=backlog,processingMs=ack.GetProperty("processingMs").GetDouble(),elapsedMs=watch.Elapsed.TotalMilliseconds});
                                if(backlog>3000)status($"Source {stream} processing backlog: {backlog/1000:F1} s");
                                continue;
                            }
                        }
                        var e=JsonSerializer.Deserialize<TranscriptEvent>(line);if(e==null)continue;
                        if(e.kind=="whole"){if(whole is {} asked&&asked.Id==e.segmentId)asked.Done.TrySetResult(e.text);continue;}
                        if(e.kind=="refined"){if(!string.IsNullOrWhiteSpace(e.text))Interlocked.Increment(ref refined);paragraphs.Refined(e);continue;}
                        // A restarted worker counts its segments from 0 again: they are moved past those of the workers before it.
                        if(segmentOffset!=0&&e.segmentId>=0)e=e with{segmentId=e.segmentId+segmentOffset};
                        metrics.Record(new {elapsedMs=watch.Elapsed.TotalMilliseconds,stream=e.streamId,segment=e.segmentId,revision=e.revision,kind=e.kind,audioEndMs=e.endMs,receivedMs=(Clock.Ns-origin)/1e6,languageTag=e.languageTag});
                        result(e);
                    }
                }
                catch(OperationCanceledException){break;}
                catch(Exception ex) when(ex is IOException or ObjectDisposedException or JsonException){reason=ex.Message;}
                if(stopping&&reason==null)break;
                reason??="the recognition process ended";
                if(stopping||disposed){failure??=new InvalidOperationException(reason);status(reason);break;}
                var next=await Restart(reason);
                if(next==null){LoseRecognition(reason);break;}
                lines=next;
            }
        });
        resourceTask=Task.Run(async()=> {
            // Once a second: processor and memory of this program plus the recognition worker (as before). Every five seconds: the whole machine (processor, memory, disk) and
            // each program process (recognition, translation, summary). While recognition has stopped answering: what the worker's threads wait for.
            using var hardware=new HardwareSampler();var loadPrevious=new Dictionary<string,double>();double previousTime=watch.Elapsed.TotalSeconds,loadTime=previousTime,lastStall=double.MinValue,previousCpu=0;int tick=0;
            var first=ProcessProbe.Read();previousCpu=first.Where(r=>r.Role is "app" or "recognition").Sum(r=>r.CpuSeconds);foreach(var r in first)loadPrevious[r.Role]=r.CpuSeconds;
            while(!cancellation.IsCancellationRequested) {
                try {
                    await Task.Delay(1000,cancellation.Token);
                    paragraphs.Expire(TimeSpan.FromSeconds(25));
                    long sent=Interlocked.Read(ref framesSent),done=Interlocked.Read(ref acknowledged);bool waiting=sent>done||Volatile.Read(ref writing)!=0||restarting;
                    double silent=answers.Feed(watch.Elapsed.TotalSeconds,Interlocked.Read(ref lastAckTicks),waiting);Volatile.Write(ref silentSeconds,silent);
                    if(!deferredRecognition&&!stopping&&!restarting&&!Volatile.Read(ref recognitionLost)&&waiting&&silent>=HangLimit.TotalSeconds){var w=worker;metrics.Record(new{kind="worker_hang",at=Diagnostics.Now(),secondsSinceAck=Math.Round(silent,1),pending=sent-done});Interlocked.Exchange(ref lastAckTicks,Stopwatch.GetTimestamp());try{w?.Kill(true);}catch(Exception fault){Faults.Note("ending a recognizer that hangs",fault);}}
                    if(Idle&&!restarting)continue;
                    var readings=ProcessProbe.Read();double now=watch.Elapsed.TotalSeconds,elapsed=Math.Max(.001,now-previousTime);var own=readings.Where(r=>r.Role is "app" or "recognition").ToArray();double cpu=own.Sum(r=>r.CpuSeconds);
                    metrics.Record(new{kind="resources",elapsedMs=now*1000,cpuPercent=(cpu-previousCpu)/elapsed/Environment.ProcessorCount*100,workingSetBytes=own.Sum(r=>r.WorkingSet),privateBytes=own.Sum(r=>r.PrivateBytes)});
                    previousCpu=cpu;previousTime=now;
                    if(++tick%5==0){
                        var sample=hardware.Read();double window=Math.Max(.001,now-loadTime);loadTime=now;
                        if(echo!=null){var (delayMs,erleDb)=EchoState;metrics.Record(new{kind="echo",elapsedMs=now*1000,delayMs,erleDb=Math.Round(erleDb,1)});}
                        metrics.Record(new{kind="load",at=Diagnostics.Now(),elapsedMs=now*1000,power=PowerText(),gainDb=normalizers.Select(n=>Math.Round(n.GainDb,1)).ToArray(),cpuSystem=sample.Cpu,memoryPercent=sample.Memory,memoryUsedGiB=sample.MemoryUsedGiB,diskMiBPerSecond=sample.DiskMiBPerSecond,
                            processes=readings.Select(r=>new{role=r.Role,cpuPercent=Math.Round((r.CpuSeconds-loadPrevious.GetValueOrDefault(r.Role,r.CpuSeconds))/window/Environment.ProcessorCount*100,2),workingSetMB=r.WorkingSet/1048576,threads=r.Threads}).ToArray()});
                        foreach(var r in readings)loadPrevious[r.Role]=r.CpuSeconds;
                    }
                    if(ProcessProbe.IsStalled(sent,done,silent)&&now-lastStall>=10){lastStall=now;var w=worker;metrics.Record(new{kind="stall",at=Diagnostics.Now(),elapsedMs=now*1000,secondsSinceAck=Math.Round(silent,1),pending=sent-done,workerThreads=w!=null&&!w.HasExited?ProcessProbe.Threads(w):"not running"});}
                }catch(Exception){break;}
            }
        });        lock(captureLock){
            if(disposed)throw new ObjectDisposedException(nameof(Engine));
            if(Failed)throw failure!;
            if(mic) captures.Add(new Capture(0,false,Enqueue,status,microphoneId,Meter,o=>metrics?.Record(o)));
            if(loopback) captures.Add(new Capture(1,true,Enqueue,status,playbackId,Meter,o=>metrics?.Record(o)));
            foreach(var c in captures) c.Start();
            status("Recording: "+string.Join(" / ",captures.Select(c=>c.Name))+" · "+plan.Description);
        }
    }
    // 0.12.8.9 (user choice 2026-12-06, S1/S2): the recognizer runs in a worker process that is started again when it stops, reports an error or hangs
    // (no answer for HangLimit while audio waits). Before, a stopped worker also closed the audio devices: the meeting recording ended with "Error". Now the
    // capture and the recording go on; the queues hold up to QueueSeconds of audio meanwhile, the new worker gets the session again plus every frame
    // the old one had not confirmed, and continues the transcript (after a GPU failure on the processor). After MaximumRestarts the recording goes on
    // without recognition ("audio only").
    internal const int MaximumRestarts=3,QueueSeconds=180;internal static TimeSpan HangLimit=TimeSpan.FromSeconds(45);
    const long SegmentSpacing=1_000_000_000L,RestartNoteBase=1L<<40;
    string workerModel="",workerLanguage="auto";bool workerDrafts;ModelOptions? workerConfiguration;string[] workerGlossary=[];AccelerationPlan currentPlan=new("cpu",0);
    BinaryWriter? output;readonly SemaphoreSlim writeGate=new(1,1);readonly List<Frame> inflight=new();
    int restarts;long segmentOffset;bool recognitionLost;volatile bool restarting;long lastFrameTicks=Stopwatch.GetTimestamp();
    // Times the worker was started again in this session (tests, diagnostics).
    internal int Restarts=>Volatile.Read(ref restarts);
    // The recognition gave up for good while the audio sources still record (the meeting recording goes on without transcript).
    internal bool AudioOnly{get{if(!Volatile.Read(ref recognitionLost))return false;lock(captureLock)return captures.Count>0;}}
    // Tests: ends the worker as a crash or a driver reset would.
    internal Process? WorkerForTest=>worker;internal Func<Task>? HoldRestartForTest;internal int UnconfirmedForTest{get{lock(inflight)return inflight.Count;}}
    internal void KillWorkerForTest(){try{worker?.Kill(true);}catch(Exception){}}
    AccelerationPlan CpuPlan(AccelerationPlan plan)=>new("cpu",Models.IsChunked(workerConfiguration!.SelectedModel)?Math.Max(4,plan.Threads):0);
    // Starts a worker for the plan and waits for READY. With gpuFallback a failed GPU start is tried once more on the processor.
    async Task<StreamReader> Launch(AccelerationPlan plan,bool gpuFallback){
        var configuration=workerConfiguration!;
        for(int attempt=0;;attempt++){
            string name="tka-Scribe-"+Guid.NewGuid().ToString("N");
            pipe=new(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            if(Models.IsChunked(configuration.SelectedModel))configuration.TranslationOptions.CpuThreads=plan.Threads;
            var info=new ProcessStartInfo(Environment.ProcessPath!) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            info.Environment[Acceleration.BackendVariable]=plan.Backend;info.Environment["GGML_VK_VISIBLE_DEVICES"]=plan.Device.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach(string arg in new[]{"--worker",name,workerModel,(Models.IsChunked(configuration.SelectedModel)?0:plan.Threads).ToString(System.Globalization.CultureInfo.InvariantCulture),workerLanguage,workerDrafts?"drafts":"stable",JsonSerializer.Serialize(configuration)})info.ArgumentList.Add(arg);
            worker=Process.Start(info)!;workerJob=new ProcessJob(worker);var process=worker;
            errorTask=Task.Run(async()=>{while(await process.StandardError.ReadLineAsync() is {} line){if(line.Contains("word boosting")&&(line.Contains("disabled")||line.Contains("ignored")))status("Glossary is not supported by this model: "+line);}});
            try{
                await pipe.WaitForConnectionAsync(cancellation.Token).WaitAsync(TimeSpan.FromSeconds(20));
                var reader=new StreamReader(pipe,Encoding.UTF8,false,4096,true);
                status("Loading local "+Models.Name(configuration.SelectedModel)+" · "+plan.Description+" …");
                string? ready=await reader.ReadLineAsync(cancellation.Token).AsTask().WaitAsync(TimeSpan.FromMinutes(3));
                if(ready!="READY")throw new InvalidOperationException(ready??"Recognition worker stopped before recording.");
                currentPlan=plan;ModelResidency.Loaded(this,configuration.SelectedModel,worker);return reader;
            }catch(Exception ex) when(gpuFallback&&plan.Backend=="vulkan"&&attempt==0&&ex is not OperationCanceledException){
                status("GPU initialization failed; switching to CPU …");
                if(!worker.HasExited)worker.Kill(true);await worker.WaitForExitAsync();if(errorTask!=null)await errorTask;workerJob?.Dispose();workerJob=null;worker.Dispose();worker=null;pipe.Dispose();
                plan=CpuPlan(plan);
            }
        }
    }
    // 0.15.2.1 (user request 2026-12-23): one engine serves several dictations, so the model stays in memory between them (before, the worker was
    // ended after each dictation and a new one loaded the model again; a dictation soon after another one had to wait for it).
    // FeedSequence and FeedEndNs: the next frame number and the end of the audio sent so far (kept by the dictation).
    internal long FeedSequence,FeedEndNs;long wholeId;
    volatile Completion? completing;volatile WholeRequest? whole;
    sealed record Completion(int Stream,long Sequence,TaskCompletionSource Done);sealed record WholeRequest(long Id,TaskCompletionSource<string> Done);
    internal bool OnGpu=>currentPlan.Backend=="vulkan";
    // Ends the audio of a stream and waits until its text is complete, without ending the worker. False: the text is what has arrived so far.
    internal async Task<bool> Complete(int stream,CancellationToken cancel=default){
        if(disposed||Failed||readerTask==null)return false;var mark=new Completion(stream,FeedSequence++,new(TaskCreationOptions.RunContinuationsAsynchronously));completing=mark;
        Enqueue(new(stream,mark.Sequence,FeedEndNs,new float[160],Finish:true));FeedEndNs+=10_000_000;
        await Task.WhenAny(mark.Done.Task,readerTask,Task.Delay(deferredRecognition?TimeSpan.FromMinutes(30):finalizationTimeout,cancel));completing=null;
        paragraphs.Flush();return mark.Done.Task.IsCompletedSuccessfully&&!Failed;
    }
    // The whole dictation once more in one piece (Parakeet only); null when there is no answer in time. Same level adjustment as the live audio.
    // The limit covers handing over the audio as well (0.15.3.1): a worker that no longer reads kept the dictation waiting without end.
    internal async Task<string?> Whole(float[] samples,bool levelAdjustment,TimeSpan limit,CancellationToken cancel=default){
        if(disposed||Failed||readerTask==null)return null;var request=new WholeRequest(++wholeId,new(TaskCreationOptions.RunContinuationsAsynchronously));whole=request;
        _=Task.Run(()=>{
            float[] audio=samples;if(levelAdjustment){var level=new LevelNormalizer();audio=new float[samples.Length];for(int i=0;i<samples.Length;i+=5120){var part=level.Process(samples[i..Math.Min(samples.Length,i+5120)]);part.CopyTo(audio,i);}}
            Send(w=>{w.Write(-3);w.Write(request.Id);w.Write(0L);w.Write(0);w.Write(audio.Length);w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(audio.AsSpan()));});
        });
        await Task.WhenAny(request.Done.Task,readerTask,Task.Delay(limit,cancel));whole=null;return request.Done.Task.IsCompletedSuccessfully?request.Done.Task.Result:null;
    }
    // Session, time origin and glossary: the first thing every worker of this session reads.
    void Handshake(){var w=new BinaryWriter(pipe!,Encoding.UTF8,true);w.Write(session.ToByteArray());w.Write(origin);w.Write(JsonSerializer.Serialize(workerGlossary));w.Flush();output=w;}
    // Every frame is kept until the worker confirms a frame with audio after it on the same stream (a restarted worker gets them again, in order,
    // with the pauses and ends between them). Writing to a worker that has just stopped is not an error here: the reader notices it and starts a new one.
    void Send(Frame frame)=>Send(w=>Write(w,frame),frame);
    void Send(Action<BinaryWriter> write,Frame? keep=null){
        writeGate.Wait();
        try{
            if(keep!=null){lock(inflight)inflight.Add(keep);if(keep.Samples.Length>0)Interlocked.Increment(ref framesSent);}
            if(output!=null)try{Volatile.Write(ref writing,1);write(output);output.Flush();}catch(Exception ex) when(ex is IOException or ObjectDisposedException or InvalidOperationException){}finally{Volatile.Write(ref writing,0);}
        }finally{writeGate.Release();}
    }
    // The worker answers in order: a confirmed frame also settles everything sent before it on that stream.
    void Confirmed(int stream,long sequence){lock(inflight){int i=inflight.FindIndex(f=>f.Stream==stream&&f.Sequence==sequence&&f.Samples.Length>0);for(int j=i;j>=0;j--)if(inflight[j].Stream==stream)inflight.RemoveAt(j);}}
    void StopWorker(){
        ModelResidency.Released(this);var w=worker;worker=null;
        if(w!=null){ProcessProbe.Untrack(ProbeRole,w);try{if(!w.HasExited)w.Kill(true);w.WaitForExit(5000);}catch(Exception fault){Faults.Note("ending the recognizer",fault);}w.Dispose();}
        workerJob?.Dispose();workerJob=null;try{output?.Dispose();}catch(Exception){}output=null;try{pipe?.Dispose();}catch(Exception){}pipe=null;
    }
    static string Short(string reason){reason=reason.StartsWith("ERROR ",StringComparison.Ordinal)?reason[6..]:reason;return reason.Length>120?reason[..120]+" …":reason;}
    async Task<StreamReader?> Restart(string reason){
        restarting=true;
        try{
            while(Volatile.Read(ref restarts)<MaximumRestarts&&!disposed&&!stopping){
                int attempt=Interlocked.Increment(ref restarts);
                metrics?.Record(new{kind="worker_restart",at=Diagnostics.Now(),attempt,reason=Short(reason),backend=currentPlan.Backend});
                status($"Recognition interrupted ({Short(reason)}); restarting it, the recording goes on …");
                // A worker that still runs is ended before the gate: a write to it could hold the gate for ever, now that nobody reads its answers.
                try{worker?.Kill(true);}catch(Exception){}
                if(HoldRestartForTest is {} hold)await hold();
                await writeGate.WaitAsync();bool replaying=false;
                try{
                    StopWorker();
                    var plan=currentPlan.Backend=="vulkan"?CpuPlan(currentPlan):currentPlan;
                    var lines=await Launch(plan,false);if(worker!=null)ProcessProbe.Track(ProbeRole,worker);PerformanceDescription=currentPlan.Description;
                    segmentOffset=attempt*SegmentSpacing;Interlocked.Exchange(ref lastAckTicks,Stopwatch.GetTimestamp());
                    // 0.15.3.1: the open frames are written beside the reader, which takes the answers at the same time. Written before the reader went
                    // on, two open frames were enough to block both sides for ever (2026-12-18: no transcript for four hours). New audio waits at the
                    // gate until the open frames are written, so the order stays.
                    replaying=true;_=Task.Run(()=>{
                        try{Volatile.Write(ref writing,1);Handshake();Frame[] replay;lock(inflight)replay=[..inflight];foreach(var f in replay)Write(output!,f);output!.Flush();}
                        catch(Exception ex) when(ex is IOException or ObjectDisposedException or InvalidOperationException or NullReferenceException){} // the reader notices the end and starts the next one
                        finally{Volatile.Write(ref writing,0);writeGate.Release();}
                    });
                    // The paragraph the old worker was writing ends with the text it had; a note marks the place in the transcript.
                    double at=(Clock.Ns-origin)/1e6;
                    for(int s=0;s<2;s++)if(activeStreams[s]){paragraphs.Settle(session,s);result(new(1,session,s,-RestartNoteBase-attempt*2-s,1,"gap",at,at,"Recognition restarted after an interruption; the transcript continues",errorCode:"RECOGNITION_RESTART"));}
                    status("Recognition restarted · "+currentPlan.Description+" · the transcript continues");
                    return lines;
                }catch(Exception ex) when(ex is not OperationCanceledException){reason=ex.Message;}
                finally{if(!replaying)writeGate.Release();}
                try{await Task.Delay(1000,cancellation.Token);}catch(OperationCanceledException){return null;}
            }
            return null;
        }finally{restarting=false;}
    }
    void LoseRecognition(string reason){
        Volatile.Write(ref recognitionLost,true);failure??=new InvalidOperationException(reason);lock(inflight)inflight.Clear();
        metrics?.Record(new{kind="recognition_lost",at=Diagnostics.Now(),reason=Short(reason)});
        bool recording;lock(captureLock)recording=captures.Count>0;
        status("Recognition stopped ("+Short(reason)+"); "+(recording?"the audio recording goes on without transcript.":"unfinished text may be missing."));
        wake.Release();
    }
    // No audio sent or waiting for a few seconds (the dictation model kept ready between dictations): nothing worth sampling (0.12.8.9, P2).
    bool Idle=>Interlocked.Read(ref framesSent)==Interlocked.Read(ref acknowledged)&&Stopwatch.GetElapsedTime(Interlocked.Read(ref lastFrameTicks)).TotalSeconds>=5&&queues.All(q=>q.IsEmpty);
    static void OnPowerMode(object? sender,Microsoft.Win32.PowerModeChangedEventArgs e)=>Diagnostics.Mark("power_"+e.Mode);
    static void OnSessionSwitch(object? sender,Microsoft.Win32.SessionSwitchEventArgs e)=>Diagnostics.Mark("session_"+e.Reason);
    // Power source and battery level as a short text for the load samples ("AC", "battery 54 %", "unknown").
    static string PowerText(){try{var status=System.Windows.Forms.SystemInformation.PowerStatus;return status.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?"AC":status.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline?$"battery {status.BatteryLifePercent:P0}":"unknown";}catch(Exception){return "unknown";}}
    internal static void Write(BinaryWriter w,Frame f)
    {
        w.Write(f.Stream);w.Write(f.Sequence);w.Write(f.StartNs);w.Write((f.Reset?1:0)|(f.Finish?2:0)|(f.Pause?4:0));w.Write(f.Samples.Length);
        w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(f.Samples.AsSpan()));
    }
    // Asked by the composer for a finished paragraph: queued for the writer (which sends it after the audio of that paragraph). Declined while recognition is behind, so the second
    // pass never adds to a backlog, and while the recording ends.
    bool QueueRefine(Guid sessionId,int stream,long id,double from,double to){
        if(!refineActive||stopping||disposed||sessionId!=session||stream is not (0 or 1)||PendingSamples>3*16000)return false;
        refineQueue.Enqueue((stream,id,from,to));wake.Release();return true;
    }
    internal void Enqueue(Frame f)
    {
        if(MuteMicrophone&&f.Stream==0&&f.Samples.Length>0)f=f with{Samples=new float[f.Samples.Length]};
        AudioSink?.Invoke(f); // the recording keeps the original microphone
        if(echo==null){EnqueueCore(f);return;}
        List<Frame> ready=new();
        lock(echoGate){
            if(f.Stream==1){if(f.Samples.Length>0)echo.AddReference(SampleIndex(f.StartNs),f.Samples);ready.Add(f);}
            else micPending.Add(f);
            // A microphone frame goes on once the reference for its time (minus the echo delay) is there, after EchoWaitMs, or at the end.
            // "Now" is the audio timeline: the end of the latest frame of either source (loopback sends nothing during silence, the microphone always does).
            if(f.Samples.Length>0)echoTimelineNs=Math.Max(echoTimelineNs,f.StartNs+(long)(f.Samples.Length/16000.0*1e9));
            long now=echoTimelineNs;bool finishing=micPending.Any(x=>x.Finish);
            while(micPending.Count>0){
                var p=micPending[0];long end=SampleIndex(p.StartNs)+p.Samples.Length-echo.AppliedDelay;
                bool due=finishing||echo.ReferenceEnd>=end||(now-p.StartNs)/1e6-p.Samples.Length/16.0>EchoWaitMs;
                if(!due)break;micPending.RemoveAt(0);
                if(p.Reset)echo.Restart();
                ready.Add(p.Samples.Length>0?p with{Samples=echo.Process(SampleIndex(p.StartNs),p.Samples)}:p);
            }
        }
        foreach(var r in ready)EnqueueCore(r);
    }
    long SampleIndex(long ns)=>(long)Math.Round((ns-origin)*16000/1e9);
    void EnqueueCore(Frame f)
    {
        if(Volatile.Read(ref recognitionLost))return;if(f.Samples.Length>0)Interlocked.Exchange(ref lastFrameTicks,Stopwatch.GetTimestamp());
        if(f.Reset) result(new(1,session,f.Stream,-f.Sequence-1,1,"gap",((f.GapStartNs??f.StartNs)-origin)/1e6,(f.StartNs-origin)/1e6,"Audio timeline interrupted; capture continues",errorCode:"CAPTURE_DISCONTINUITY"));
        if(f.Samples.Length>0||f.Reset)activeStreams[f.Stream]=true;
        FrameQueue.Loss? loss;try{loss=queues[f.Stream].Enqueue(f);}catch(IOException ex){failure=ex;status("Recognition backlog storage failed; stop the recording and free disk space.");throw;}
        if(loss!=null)result(new(1,session,f.Stream,-f.Sequence-1,1,"gap",(loss.StartNs-origin)/1e6,(loss.EndNs-origin)/1e6,"Transcript gap: audio buffer overflow",errorCode:"QUEUE_OVERFLOW"));
        wake.Release();
    }
    public async ValueTask DisposeAsync()
    {
        ModelResidency.Released(this);
        if(disposed) return;disposed=true;if(writerTask==null)cancellation.Cancel();
        lock(captureLock){foreach(var c in captures)try{c.Dispose();}catch(Exception ex){failure??=ex;status("Device could not be closed cleanly: "+ex.Message);}captures.Clear();}
        CapturesClosed?.Invoke();
        for(int s=0;s<2;s++) if(activeStreams[s])Enqueue(new(s,0,Clock.Ns,[],Finish:true));
        stopping=true;wake.Release();
        try {if(deferredRecognition){if(writerTask!=null)await writerTask;if(readerTask!=null)await readerTask;}else{if(writerTask!=null)await writerTask.WaitAsync(finalizationTimeout);if(readerTask!=null)await readerTask.WaitAsync(finalizationTimeout);} }
        catch(Exception ex) {failure??=ex;status("Finalization failed or timed out; unfinished text may be missing.");}
        cancellation.Cancel();pipe?.Dispose();
        paragraphs.Flush();
        if(resourceTask!=null)try{await resourceTask.WaitAsync(TimeSpan.FromSeconds(2));}catch(Exception){}
        if(worker!=null) {ProcessProbe.Untrack(ProbeRole,worker);if(!worker.HasExited) worker.Kill(true);if(errorTask!=null)try{await errorTask.WaitAsync(TimeSpan.FromSeconds(2));}catch(Exception){}worker.Dispose();worker=null;}
        workerJob?.Dispose();workerJob=null;
        foreach(var queue in queues)queue.Dispose();
        Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerMode;Microsoft.Win32.SystemEvents.SessionSwitch-=OnSessionSwitch;
        if(ReferenceEquals(Diagnostics.Current,metrics))Diagnostics.Current=null;
        metrics?.Dispose();
    }
}

