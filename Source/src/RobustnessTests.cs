using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace TkaScribe;
// 0.12.8.9 (user choice 2026-12-06): restart of a stopped or hung recognizer (S1/S2), longer recognition queue, no sampling while the dictation
// model only waits (P2), separate log retention for dictations (S3) and the call detection (O3).
internal static class RobustnessTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
    internal static void Unit(){
        // S2: the queue before the recognizer holds three minutes of audio (it held 10 s; the recognizer was seen to hang for 140–190 s).
        var queue=Engine.NewQueue();long time=0;FrameQueue.Loss? loss=null;for(int i=0;i<170*16000/5120;i++){loss??=queue.Enqueue(new(0,i,time,new float[5120]));time+=320_000_000;}
        Check(loss==null&&queue.BufferedSamples>=160*16000&&Engine.QueueSeconds>=180&&Engine.HangLimit<=TimeSpan.FromSeconds(60)&&Engine.MaximumRestarts>=2,"The recognition queue holds about three minutes; a hang is ended after at most a minute");
        // S3: recordings and dictations are kept apart.
        string dir=Path.Combine(Path.GetTempPath(),"tka-retention-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{
            var now=DateTime.UtcNow;
            for(int i=0;i<4;i++){string p=Path.Combine(dir,$"meeting{i}.jsonl");File.WriteAllText(p,"m");File.SetLastWriteTimeUtc(p,now.AddDays(-3).AddMinutes(i));}
            string old=Path.Combine(dir,"meeting-old.jsonl");File.WriteAllText(old,"m");File.SetLastWriteTimeUtc(old,now.AddDays(-(Diagnostics.KeepDays+2)));
            for(int i=0;i<25;i++){string p=Path.Combine(dir,$"{Diagnostics.DictationPrefix}{i:D2}.jsonl");File.WriteAllText(p,"d");File.SetLastWriteTimeUtc(p,now.AddMinutes(-60+i));}
            Diagnostics.PruneAll(dir,forDictation:true);
            var left=Directory.GetFiles(dir,"*.jsonl").Select(Path.GetFileName).ToArray();
            Check(left.Count(n=>n!.StartsWith("meeting")&&n!="meeting-old.jsonl")==4&&!left.Contains("meeting-old.jsonl")&&left.Count(n=>n!.StartsWith(Diagnostics.DictationPrefix))==Diagnostics.KeepDictations-1&&left.Contains(Diagnostics.DictationPrefix+"24.jsonl"),"Dictation logs no longer push out the logs of recordings; recording logs are kept for 30 days");
            string? previous=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT");Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",dir);
            try{var id=Guid.NewGuid();using(new Diagnostics(id,_=>{},dictation:true)){}Check(File.Exists(Path.Combine(dir,Diagnostics.DictationPrefix+id+".jsonl")),"A dictation writes its log under its own name");}
            finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",previous);}
        }finally{try{Directory.Delete(dir,true);}catch{}}
        // O3: call apps and the offers.
        Check(MeetingDetector.MeetingApp(["explorer","ms-teams"])=="Microsoft Teams"&&MeetingDetector.MeetingApp(["Zoom"])=="Zoom"&&MeetingDetector.MeetingApp(["handy","msedge","chrome","tka-Scribe"])==null,"Call apps are recognised by their process; dictation tools and browsers are not");
        var watch=new MeetingWatch();var t=new DateTime(2026,12,6,9,0,0,DateTimeKind.Utc);
        var cues=new List<MeetingCue>{watch.Feed("Zoom",false,t),watch.Feed("Zoom",false,t.AddSeconds(3)),watch.Feed("Zoom",false,t.AddSeconds(6)),watch.Feed("Zoom",true,t.AddSeconds(9)),watch.Feed(null,true,t.AddSeconds(15)),watch.Feed("Zoom",true,t.AddSeconds(18)),watch.Feed(null,true,t.AddSeconds(30)),watch.Feed(null,true,t.AddSeconds(39))};
        Check(cues.SequenceEqual([MeetingCue.None,MeetingCue.OfferStart,MeetingCue.None,MeetingCue.None,MeetingCue.None,MeetingCue.None,MeetingCue.None,MeetingCue.OfferStop])&&watch.App=="Zoom","A call is offered once after 3 s; a short gap does not end it; its end during a recording offers to stop");
        var quiet=new MeetingWatch();Check(quiet.Feed("Microsoft Teams",false,t)==MeetingCue.None&&quiet.Feed("Microsoft Teams",false,t.AddSeconds(4))==MeetingCue.OfferStart&&quiet.Feed(null,false,t.AddSeconds(30))==MeetingCue.Ended&&quiet.Feed("Microsoft Teams",false,t.AddSeconds(60))==MeetingCue.None&&quiet.Feed("Microsoft Teams",false,t.AddSeconds(64))==MeetingCue.OfferStart,"A call that ends without a recording only closes the offer; the next call is offered again");
        var running=new MeetingWatch();Check(running.Feed("Webex",true,t)==MeetingCue.None&&running.Feed(null,false,t.AddSeconds(5))==MeetingCue.None&&running.Feed(null,false,t.AddSeconds(40))==MeetingCue.Ended,"After a recording was stopped by hand, the end of the call asks nothing");
        var processes=MeetingDetector.CaptureProcesses();var probe=Stopwatch.StartNew();for(int i=0;i<10;i++)MeetingDetector.CaptureProcesses();probe.Stop();
        Check(probe.ElapsedMilliseconds<3000,$"Reading which programs use a microphone is quick ({probe.Elapsed.TotalMilliseconds/10:F1} ms per check, {processes.Count} other programs right now)");
        Check(new AppSettings().MeetingDetection,"Call detection is on by default");
        // 0.15.3.1: sleep is no hang (2026-12-18: 157 s of sleep ended a healthy recognizer), a minute without an answer while awake is one.
        var answers=new AnswerWatch();double at=0;for(int i=0;i<10;i++)answers.Feed(at+=1,1,true);double asleep=answers.Feed(at+=157,1,true),awake=0;for(int i=0;i<50;i++)awake=answers.Feed(at+=1,1,true);
        Check(asleep<=9+AnswerWatch.LongestStep&&awake>=50&&answers.Feed(at+=1,2,true)==0&&answers.Feed(at+=1,2,true)==1&&answers.Feed(at+=1,2,false)==0,$"Time in sleep mode does not count as a recognizer that hangs ({asleep:F0} s after 157 s of sleep)");
        KeepAwake.Unit();CrashGuard.Unit();AppClipboard.Unit();Check(new AppSettings().KeepAwake,"The PC is kept awake while recording by default");
        Check(MainWindow.FreeSpace(Path.GetTempPath()) is >0&&MainWindow.FreeSpace(@"Q:\no such drive")==null,"The free space of a folder is known; an unknown drive gives none");
        Check(MainWindow.RecordingDrive(Path.Combine(Path.GetTempPath(),"tka-not-there","Recordings")) is {} near&&MainWindow.FreeSpace(near) is >0&&MainWindow.RecordingDrive(@"Q:\no such drive\x")==null,"The drive is also checked when the folder of the recording does not exist yet");
    }
    // --ui-test: the notice of a detected call and its end.
    internal static async Task CheckUi(MainWindow window){
        var t=DateTime.UtcNow;window.MeetingSeen("Microsoft Teams",t);window.MeetingSeen("Microsoft Teams",t.AddSeconds(4));await Task.Delay(300);
        var prompt=MeetingPrompt.Current;
        Check(prompt!=null&&prompt.IsVisible&&!prompt.IsActive&&prompt.Topmost&&MeetingPrompt.Kind==MeetingCue.OfferStart&&Find(prompt,"Start recording")&&Find(prompt,"Microsoft Teams is using the microphone"),"A detected call shows the notice to start a recording, on top and without taking the focus");
        var area=SystemParameters();Check(prompt!.Left+prompt.ActualWidth<=area.Right+1&&prompt.Top+prompt.ActualHeight<=area.Bottom+1&&prompt.Left>area.Right-prompt.ActualWidth-40,"The notice sits at the bottom right of the screen");
        window.MeetingSeen(null,t.AddSeconds(30));await Task.Delay(100);
        Check(MeetingPrompt.Current==null,"The notice closes when the call ends before anything was recorded");
        await window.CheckSafety();
        static System.Windows.Rect SystemParameters()=>System.Windows.SystemParameters.WorkArea;
        static bool Find(System.Windows.DependencyObject root,string text){
            if(root is System.Windows.Controls.TextBlock b&&b.Text.Contains(text))return true;if(root is System.Windows.Controls.ContentControl c&&c.Content is string s&&s.Contains(text))return true;
            int n=System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);for(int i=0;i<n;i++)if(Find(System.Windows.Media.VisualTreeHelper.GetChild(root,i),text))return true;return false;
        }
    }
    [DllImport("ntdll.dll")]static extern int NtSuspendProcess(IntPtr handle);
    // --restart-test <model.gguf> <speech.wav>: the real recognizer is ended (as by a crash or a driver reset) and then frozen (a hang); both times a
    // new worker continues the transcript, the audio it had not confirmed is sent again, and the dictation model that only waits writes no samples.
    internal static async Task<int> Restart(string model,string wav){
        float[] audio;using(var input=new NAudio.Wave.WaveFileReader(wav)){byte[] bytes=new byte[input.Length];int count=0,n;while((n=input.Read(bytes,count,bytes.Length-count))>0)count+=n;var r=new Resampler(input.WaveFormat.SampleRate);audio=r.Push(Capture.Decode(bytes,count,input.WaveFormat)).Concat(r.Finish()).ToArray();}
        string logs=Path.Combine(Path.GetTempPath(),"tka-restart-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(logs);Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",logs);
        var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();var messages=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var limit=Engine.HangLimit;Engine.HangLimit=TimeSpan.FromSeconds(4);
        try{
            await using var engine=new Engine(events.Enqueue,messages.Enqueue,composeParagraphs:false){ProbeRole="dictation",OwnsDiagnostics=false,FinalizationTimeout=TimeSpan.FromSeconds(60)};
            await engine.Start(model,false,false,true);
            long sequence=0,offset=0;
            void Feed(){for(int i=0;i<audio.Length;i+=5120){engine.Enqueue(new(0,sequence++,engine.OriginNs+offset,audio[i..Math.Min(i+5120,audio.Length)]));offset+=(long)(Math.Min(5120,audio.Length-i)/16000.0*1e9);}for(int k=0;k<5;k++){engine.Enqueue(new(0,sequence++,engine.OriginNs+offset,new float[5120]));offset+=320_000_000;}
                // the window is finished as at a pause in the audio, so its text becomes final
                engine.Enqueue(new(0,sequence++,engine.OriginNs+offset,[],Reset:true,GapStartNs:engine.OriginNs+offset));}
            async Task Wait(Func<bool> done,int seconds,string what){var w=Stopwatch.StartNew();while(!done()){if(w.Elapsed.TotalSeconds>seconds)throw new TimeoutException(what+": "+string.Join(" | ",messages.TakeLast(4)));await Task.Delay(100);}}
            // 0.15.6.1: computer audio that stops: the last sentence comes at the pause, and the next sentence is recognized in a window of its own.
            long heard=engine.OriginNs;int Said()=>events.Count(e=>e.kind=="final"&&e.streamId==1&&e.text.Trim().Length>0);
            void Say(){for(int i=0;i<audio.Length;i+=5120){var part=audio[i..Math.Min(i+5120,audio.Length)];engine.Enqueue(new(1,sequence++,heard,part));heard+=(long)(part.Length/16000.0*1e9);}}
            string Heard()=>string.Join(" ",events.Where(e=>e.kind=="final"&&e.streamId==1).OrderBy(e=>e.segmentId).Select(e=>e.text));
            Say();await Wait(()=>engine.PendingSamples==0&&engine.UnconfirmedForTest==0,60,"audio before the pause");await Task.Delay(1500);string sofar=Heard();engine.Enqueue(new(1,sequence++,heard,[],Pause:true));await Wait(()=>Heard().Length>sofar.Length,20,"the end of the sentence at the pause");
            string once=Heard();int parts=Said();Say();engine.Enqueue(new(1,sequence++,heard,[],Pause:true));await Wait(()=>Said()>=2*parts,60,"the sentence after the pause");await Task.Delay(500);
            Check(Heard()==once+" "+once,"At a pause of the computer audio the rest of the sentence comes at once, and the next one is complete");
            Feed();await Wait(()=>engine.PendingSamples==0&&events.Any(e=>e.kind=="final"&&e.streamId==0),60,"first speech");await Task.Delay(1500);
            string log=Directory.GetFiles(logs,Diagnostics.DictationPrefix+"*.jsonl").Single();int Resources()=>Shared(log).Count(l=>l.Contains("\"kind\":\"resources\""));
            await Task.Delay(6000);int before=Resources();await Task.Delay(4000);int idle=Resources()-before;
            Check(idle<=1,$"A recognizer that only waits writes no load samples ({idle} in 4 s)");
            engine.KillWorkerForTest();await Wait(()=>engine.Restarts==1&&messages.Any(m=>m.StartsWith("Recognition restarted",StringComparison.Ordinal)),90,"restart after the worker ended");
            Feed();await Wait(()=>events.Any(e=>e.kind=="final"&&e.segmentId>=1_000_000_000),90,"speech after the restart");
            // 0.15.3.1: a worker that hangs while it is given a whole dictation: the dictation goes on after its limit, and the hang is noticed.
            var worker=engine.WorkerForTest!;NtSuspendProcess(worker.Handle);var limited=Stopwatch.StartNew();string? whole=await engine.Whole(audio,false,TimeSpan.FromSeconds(2));
            Check(whole==null&&limited.Elapsed.TotalSeconds<6,$"A dictation does not wait without end for a recognizer that hangs ({limited.Elapsed.TotalSeconds:F1} s)");Feed();
            await Wait(()=>engine.Restarts==2&&messages.Count(m=>m.StartsWith("Recognition restarted",StringComparison.Ordinal))>=2,120,"restart after a hang");
            await Wait(()=>events.Any(e=>e.kind=="final"&&e.segmentId>=2_000_000_000),90,"speech after the hang");
            // 0.15.3.1: many open frames. Two were enough to block the program and the new worker for ever (2026-12-18).
            await Wait(()=>engine.UnconfirmedForTest<=2&&engine.PendingSamples==0,60,"quiet before the third restart");int open=0;
            engine.HoldRestartForTest=async()=>{for(int i=0;i<500&&engine.UnconfirmedForTest<20;i++)await Task.Delay(20);open=engine.UnconfirmedForTest;};
            engine.KillWorkerForTest();Feed();Feed();var replay=Stopwatch.StartNew();
            await Wait(()=>events.Any(e=>e.kind=="final"&&e.segmentId>=3_000_000_000)&&engine.UnconfirmedForTest<=2,60,"speech after a restart with many open frames");
            Check(open>=20,$"The recognizer goes on after a restart with {open} open frames ({replay.Elapsed.TotalSeconds:F1} s)");
            await engine.DisposeAsync();
            var finals=events.Where(e=>e.kind=="final"&&e.text.Trim().Length>0).ToList();var notes=events.Where(e=>e.errorCode=="RECOGNITION_RESTART"&&e.streamId==0).ToList();
            Check(!engine.Failed&&engine.Restarts==3&&notes.Count==3,"Recognition is started again after the worker ended and after it hung; a note marks each place");
            Check(finals.Any(e=>e.segmentId<1_000_000_000)&&finals.Any(e=>e.segmentId>=1_000_000_000&&e.segmentId<2_000_000_000)&&finals.Any(e=>e.segmentId>=2_000_000_000),"Every worker contributes text; segments of a restarted worker do not collide with earlier ones: "+string.Join(" | ",events.Where(e=>e.kind is "final" or "gap").Select(e=>$"{e.kind} {e.segmentId} {e.startMs:F0} {e.text}")));
            Check(finals.GroupBy(e=>(e.streamId,e.segmentId)).All(g=>g.Count()==1)&&!events.Any(e=>e.errorCode=="QUEUE_OVERFLOW"),"No text replaces another and no queued audio is dropped");
            string Words(IEnumerable<TranscriptEvent> part)=>string.Join(" ",part.OrderBy(e=>e.startMs).Select(e=>e.text));
            var third=finals.Where(e=>e.segmentId>=2_000_000_000&&e.segmentId<3_000_000_000).ToList();
            Check(Words(third).Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=Words(finals.Where(e=>e.segmentId<1_000_000_000&&e.streamId==0)).Split(' ',StringSplitOptions.RemoveEmptyEntries).Length*0.6,"The audio sent while the worker hung is recognised after the restart");
            Console.WriteLine(JsonSerializer.Serialize(new{test="recognizer_restart",restarts=engine.Restarts,first=Words(finals.Where(e=>e.segmentId<1_000_000_000&&e.streamId==0)),afterCrash=Words(finals.Where(e=>e.segmentId>=1_000_000_000&&e.segmentId<2_000_000_000)),afterHang=Words(third),idleSamples=idle}));
            return 0;
        }finally{Engine.HangLimit=limit;Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",null);try{Directory.Delete(logs,true);}catch{}}
    }
    static string[] Shared(string path){using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);using var reader=new StreamReader(stream);return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries);}
}
