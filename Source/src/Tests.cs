using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace TkaScribe;
internal static class Tests
{
    static void Assert(bool ok,string message) {if(!ok)throw new Exception(message);}
    public static int Run()
    {
        var childInfo=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};childInfo.ArgumentList.Add("--lifetime-test-child");
        using(var child=Process.Start(childInfo)!){try{using(var job=new ProcessJob(child)){}Assert(child.WaitForExit(5000),"Closing process job terminates owned background process");}finally{if(!child.HasExited)child.Kill(true);}}
        TranscriptTests.Unit();UiTests.Unit();NativeMemory.Unit();Faults.Unit();Titles.Unit();RecordingFlow.Unit();MeetingSearchTests.Unit();SettingsTests.Run();SummaryTests.Run().GetAwaiter().GetResult();WhisperTests.Run();QwenAsrTests.Run();CohereTests.Run();TinyAsrTests.Run();TranslationTests.Run();ComputeTests.Run();ViewModeTests.Unit();LocalizationTests.Unit();QualityTests.Unit();UpdateTests.Unit().GetAwaiter().GetResult();LevelTests.Run();DefaultMarkTests.Run();SecondPassTests.Run();ModelPickerTests.Run();V14Tests.Unit();RecordingTests.Unit();DesignTests.Run();VideoTests.Unit();OcrTests.Unit();IsolatorTests.Unit();EchoTests.Unit();PauseTests.Unit();FileDestinationTests.Unit();DictationTests.Unit();HelpTests.Unit();RobustnessTests.Unit();LongMeetingTests.Unit();FeatureTests.Run().GetAwaiter().GetResult();
        foreach(string executable in new[]{Environment.ProcessPath!,Path.Combine(PortablePaths.Root,"tka-Scribe.exe")}){using var file=File.OpenRead(executable);using var pe=new System.Reflection.PortableExecutable.PEReader(file);Assert(pe.PEHeaders.PEHeader!.Subsystem==System.Reflection.PortableExecutable.Subsystem.WindowsGui,"Starthelfer und App sind Windows-GUI-Dateien ohne Konsolenanlage");}
        Assert(typeof(Program).Assembly.GetName().Version!.ToString(AppTheme.Version.Split('.').Length)==AppTheme.Version,"Version in UI und Binärdatei identisch");
        Assert(Marshal.SizeOf<N.Options>()==80,"Options ABI size");Assert(Marshal.SizeOf<N.Config>()==80,"Config ABI size");
        Assert(Marshal.SizeOf<N.SpeechContext>()==32&&Marshal.OffsetOf<N.SpeechContext>(nameof(N.SpeechContext.boost)).ToInt32()==24,"Glossar-ABI");
        var terms=Glossary.Parse("  tka-Scribe \r\n\nProject approval\ntka-scribe\nNeMo Speech");Assert(terms.SequenceEqual(new[]{"tka-Scribe","Project approval","NeMo Speech"}),"Glossar mehrteilige Begriffe / Leerzeilen / Duplikate");
        var longTerms=Glossary.Parse(string.Join("\n",Enumerable.Range(0,5000).Select(i=>"Begriff "+i)));Assert(longTerms.Length==5000,"Langes Glossar vollständig");
        Assert(Glossary.Parse("Alpha;Beta|Project approval\nalpha").SequenceEqual(new[]{"Alpha","Beta","Project approval"}),"External glossary delimiters preserve phrases");
        var stored=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings{Theme="light",GlossaryTerms=longTerms}));Assert(stored!.Theme=="light"&&stored.GlossaryTerms.SequenceEqual(longTerms)&&stored.DataFolder=="Transcripts","Langes Glossar und Thema in portabler Konfiguration erhalten");
        using(var context=new SpeechContextMemory(terms)){var options=N.nemo_speech_asr_recognition_options_default();Assert((int)options.size==Marshal.SizeOf<N.Options>()&&options.target_language==IntPtr.Zero,"The shipped speech library and the program agree on the size of the options");context.Apply(ref options);var value=Marshal.PtrToStructure<N.SpeechContext>(options.speech_contexts);Assert(value.count==3&&value.boost==2&&Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(value.phrases,2*IntPtr.Size))=="NeMo Speech","UTF-8-Glossar vollständig an C-ABI");}
        Assert(Marshal.SizeOf<N.Backend>()==24&&Marshal.OffsetOf<N.Backend>(nameof(N.Backend.cpu_threads)).ToInt32()==16,"Thread-ABI nutzt keine alte Padding-Position");
        var s=new Segments();var e=new TranscriptEvent(1,Guid.NewGuid(),0,0,1,"partial",0,320,"Hallo");
        Assert(s.Apply(e),"erste Revision");Assert(!s.Apply(e),"Idempotenz");Assert(s.Apply(e with{revision=2,kind="final"}),"Final");
        Assert(!s.Apply(e with{revision=3,text="überschreiben"}),"Final bleibt stabil");
        Assert(s.Apply(e with{streamId=1,startMs=10}),"zweiter Stream");Assert(s.Ordered.Count()==2,"keine Deduplizierung");
        Assert(s.Apply(e with{sessionId=Guid.NewGuid()}),"neue Sitzung mit gleicher Segment-ID");
        Assert(Marshal.SizeOf<N.Endpoint>()==16,"Endpoint ABI size");
        var packetClock=new PacketClock(48000);var initial=packetClock.Observe(0,480,10_000_000,false,false,1_100_000_000);var delayed=packetClock.Observe(480,480,10_100_000,false,false,2_000_000_000);Assert(initial.StartNs==1_000_000_000&&delayed.StartNs==1_010_000_000&&!delayed.Reset&&delayed.MissingFrames==0,"Late callbacks do not fabricate silence or reset device timeline");var missing=packetClock.Observe(5760,480,11_200_000,false,false,2_100_000_000);Assert(missing.MissingFrames==4800&&!missing.Reset,"Only missing device frames are padded");var invalidTimestamp=packetClock.Observe(-1,480,0,true,false,3_000_000_000);Assert(!invalidTimestamp.Reset&&invalidTimestamp.MissingFrames==0,"Invalid device timestamp uses continuous sample timeline");Assert(packetClock.Observe(96000,480,30_000_000,false,true,3_000_000_000).Reset,"Actual device discontinuity resets affected stream");
        var interleaved=new List<TranscriptEvent>();var grouped=new ParagraphComposer(interleaved.Add);var conversation=Guid.NewGuid();grouped.Apply(new(1,conversation,0,0,1,"final",0,1000,"A sentence"));long firstId=interleaved[^1].segmentId;grouped.Apply(new(1,conversation,1,0,1,"final",1100,2000,"Other source."));grouped.Apply(new(1,conversation,0,1,1,"final",2000,3000,"continues here."));Assert(interleaved[^1].streamId==0&&interleaved[^1].segmentId==firstId&&interleaved[^1].text=="A sentence continues here.","Other source cannot prematurely finalize an incomplete sentence");
        grouped.Apply(new(1,conversation,0,2,1,"partial",3000,4000,"Unfinished"));grouped.Apply(new(1,conversation,0,-1,1,"gap",4000,5000,"Gap"));grouped.Apply(new(1,conversation,0,2,2,"final",3000,4000,"Unfinished tail retained."));Assert(interleaved[^1].text=="Unfinished tail retained.","Late finalization across capture gap is retained");
        var paragraphs=new List<TranscriptEvent>();var composer=new ParagraphComposer(paragraphs.Add);var sid=Guid.NewGuid();
        composer.Apply(new(1,sid,0,0,1,"final",0,4000,"We are discussing"));composer.Apply(new(1,sid,0,1,1,"final",4000,8000,"the release today."));
        Assert(paragraphs.Count==2&&paragraphs[0].kind=="partial"&&paragraphs[0].segmentId==paragraphs[1].segmentId&&paragraphs[1].text=="We are discussing the release today."&&paragraphs[1].kind=="final","Window fragments grow into one sentence with stable timestamp identity");
        composer.Apply(new(1,sid,0,2,1,"partial",8000,9000,"The nex"));composer.Apply(new(1,sid,0,2,2,"partial",8000,10000,"The next sentence"));composer.Apply(new(1,sid,0,3,1,"final",10000,11000,"continues here."));composer.Apply(new(1,sid,0,2,3,"final",8000,10000,"The next sentence"));
        Assert(paragraphs[^1].text=="The next sentence continues here."&&paragraphs[^1].kind=="final","Earlier raw revisions replace their contribution without duplication");
        composer.Apply(new(1,sid,1,0,1,"final",12000,13000,"Another source"));composer.Apply(new(1,sid,0,4,1,"final",14000,15000,"A reply."));composer.Flush();Assert(paragraphs.Where(x=>x.kind=="final").Any(x=>x.streamId==1&&x.text=="Another source"),"Source turns remain separate; stop flushes unfinished sentences");
        Assert(Marshal.SizeOf<N.Streaming>()==24&&Marshal.OffsetOf<N.Streaming>(nameof(N.Streaming.rightContext)).ToInt32()==20,"Streaming configuration ABI");
        var modelSettings=new AppSettings{Recognition=new(){SelectedModel="parakeet",Nemotron=new(){RightContextFrames=13,EndpointSilenceMs=1200},Parakeet=new(){WindowSeconds=6,LeftContextSeconds=1,RightContextSeconds=.5}}};
        var restored=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(modelSettings))!;restored.Recognition.Validate();Assert(restored.Recognition.SelectedModel=="parakeet"&&restored.Recognition.Nemotron.RightContextFrames==13&&restored.Recognition.Nemotron.EndpointSilenceMs==1200&&restored.Recognition.Parakeet.WindowSeconds==6&&restored.Recognition.Parakeet.LeftContextSeconds==1&&restored.Recognition.Parakeet.RightContextSeconds==.5,"Both model parameter sets survive settings roundtrip");
        var btClock=new PacketClock(48000);long btEnd=0;int btResets=0;
        for(int i=0;i<1000;i++){var stamp=btClock.Observe(0,480,10_000_000,false,true,1_010_000_000L+i*10_000_000L);Assert(stamp.StartNs>=btEnd,"Frozen BT timestamps cannot rewind audio");btEnd=stamp.StartNs+10_000_000;if(stamp.Reset)btResets++;}
        Assert(btResets<=1&&btEnd==11_000_000_000,"Repeated BT discontinuity flags retain all ten seconds without a reset storm");
        foreach(int step in new[]{160,960}){var scaled=new PacketClock(44100);long end=0;for(int i=0;i<1000;i++){var stamp=scaled.Observe(23_000_000+i*step,441,100_000_000+i*100_000,false,i==0,10_010_000_000L+i*10_000_000L);Assert(!stamp.Reset&&stamp.MissingFrames==0,"Mismatched BT device-counter units cannot create false gaps");end=stamp.StartNs+10_000_000;}Assert(end==20_000_000_000,"Scaled BT counter retains ten seconds of audio");}
        var benign=new PacketClock(48000);benign.Observe(0,480,10_000_000,false,false,1_010_000_000);var small=benign.Observe(1440,480,10_300_000,false,true,1_040_000_000);Assert(!small.Reset&&small.MissingFrames==960,"A flagged 20ms measured gap is padded without resetting recognition");Assert(benign.Observe(80000,480,26_666_666,false,true,2_700_000_000).Reset,"An actual multi-second loss still resets the affected stream");
        var alternating=new PacketClock(48000);int alternatingResets=0;for(int i=0;i<500;i++)if(alternating.Observe(i*480,480,10_000_000+i*100_000,false,i%2==0,1_010_000_000L+i*10_000_000L).Reset)alternatingResets++;
        Assert(alternatingResets<=1,"Alternating driver flags do not starve recognition windows");
        var output=new List<TranscriptEvent>();var windowed=new ParakeetWindow(Guid.NewGuid(),1,2000,new(){WindowSeconds=2,LeftContextSeconds=1,RightContextSeconds=.5},audio=>Enumerable.Range(0,audio.Length/16000).Select(i=>((double)i*1000+100,(double)i*1000+300,"word"+((int)audio[0]+i))).ToList(),output.Add);
        var source=Enumerable.Range(0,7*16000).Select(i=>(float)(i/16000)).ToArray();for(int i=0;i<source.Length;i+=5120)windowed.Push(source[i..Math.Min(i+5120,source.Length)]);windowed.Finish();windowed.Finish();
        Assert(string.Join(" ",output.Select(e=>e.text))==string.Join(" ",Enumerable.Range(0,7).Select(i=>"word"+i)),"Parakeet overlap excluded once, final tail retained, finish idempotent");Assert(output.First().startMs==2100&&output.Last().endMs==8300&&output.All(e=>e.kind=="final"&&e.streamId==1),"Window word time and source identity preserved");
        var r1=new Resampler(48000);var r2=new Resampler(48000);var wave=Enumerable.Range(0,48000).Select(i=>(float)Math.Sin(i*2*Math.PI*1000/48000)).ToArray();
        var whole=r1.Push(wave);var pieces=new List<float>();for(int i=0;i<wave.Length;i+=960)pieces.AddRange(r2.Push(wave[i..(i+960)]));
        Assert(whole.Length==pieces.Count && whole.Zip(pieces).All(x=>Math.Abs(x.First-x.Second)<1e-5),"Resampler Blockkontinuität");
        var high=new Resampler(48000).Push(Enumerable.Range(0,48000).Select(i=>(float)Math.Sin(i*2*Math.PI*12000/48000)).ToArray());
        Assert(high.Skip(200).Select(x=>x*x).Average()<0.001,"Antialiasfilter");
        Assert(whole.Length+r1.Finish().Length==16000,"Resampler vollständiger Abschluss");Assert(r1.Finish().Length==0,"idempotenter Abschluss");
        var fractional=new Resampler(44100);int count=fractional.Push(new float[44100]).Length+fractional.Finish().Length;
        Assert(count==16000,"44,1 kHz rationales Verhältnis");
        var repeated=LatencyProbe.Align(["bitte","bitte","weiter"],["bitte","bitte"],true);
        Assert(repeated.consumed==2&&repeated.matches.Count==2,"zeitlich getrennte Wiederholungen in Referenz");
        var errors=LatencyProbe.Align(["eins","zwei"],["eins","drei","vier"],false);Assert(errors.distance==2,"WER Editdistanz");
        var queue=new FrameQueue(16000);Assert(queue.Enqueue(new(0,0,100,new float[16000]))==null,"Puffergrenze inklusive");
        var loss=queue.Enqueue(new(0,1,1_000_000_100,new float[8000]));Assert(loss?.StartNs==100&&loss.EndNs==1_000_000_100,"sichtbare Verlustzeitspanne");
        Assert(queue.BufferedSamples==8000&&queue.TryDequeue(out var fresh)&&fresh!.Reset,"Überlauf setzt nur betroffenen Stream zurück");
        Assert(queue.Enqueue(new(0,2,2_000_000_100,[],Finish:true))==null&&queue.TryDequeue(out var finish)&&finish!.Finish&&!finish.Reset,"Abschluss bleibt erhalten");
        Assert(!queue.TryDequeue(out _),"leerer Puffer");
        var spectrum=Spectrum.Measure(Enumerable.Range(0,256).Select(i=>(float)(0.2*Math.Sin(2*Math.PI*1000*i/16000))).ToArray());Assert(Array.IndexOf(spectrum,spectrum.Max())==3,"echtes 1-kHz-Spektralband");
        var rumble=Enumerable.Range(0,16000).Select(i=>(float)(.2*Math.Sin(2*Math.PI*20*i/16000))).ToArray();
        var filtered=new AudioPreprocessor().Process(rumble);Assert(filtered.Skip(1000).Select(x=>x*x).Average()<rumble.Skip(1000).Select(x=>x*x).Average()*.02,"20-Hz-Rumpeln gedämpft");
        var voice=Enumerable.Range(0,16000).Select(i=>(float)(.2*Math.Sin(2*Math.PI*1000*i/16000))).ToArray();
        Assert(new AudioPreprocessor().Process(voice).Skip(1000).Select(x=>x*x).Average()>voice.Skip(1000).Select(x=>x*x).Average()*.94,"1-kHz-Sprachband erhalten");
        var dc=new AudioPreprocessor().Process(Enumerable.Repeat(.2f,16000).ToArray());Assert(Math.Abs(dc[^1])<1e-6,"Gleichanteil entfernt");
        var blockFilter=new AudioPreprocessor();var blocks=blockFilter.Process(rumble[..4321]).Concat(blockFilter.Process(rumble[4321..])).ToArray();Assert(filtered.SequenceEqual(blocks),"Filter kontinuierlich über Blockgrenzen");blockFilter.Reset();Assert(blockFilter.Process(rumble).SequenceEqual(filtered),"Filterreset bei Streamlücke");
        Assert(new AudioPreprocessor().Process([float.NaN,float.PositiveInfinity,0]).All(float.IsFinite),"Ungültige Samples werden bereinigt");
        Assert(PortablePaths.Store(Path.Combine(PortablePaths.Root,"Transcripts"))=="Transcripts","Archivpfad bleibt beim Verschieben relativ");
        string sibling=Path.GetFullPath(Path.Combine(PortablePaths.Root,"..","Shared recordings"));Assert(!Path.IsPathRooted(PortablePaths.Store(sibling))&&PortablePaths.Resolve(PortablePaths.Store(sibling))==sibling,"Same-drive sibling archive is displayed/stored relatively without changing its target");
        string noSavePath=Path.Combine(Path.GetTempPath(),"tka-Scribe-no-save-"+Guid.NewGuid());var noSave=new SessionFiles(new AppSettings{SaveAudio=false,SaveText=false,Summary=new(){Enabled=false},DataFolder=noSavePath},_=>{});noSave.Begin(Clock.Ns,DateTimeOffset.UtcNow);noSave.Text("darf nicht gespeichert werden");Assert(!Directory.Exists(noSavePath)&&noSave.Folder.Length==0,"Speicherung aus erzeugt keine Sitzungs-/temporären Textdateien");
        Console.WriteLine("PASS: ABI, revisions, stable final text, separate streams, continuous resampling and antialiasing");return 0;
    }
    public static int Audio(string? playback=null)
    {
        try {
            int[] counts=[0,0];long[] ends=[0,0];int resets=0;var errors=new System.Collections.Concurrent.ConcurrentQueue<string>();
            void Receive(Frame f){if(f.Reset){Interlocked.Increment(ref resets);return;}Assert(f.StartNs>=ends[f.Stream],"Hardware capture timeline is monotonic");ends[f.Stream]=f.StartNs+(long)(f.Samples.Length/16000.0*1e9);Interlocked.Add(ref counts[f.Stream],f.Samples.Length);}
            var metadata=new System.Collections.Concurrent.ConcurrentQueue<object>();using var a=new Capture(0,false,Receive,errors.Enqueue,diagnostics:metadata.Enqueue);
            using var b=new Capture(1,true,Receive,errors.Enqueue,diagnostics:metadata.Enqueue);
            a.Start();b.Start();
            using var sound=playback==null?null:new NAudio.Wave.WaveFileReader(playback);
            using var output=playback==null?null:new NAudio.Wave.WaveOut();
            if(sound!=null){output!.Init(sound);output.Volume=0.1f;output.Play();}
            Thread.Sleep(3000);output?.Stop();
            string microphone=a.Name,loopback=b.Name;a.Dispose();b.Dispose();
            Console.WriteLine(JsonSerializer.Serialize(new{microphone,loopback,sampleCounts=counts,durationSeconds=3,resets,notices=errors,metadata}));Assert(counts[0]>16000,"Microphone delivers audio frames");Assert(!errors.Any(e=>e.Contains("queue overflow")),"0.12.9.11: no capture queue overflow on an idle system");Assert(resets<=4,$"0.12.9.11: the capture timeline is not cut packet by packet ({resets} resets in 3 s)");if(playback!=null)Assert(counts[1]>16000,"Loopback delivers playback frames");Assert(a.FatalError==null&&b.FatalError==null,string.Join("; ",errors));
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
    }
    public static async Task<int> Live(string playback)
    {
        int partials=0,finals=0,gaps=0;var sources=new HashSet<int>();var languages=new HashSet<string>();
        var engine=new Engine(e=>{lock(sources){sources.Add(e.streamId);if(e.kind=="partial")partials++;if(e.kind=="final")finals++;if(e.kind=="gap")gaps++;if(e.languageTag!=null)languages.Add(e.languageTag);}},Console.Error.WriteLine);
        try {
            await engine.Start(PortablePaths.Model,true,true);
            using var sound=new NAudio.Wave.WaveFileReader(playback);using var output=new NAudio.Wave.WaveOut();output.Init(sound);output.Play();
            await Task.Delay(sound.TotalTime+TimeSpan.FromSeconds(1));output.Stop();await engine.DisposeAsync();
            Console.WriteLine(JsonSerializer.Serialize(new{kind="live_capture_with_local_reference_playback",partialEvents=partials,finalEvents=finals,gaps,sources,languages}));return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.Message);await engine.DisposeAsync();return 1;}
    }
    public static int Asr(string model)
    {
        try {
            var watch=Stopwatch.StartNew();using var r=new Recognizer(model);double load=watch.Elapsed.TotalMilliseconds;
            var streams=new[]{r.Open(),r.Open()};int results=0;
            try {foreach(var s in streams){N.Check(N.nemo_speech_asr_stream_push_f32(s,new float[5120],5120,16000));N.Check(N.nemo_speech_asr_stream_finish(s));while(true){N.Check(N.nemo_speech_asr_stream_next(s,out var e));if(e==IntPtr.Zero)break;results++;N.nemo_speech_asr_result_destroy(e);}}}
            finally{foreach(var s in streams)N.nemo_speech_asr_stream_close(s);}
            Console.WriteLine(JsonSerializer.Serialize(new{kind="silence_smoke_only",loadMs=load,totalMs=watch.Elapsed.TotalMilliseconds,results,workingSetBytes=Process.GetCurrentProcess().WorkingSet64}));return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    public static async Task<int> Media(string folder)
    {
        var errors=new List<string>();var files=new SessionFiles(new AppSettings{DataFolder=folder},s=>errors.Add(s));long origin=Clock.Ns;files.Begin(origin,DateTimeOffset.UtcNow);
        for(int s=0;s<2;s++)files.Audio(new(s,0,origin,Enumerable.Range(0,16000).Select(i=>(float)(0.1*Math.Sin(2*Math.PI*(s==0?220:440)*i/16000))).ToArray()));
        files.Resume(origin+2_000_000_000);files.Audio(new(0,1,origin+2_000_000_000,new float[16000]));
        files.Text("[12:34:56] Microphone\nUTF-8-Test: prüfen, Größe, English.");await files.End();
        Assert(Path.GetFullPath(files.Folder)==Path.GetFullPath(folder),"Archivordner ist der gemeinsame Ordner; jede Aufnahme legt darin ihren eigenen Unterordner an");
        Assert(System.Text.RegularExpressions.Regex.IsMatch(files.BaseName,@"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}-\d{3}_[a-f0-9]{8}_part1$"),"Datierter identischer Basisname");
        var second=new SessionFiles(new AppSettings{DataFolder=folder,SaveAudio=false},_=>{});second.Begin(origin,files.StartUtc);second.Text("zweite Sitzung");await second.End();Assert(second.TextPath!=files.TextPath&&File.ReadAllText(files.TextPath).Contains("Größe"),"Identischer Startzeitpunkt überschreibt kein Archiv");
        Assert(File.Exists(files.AudioPath),string.Join(";",errors));Assert(File.ReadAllText(files.TextPath).Contains("Größe"),"UTF-8 Archiv");
        Assert(errors.Count==0&&!File.Exists(files.WorkPath),"MP3-Abschluss entfernt temporäre WAV erst nach erfolgreichem Export");
        using var mp3=new NAudio.Wave.Mp3FileReader(files.AudioPath);Assert(mp3.TotalTime.TotalMilliseconds>=2900&&mp3.TotalTime.TotalMilliseconds<3200,"MP3 erhält die Pause in der Zeitachse");Assert(mp3.WaveFormat.Channels==2,"getrennte Audiokanäle");
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{folder=files.Folder,mp3DurationMs=mp3.TotalTime.TotalMilliseconds,channels=mp3.WaveFormat.Channels,errors}));return 0;
    }
    public static int Drafts(string model,string wav)
    {
        using var input=new NAudio.Wave.WaveFileReader(wav);byte[] bytes=new byte[input.Length];int offset=0,n;while((n=input.Read(bytes,offset,bytes.Length-offset))>0)offset+=n;
        var resampler=new Resampler(input.WaveFormat.SampleRate);var samples=resampler.Push(Capture.Decode(bytes,offset,input.WaveFormat)).Concat(resampler.Finish()).ToArray();
        using var recognizer=new Recognizer(model);var emitted=new List<TranscriptEvent>();var drafts=new DraftWindow(emitted.Add,recognizer,"auto");drafts.Audio(samples,0);
        var session=Guid.NewGuid();drafts.Complete(new(1,session,0,0,1,"final",0,5500,"कृपया नमस्ते"));drafts.Complete(new(1,session,0,1,1,"final",5500,11000,"ask what you can do for your country"));
        Assert(emitted.Any(e=>e.segmentId==0&&e.revision>1&&System.Text.RegularExpressions.Regex.IsMatch(e.text,"[a-zA-Z]")),"Echte lokale Kontextkorrektur mit Wortzeiten");
        Assert(!emitted.Any(e=>e.kind=="final"),"jüngste Absätze bleiben vorläufig");drafts.Flush();Assert(emitted.Count(e=>e.kind=="final")==2,"Abschluss finalisiert Drafts");
        emitted.Clear();var five=new DraftWindow(emitted.Add,recognizer,"auto");for(int i=0;i<6;i++)five.Complete(new(1,session,0,i,1,"final",i*1000,(i+1)*1000,"original sentence"));Assert(emitted.Count(e=>e.kind=="final")==1&&emitted.First(e=>e.kind=="final").segmentId==0,"genau fünf jüngste Absätze bleiben grau");five.Flush();Assert(emitted.Count(e=>e.kind=="final")==6,"Stop schließt alle fünf Drafts ab");
        Console.WriteLine("PASS: echte lokale Zweitpass-Inferenz, Korrekturrevision und finale Freigabe; simuliertes falsches Erstresultat, keine Aussage über das gemeldete Gespräch.");return 0;
    }
    public static int FilterComparison(string model,string wav)
    {
        using var input=new NAudio.Wave.WaveFileReader(wav);byte[] bytes=new byte[input.Length];int read=0,n;while((n=input.Read(bytes,read,bytes.Length-read))>0)read+=n;
        var resampler=new Resampler(input.WaveFormat.SampleRate);var samples=resampler.Push(Capture.Decode(bytes,read,input.WaveFormat)).Concat(resampler.Finish()).ToArray();
        using var recognizer=new Recognizer(model);
        string raw=string.Join(" ",recognizer.Refine(samples,"en-US").Select(w=>w.Text));
        string filtered=string.Join(" ",recognizer.Refine(new AudioPreprocessor().Process(samples),"en-US").Select(w=>w.Text));
        var comparison=LatencyProbe.Align(LatencyProbe.Tokens(raw),LatencyProbe.Tokens(filtered),false);
        Console.WriteLine(JsonSerializer.Serialize(new{kind="single_english_reference_filter_comparison_not_quality_acceptance",raw,filtered,tokenDifference=comparison.distance,defaultEnabled=false}));return 0;
    }
    public static async Task<int> Session(string model,string wav,string output,bool filter=false,string[]? glossary=null,ModelOptions? configuration=null,string expected="country")
    {
        configuration??=new(){SelectedModel=Models.IdFor(model)};configuration.Validate();
        var errors=new List<string>();var files=new SessionFiles(new AppSettings{DataFolder=output,MicrophoneFilter=filter,Recognition=configuration},s=>errors.Add(s));var segments=new Segments();
        var nativeWarnings=new List<string>();var engine=new Engine(e=>segments.Apply(e),message=>{if(message.Contains("Glossary is not supported"))nativeWarnings.Add(message);Console.Error.WriteLine(message);}){AudioSink=files.Audio,Ready=files.Begin};
        try {
            await engine.Start(model,false,false,true,language:"auto",drafts:true,microphoneFilter:filter,glossary:glossary,configuration:configuration);
            using var input=new NAudio.Wave.WaveFileReader(wav);var resampler=new Resampler(input.WaveFormat.SampleRate);byte[] bytes=new byte[input.Length];int read=0,n;while((n=input.Read(bytes,read,bytes.Length-read))>0)read+=n;
            var audio=resampler.Push(Capture.Decode(bytes,read,input.WaveFormat)).Concat(resampler.Finish()).ToArray();
            long sequence=0;for(int i=0;i<audio.Length;i+=5120){var chunk=audio[i..Math.Min(i+5120,audio.Length)];long start=engine.OriginNs+(long)(i/16000.0*1e9);double delay=(start+(long)(chunk.Length/16000.0*1e9)-Clock.Ns)/1e6;if(delay>0)await Task.Delay(TimeSpan.FromMilliseconds(delay));engine.Enqueue(new(0,sequence++,start,chunk));}
            await engine.DisposeAsync();files.Text(string.Join("\n\n",segments.Ordered.Select(e=>$"[{files.StartUtc.ToLocalTime().AddMilliseconds(e.startMs):HH:mm:ss}] Microphone\n{e.text}")));await files.End();
            Assert(!engine.Failed&&errors.Count==0,"Sitzungsabschluss ohne Fehler");Assert(File.ReadAllText(files.TextPath).Contains(expected,StringComparison.OrdinalIgnoreCase),"Expected recognized or translated phrase in archive");Assert(File.Exists(files.AudioPath),"MP3 aus denselben Referenzframes");Assert(segments.Ordered.All(e=>e.kind=="final"),"Stop finalisiert vorläufige Absätze");
            Assert(nativeWarnings.Count==0,"Native Glossarunterstützung ohne Ignorieren/Deaktivieren");
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{mode="reference_replay_not_microphone",language="auto",recognition=configuration,glossaryTerms=glossary?.Length??0,nativeWarnings,microphoneFilter=filter,folder=files.Folder,segments=segments.Ordered.Count(),errors}));return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);await engine.DisposeAsync();await files.End();return 1;}
    }
    public static async Task<int> Timing(string model,string wav)
    {
        using var input=new NAudio.Wave.WaveFileReader(wav);byte[] bytes=new byte[input.Length];int read=0,n;while((n=input.Read(bytes,read,bytes.Length-read))>0)read+=n;
        var r=new Resampler(input.WaveFormat.SampleRate);var samples=new float[48000].Concat(r.Push(Capture.Decode(bytes,read,input.WaveFormat))).Concat(r.Finish()).ToArray();
        var results=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();
        await using var engine=new Engine(results.Enqueue,Console.Error.WriteLine,composeParagraphs:false);await engine.Start(model,false,false,true);
        long sequence=0;for(int i=0;i<samples.Length;i+=5120){var chunk=samples[i..Math.Min(i+5120,samples.Length)];for(int s=0;s<2;s++)engine.Enqueue(new(s,sequence++,engine.OriginNs+(long)(i/16000.0*1e9)+s*2_000_000_000L,chunk));await Task.Delay(320);}
        await engine.DisposeAsync();Assert(!engine.Failed,"Timing replay completes");
        var final=results.Where(e=>e.kind=="final"&&!string.IsNullOrWhiteSpace(e.text)).GroupBy(e=>e.streamId).ToDictionary(g=>g.Key,g=>g.OrderBy(e=>e.segmentId).ToArray());
        Assert(final.Count==2&&final[0].Length==final[1].Length&&final[0].Length>0,"Both source timelines produce matching segments");
        string quality="model";
        for(int i=0;i<final[0].Length;i++){Assert(final[0][i].timestampQuality==quality&&final[1][i].timestampQuality==quality,"Timestamp quality matches backend capability");Assert(Math.Abs(final[1][i].startMs-final[0][i].startMs-2000)<1,"Independent source offset preserved");}
        Assert(final[0][0].startMs>=2500,"Leading silence is excluded from paragraph onset");
        Console.WriteLine(JsonSerializer.Serialize(new{test="two_source_word_timestamps",leadingSilenceMs=3000,sourceOffsetMs=2000,segments=final.SelectMany(g=>g.Value).Select(e=>new{e.streamId,e.segmentId,e.startMs,e.timestampQuality})}));return 0;
    }
    // --secondpass-test <model> <wav>: the same audio through the engine as Balanced and as Accurate (second pass); both must complete with finished paragraphs, the second one with refined text.
    public static async Task<int> SecondPass(string model,string wav)
    {
        using var input=new NAudio.Wave.WaveFileReader(wav);byte[] bytes=new byte[input.Length];int read=0,n;while((n=input.Read(bytes,read,bytes.Length-read))>0)read+=n;
        var r=new Resampler(input.WaveFormat.SampleRate);var one=r.Push(Capture.Decode(bytes,read,input.WaveFormat)).Concat(r.Finish()).ToArray();var samples=new float[16000].Concat(Enumerable.Repeat(0,4).SelectMany(_=>one.Concat(new float[24000]))).Concat(new float[32000]).ToArray();
        async Task<(List<TranscriptEvent> Finals,int Refined,double Seconds)> Run(string level){
            var options=new ModelOptions{SelectedModel=Models.IdFor(model)};RecognitionAccuracy.Apply(options.Parakeet,level);var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();var watch=System.Diagnostics.Stopwatch.StartNew();
            await using var engine=new Engine(events.Enqueue,Console.Error.WriteLine);await engine.Start(model,false,false,true,drafts:true,configuration:options);
            long sequence=0;for(int i=0;i<samples.Length;i+=5120){engine.Enqueue(new(0,sequence++,engine.OriginNs+(long)(i/16000.0*1e9),samples[i..Math.Min(i+5120,samples.Length)]));await Task.Delay(320);}
            await engine.DisposeAsync();Assert(!engine.Failed,level+" replay completes");
            return (events.Where(e=>e.kind=="final"&&!string.IsNullOrWhiteSpace(e.text)).OrderBy(e=>e.segmentId).ToList(),engine.RefinedParagraphs,watch.Elapsed.TotalSeconds);
        }
        var balanced=await Run(RecognitionAccuracy.Balanced);var accurate=await Run(RecognitionAccuracy.Accurate);
        Assert(balanced.Finals.Count>0&&accurate.Finals.Count>0&&balanced.Refined==0,"Both levels produce finished paragraphs; Balanced does no second pass");
        Assert(accurate.Refined>=1,"The Accurate level replaces at least one paragraph with the text of the second pass");
        Assert(accurate.Finals.All(e=>e.words is {Length:>0}&&e.endMs>e.startMs),"Refined paragraphs keep word times");
        string Text(List<TranscriptEvent> f)=>string.Join(" ",f.Select(e=>e.text));
        Console.WriteLine(JsonSerializer.Serialize(new{test="second_pass_real_model",balanced=Text(balanced.Finals),accurate=Text(accurate.Finals),refinedParagraphs=accurate.Refined,balancedSeconds=Math.Round(balanced.Seconds,1),accurateSeconds=Math.Round(accurate.Seconds,1)}));return 0;
    }
    public static async Task<int> Dual(string model,string english,string german)
    {
        float[] Load(string path){using var input=new NAudio.Wave.WaveFileReader(path);byte[] bytes=new byte[input.Length];int count=0,n;while((n=input.Read(bytes,count,bytes.Length-count))>0)count+=n;var r=new Resampler(input.WaveFormat.SampleRate);return r.Push(Capture.Decode(bytes,count,input.WaveFormat)).Concat(r.Finish()).ToArray();}
        var audio=new[]{Load(english),Load(german)};
        async Task<string[]> Replay(int mask,bool reset=false){
            var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();var messages=new System.Collections.Concurrent.ConcurrentQueue<string>();await using var engine=new Engine(events.Enqueue,messages.Enqueue,composeParagraphs:false);await engine.Start(model,false,false,true,drafts:true);
            long sequence=0;for(int i=0;i<audio.Max(x=>x.Length);i+=5120){for(int s=0;s<2;s++)if((mask&(1<<s))!=0&&i<audio[s].Length){long time=engine.OriginNs+(long)(i/16000.0*1e9);if(reset&&s==0&&i==30720)engine.Enqueue(new(0,sequence++,time,[],Reset:true,GapStartNs:time));engine.Enqueue(new(s,sequence++,time,audio[s][i..Math.Min(i+5120,audio[s].Length)]));}await Task.Delay(320);}
            await engine.DisposeAsync();Assert(!engine.Failed,"Dual-source replay finalizes");Assert(!events.Any(e=>e.errorCode=="QUEUE_OVERFLOW"),"No source loses queued audio");
            return Enumerable.Range(0,2).Select(s=>string.Join(" ",events.Where(e=>e.streamId==s&&e.kind=="final").OrderBy(e=>e.segmentId).Select(e=>e.text))).ToArray();
        }
        var microphone=await Replay(1);var computer=await Replay(2);var parallel=await Replay(3);var interrupted=await Replay(3,true);
        string Normal(string value)=>string.Join(" ",LatencyProbe.Tokens(value));
        Assert(Normal(microphone[0])==Normal(parallel[0]),"Microphone recognition matches standalone replay while other language is active");Assert(Normal(computer[1])==Normal(parallel[1]),"Computer recognition matches standalone replay while microphone is active");Assert(Normal(computer[1])==Normal(interrupted[1]),"Microphone reset does not change computer recognition");Assert(parallel.All(x=>x.Length>0),"Both sources produce text");
        Console.WriteLine(JsonSerializer.Serialize(new{test="different_language_source_isolation",model=Models.IdFor(model),standalone=microphone[0],computer=computer[1],parallel,computerUnaffectedByMicrophoneReset=true}));return 0;
    }
}




