using System.Diagnostics;
using System.Text.Json;
using NAudio.Wave;
namespace TkaScribe;

internal static class RecordingTests
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    static readonly DateTimeOffset Utc=new(2026,10,28,22,59,45,TimeSpan.Zero);
    const long Origin=1_000_000_000;
    static long Ns(long sample)=>Origin+sample*62500;
    static float Value(int stream,int i)=>(float)((stream==0?.24:.16)*Math.Sin(i*(stream==0?.073:.041)));
    static void Feed(SessionFiles files,int stream,int start,int count){for(int i=0;i<count;i+=5120){int at=start+i,n=Math.Min(5120,count-i);files.Audio(new(stream,at,Ns(at),Enumerable.Range(at,n).Select(x=>Value(stream,x)).ToArray()));}}
    internal static void Unit(){
        AudioFirst();TextsInBackground();
        Check(new AppSettings().RecordingSegmentSeconds==1800&&!new AppSettings().StartWithWindows,"30-minute parts and disabled autostart are defaults");
        Check(RecordingOptions.Normalize(-1)==1800&&RecordingOptions.Normalize(30)==30&&RecordingOptions.Normalize(7200)==7200,"Recording interval validation");
        var config=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings{RecordingSegmentSeconds=300,StartWithWindows=true}))!;Check(config.RecordingSegmentSeconds==300&&config.StartWithWindows,"Recording and startup preferences roundtrip");
        Check(WindowsStartup.CommandFor(@"C:\Portable folder\tka-Scribe.exe")=="\"C:\\Portable folder\\tka-Scribe.exe\" --startup","Windows startup quotes the portable launcher and uses hidden startup mode");
        string scope="test-"+Guid.NewGuid();using var first=new DesktopInstance(scope);Check(first.First&&Task.Run(()=>{using var second=new DesktopInstance(scope);return !second.First;}).GetAwaiter().GetResult(),"Only one desktop instance owns a portable application scope");
        // Control requests of a second process arrive through the user-only pipe; unknown numbers are ignored and nothing is broadcast.
        {var got=new System.Collections.Concurrent.ConcurrentQueue<int>();first.ShowRequested=()=>got.Enqueue(0);first.CommandRequested=got.Enqueue;
            bool sent=Task.Run(()=>{using var second=new DesktopInstance(scope);return second.SendCommand(3)&&second.ShowExisting()&&second.SendCommand(DesktopInstance.MaximumCommand)&&!second.SendCommand(0)&&!second.SendCommand(DesktopInstance.MaximumCommand+1)&&!second.SendCommand(-1);}).GetAwaiter().GetResult();
            for(int wait=0;wait<100&&got.Count<3;wait++)Thread.Sleep(30);
            Check(sent&&got.ToArray().SequenceEqual(new[]{3,0,DesktopInstance.MaximumCommand}),"A second process hands show and control requests to the running app through the user-only pipe, in order; invalid commands are not sent");
            using var stranger=new DesktopInstance("test-"+Guid.NewGuid());Check(stranger.First,"Another application scope has its own instance and pipe");
            Check(typeof(DesktopInstance).GetMethods(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).All(m=>m.Name is not ("PostMessage" or "RegisterWindowMessage")),"No broadcast window message is used for control requests");}
        Console.WriteLine("PASS: recording interval defaults/validation, settings roundtrip and quoted per-user startup command");
        Gaps();Retitle();Duration();
    }
    // 0.12.7.2 (user request 2026-12-03): one folder per meeting; the parts of a long recording are files ending in "_part1", "_part2" in
    // it. After the recording is saved the folder gets the length of the whole meeting ("(2 min)"); a topic added later goes before the
    // length and into every file name before "_partN"; the length is added only once and not before the files are complete.
    // Stop finishes the MP3 before the texts are complete; texts written afterwards are kept and nothing is left behind.
    static void AudioFirst(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-audio-first-"+Guid.NewGuid().ToString("N"));
        try{
            int encoded=0;var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=60,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{encoded++;File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(Origin,Utc);
            Feed(files,0,0,90*16000);files.EndAudio().GetAwaiter().GetResult();
            Check(files.AudioPaths.Length==2&&files.AudioPaths.All(File.Exists)&&Directory.GetFiles(files.MeetingFolder,"*.wav").Length==0,"The MP3s are complete before the texts are");
            Check(Throws(()=>files.AddDuration()),"The recording still counts as being saved");
            files.Transcript([new(Utc.AddSeconds(2),"Microphone","First."),new(Utc.AddSeconds(125),"Microphone","Late, in a part without audio.")]);files.Translation("German",[new(Utc.AddSeconds(2),"Microphone","Erstens.")]);
            int before=encoded;files.End().GetAwaiter().GetResult();var lengths=files.PartLengths();
            Check(encoded==before&&Directory.GetFiles(files.MeetingFolder,"*.wav").Length==0&&Directory.GetFiles(folder,"*.lock").Length==0,"Ending encodes nothing twice and leaves no work or lock file");
            Check(lengths.Length==3&&Math.Abs(lengths[0].Seconds-60)<.1&&Math.Abs(lengths[1].Seconds-30)<.1&&files.TextPaths.Any(p=>File.ReadAllText(p).Contains("Late, in a part"))&&Directory.GetFiles(files.MeetingFolder,"*.translation-*").Length==1,"Texts written after the audio are kept; lengths are right");
            Check(files.AddDuration().Count==0,"Afterwards the recording gets its final names");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: Stop finishes the MP3s first; later texts are kept");
    }
    // 0.14.0.7: the window must not wait for the drive. A slow write does not hold up the caller, the newest text wins, Stop waits for it, and
    // neither a text nor the recording waits while a finished part is copied for the MP3.
    static void TextsInBackground(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-texts-"+Guid.NewGuid().ToString("N"));
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=30,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(Origin,Utc);
            RecordedText[] Say(string text)=>[new(Utc.AddSeconds(2),"Microphone",text)];
            int writes=0;files.WritingTextForTest=()=>{writes++;Thread.Sleep(300);};
            var watch=Stopwatch.StartNew();for(int i=0;i<20;i++)files.TranscriptLater(Say("Version "+i+"."));long handed=watch.ElapsedMilliseconds;
            files.TextsWritten().GetAwaiter().GetResult();Check(handed<150&&File.ReadAllText(files.TextPath).Contains("Version 19."),$"Handing over a text does not wait for the drive ({handed} ms) and the newest text is saved");
            Check(writes<=3,$"Texts that were overtaken are not written ({writes} writes)");
            files.TranscriptLater(Say("Older."));Thread.Sleep(30);files.TranscriptLater(Say("Waiting."));files.Transcript(Say("Newest."));files.TextsWritten().GetAwaiter().GetResult();
            Check(File.ReadAllText(files.TextPath).Contains("Newest."),"A text written directly is not replaced by an older one that was waiting");
            bool free=false;files.CopyingForTest=()=>{files.WritingTextForTest=null;free=Task.Run(()=>files.Transcript(Say("During the copy."))).Wait(3000);files.CopyingForTest=null;};
            Feed(files,0,0,31*16000);files.CheckpointAsync(Ns(31*16000)).GetAwaiter().GetResult();
            Check(free&&File.Exists(files.AudioPaths[0]),"Copying a finished part for its MP3 holds up neither texts nor recording");
            files.WritingTextForTest=()=>Thread.Sleep(200);files.TranscriptLater(Say("Last words."));files.TranslationLater("German",Say("Letzte Worte."));files.End().GetAwaiter().GetResult();
            Check(File.ReadAllText(files.TextPath).Contains("Last words.")&&Directory.GetFiles(files.MeetingFolder,"*.translation-*").Length==1,"Stop waits until every text is saved");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: transcript and translation are saved in the background without holding up the window");
    }
    static void Duration(){
        Check(SessionFiles.DurationLabel(0)=="(1 min)"&&SessionFiles.DurationLabel(29)=="(1 min)"&&SessionFiles.DurationLabel(90)=="(2 min)"&&SessionFiles.DurationLabel(754)=="(13 min)"&&SessionFiles.DurationLabel(3600)=="(60 min)","The length is given in whole minutes, at least one");
        string folder=Path.Combine(Path.GetTempPath(),"tka-duration-"+Guid.NewGuid().ToString("N"));
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=60,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(Origin,Utc);
            Check(Throws(()=>files.AddDuration()),"A recording that is still being saved gets no length yet");
            Feed(files,0,0,100*16000);Feed(files,1,0,100*16000);files.Transcript([new(Utc.AddSeconds(2),"Microphone","First part."),new(Utc.AddSeconds(70),"Computer audio","Second part.")]);files.Translation("German",[new(Utc.AddSeconds(70),"Computer audio","Zweiter Teil.")]);files.Summary("Summary text.");
            var during=Directory.GetDirectories(folder).Select(d=>Path.GetFileName(d)!).ToArray();
            Check(during.Length==1&&files.CurrentPartFolder==Path.Combine(folder,during[0]),"While recording, every part lies in the one meeting folder: "+string.Join(", ",during));
            files.End().GetAwaiter().GetResult();var lengths=files.PartLengths();
            Check(lengths.Length==2&&Math.Abs(lengths[0].Seconds-60)<.1&&Math.Abs(lengths[1].Seconds-40)<.1,"Each part knows its length: "+string.Join(", ",lengths.Select(l=>l.Seconds)));
            string meeting=during[0];var names=Directory.GetFiles(Path.Combine(folder,meeting)).Select(f=>Path.GetFileName(f)!).ToHashSet();
            foreach(string name in new[]{"_part1_ParakeetU.txt","_part1.mp3","_part1.json","_part2_ParakeetU.txt","_part2.mp3","_part2.json","_part2.translation-German_TGemma4B.txt",".summary.txt"})Check(names.Contains(meeting+name),"The meeting folder holds "+meeting+name+": "+string.Join(", ",names));
            Check(files.TextPaths.All(p=>Path.GetDirectoryName(p)==Path.Combine(folder,meeting)),"All transcript parts lie in the meeting folder");
            var failed=files.AddDuration();var dirs=Directory.GetDirectories(folder).Select(d=>Path.GetFileName(d)!).ToArray();
            Check(failed.Count==0&&dirs.Length==1&&dirs[0]==meeting+" (2 min)","The meeting folder ends with the length of the whole meeting: "+string.Join(", ",dirs));
            Check(File.Exists(Path.Combine(folder,dirs[0],meeting+"_part2-2.mp3"))&&File.Exists(Path.Combine(folder,dirs[0],meeting+"_part1-2_ParakeetU.txt"))&&File.Exists(files.SummaryPath)&&Path.GetFileName(files.SummaryPath)==meeting+".summary.txt","Once saved, the parts are numbered as part n of all (\"_part1-2\", \"_part2-2\"); the summary keeps its name");
            using(var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,dirs[0],meeting+"_part1-2.json"))))Check(Math.Abs(meta.RootElement.GetProperty("durationSeconds").GetDouble()-60)<.1&&meta.RootElement.GetProperty("meetingFolder").GetString()==dirs[0],"The metadata hold the length of the part and the folder name");
            Check(files.AddDuration().Count==0&&Directory.GetDirectories(folder).Select(d=>Path.GetFileName(d)!).SequenceEqual(dirs),"The length is added only once");
            files.Retitle("Projekt Atlas");var titled=Directory.GetDirectories(folder).Select(d=>Path.GetFileName(d)!).ToArray();
            Check(titled.Length==1&&titled[0]==meeting+"_Projekt-Atlas (2 min)","A topic added afterwards goes before the length: "+string.Join(", ",titled));
            var renamed=Directory.GetFiles(Path.Combine(folder,titled[0])).Select(f=>Path.GetFileName(f)!).ToHashSet();
            foreach(string name in new[]{"_part1-2_ParakeetU.txt","_part2-2.mp3","_part2-2.translation-German_TGemma4B.txt",".summary.txt"})Check(renamed.Contains(meeting+"_Projekt-Atlas"+name),"Renamed with the topic: "+name+": "+string.Join(", ",renamed));
            Check(files.TextPath.EndsWith(meeting+"_Projekt-Atlas_part1-2_ParakeetU.txt")&&File.Exists(files.TextPath),"The transcript path follows the topic");
            files.Summary("Later summary.");Check(File.Exists(files.SummaryPath)&&Directory.GetDirectories(folder).Length==1,"Later writes use the new names; no second folder appears");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: one folder per meeting: parts as _part1/_part2 files, the folder gets the meeting length, a later topic goes before it");
    }
    // A topic suffix added after Stop: folders and every file named like a part are renamed, the metadata name the topic, later writes
    // use the new names and nothing reappears under the old ones; a second suffix or a recording still being saved is refused.
    static void Retitle(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-retitle-"+Guid.NewGuid().ToString("N"));
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=30,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(Origin,Utc);
            Check(Throws(()=>files.Retitle("Too early")),"A recording that is still being saved is not renamed");
            Feed(files,0,0,40*16000);Feed(files,1,0,40*16000);
            files.Transcript([new(Utc.AddSeconds(2),"Microphone","First part."),new(Utc.AddSeconds(35),"Computer audio","Second part.")]);files.Translation("German",[new(Utc.AddSeconds(2),"Microphone","Erster Teil.")]);files.Summary("Summary text.");
            files.End().GetAwaiter().GetResult();string old=Path.GetFileName(Directory.GetDirectories(folder).Single())!;
            File.WriteAllText(Path.Combine(folder,old,old+"_part1.mp4"),"video");File.WriteAllText(Path.Combine(folder,old,old+".screen-ocr.txt"),"ocr");File.WriteAllText(Path.Combine(folder,old,"S_2026-10-28_23-59-46_display1.jpg"),"shot");
            var (topic,failed)=files.Retitle("Projekt Atlas / Q4");
            var dirs=Directory.GetDirectories(folder).Select(d=>Path.GetFileName(d)!).ToArray();
            Check(topic=="Projekt-Atlas-Q4"&&failed.Count==0&&dirs.Length==1&&dirs[0]==old+"_Projekt-Atlas-Q4","The meeting folder gets the topic suffix: "+string.Join(", ",dirs));
            string a=Path.Combine(folder,dirs[0]),stem=dirs[0];
            foreach(string suffix in new[]{"_part1_ParakeetU.txt","_part1.mp3","_part1.json","_part2_ParakeetU.txt","_part1.translation-German_TGemma4B.txt","_part1.mp4",".summary.txt",".screen-ocr.txt"})Check(File.Exists(Path.Combine(a,stem+suffix)),"Renamed: "+suffix);
            Check(File.Exists(Path.Combine(a,"S_2026-10-28_23-59-46_display1.jpg"))&&!Directory.EnumerateFiles(a).Any(f=>Path.GetFileName(f).StartsWith(old+"_part")||Path.GetFileName(f).StartsWith(old+".")),"Screenshots keep their names; no file keeps the old meeting name");
            foreach(string suffix in new[]{"_part1_ParakeetU.txt",".summary.txt","_part1.translation-German_TGemma4B.txt"})Check(File.ReadAllText(Path.Combine(a,stem+suffix)).StartsWith(SpeakerNotice.Text+"\n\n"),"The speaker notice stands above the saved "+suffix);
            using(var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(a,stem+"_part1.json"))))Check(meta.RootElement.GetProperty("topic").GetString()=="Projekt-Atlas-Q4","The metadata name the topic");
            files.Translation("German",[new(Utc.AddSeconds(2),"Microphone","Erster Teil, später.")]);files.Summary("Later summary.");
            Check(Directory.GetDirectories(folder).Length==1&&File.ReadAllText(Path.Combine(a,stem+"_part1.translation-German_TGemma4B.txt")).Contains("später")&&File.ReadAllText(files.SummaryPath)==SpeakerNotice.Prepend("Later summary.")&&files.SummaryPath.Contains("Projekt-Atlas-Q4"),"Later writes use the new names; the old folder does not come back");
            Check(Throws(()=>files.Retitle("Second")),"A recording with a topic suffix is not renamed again");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: a topic suffix added after Stop renames the part folders and files and the metadata");
    }
    static bool Throws(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    // Sleep mode during a recording (measured 2026-11-20: three silent one-hour MP3 parts of 55 MB each): 5-minute parts, 10 s of audio,
    // nothing for 990 s, then audio again. No part is written for the silent time, the first part ends with its audio, the part after the
    // wake-up begins just before its audio; the time stamps stay true.
    static void Gaps(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-gap-"+Guid.NewGuid().ToString("N"));
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=300,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(Origin,Utc);
            Feed(files,0,0,10*16000);Feed(files,1,0,10*16000);files.Pulse(Ns(10*16000));
            Feed(files,0,1000*16000,10*16000);Feed(files,1,1000*16000+800,10*16000);
            files.Transcript([new(Utc.AddSeconds(2),"Microphone","Before the sleep phase."),new(Utc.AddSeconds(1001),"Microphone","After the sleep phase.")]);
            files.End().GetAwaiter().GetResult();
            string meeting=Directory.GetDirectories(folder).Single();var dirs=Directory.GetFiles(meeting,"*.mp3").Select(f=>Path.GetFileNameWithoutExtension(f)!).OrderBy(d=>d).ToArray();
            Check(dirs.Length==2&&dirs[0].EndsWith("_part1")&&dirs[1].EndsWith("_part4")&&Directory.GetFiles(meeting,"*.txt").Length==2,"The silent time of a sleep phase gets no transcript parts: "+string.Join(", ",dirs));
            long Samples(string dir)=>(new FileInfo(Path.Combine(meeting,dir+".mp3")).Length-44)/4;
            Check(Samples(dirs[0])==10*16000,$"A part ends with its last audio before a long gap instead of minutes of silence ({Samples(dirs[0])} samples)");
            long expected=(1000*16000+800+10*16000)-(900*16000)-(100*16000-SessionFiles.OffsetHeadroom);
            Check(Samples(dirs[1])==expected,$"The part after the wake-up begins just before its first audio ({Samples(dirs[1])} of {expected} samples)");
            using var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(meeting,dirs[1]+".json")));
            Check(meta.RootElement.GetProperty("audioStartUtc").GetDateTimeOffset()==Utc.AddSeconds(900+100-SessionFiles.OffsetHeadroom/16000.0),"The metadata say where the audio of the part begins");
            Check(File.ReadAllText(Path.Combine(meeting,dirs[0]+"_ParakeetU.txt")).Contains("Before the sleep phase.")&&File.ReadAllText(Path.Combine(meeting,dirs[1]+"_ParakeetU.txt")).Contains("After the sleep phase."),"Texts stay with their parts");
            Check(!Directory.EnumerateFiles(folder,"*.work.wav",SearchOption.AllDirectories).Any(),"No work files are left");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: a sleep phase writes no silent recording parts; parts end and begin with their audio");
    }
    internal static async Task<int> CrashChild(string folder){
        var files=new SessionFiles(new(){DataFolder=folder,RecordingSegmentSeconds=30},_=>{});files.Begin(Origin,Utc);
        Feed(files,0,0,31*16000);Feed(files,1,0,31*16000);
        files.Transcript([new(Utc.AddSeconds(2),"Microphone","Synthetic checkpoint before boundary."),new(Utc.AddSeconds(30.2),"Computer audio","Synthetic checkpoint after boundary.")]);
        await files.CheckpointAsync(Ns(31*16000));
        // Deliberately bypass End/Dispose/finally. No Windows fault dialog.
        Process.GetCurrentProcess().Kill();await Task.Delay(-1);return 99;
    }
    internal static async Task<int> Run(string folder){
        folder=Path.Combine(folder,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);var errors=new List<string>();string normal=Path.Combine(folder,"boundaries");var files=new SessionFiles(new(){DataFolder=normal,RecordingSegmentSeconds=30},errors.Add);files.Begin(Origin,Utc);
        const int total=90*16000+9137;
        // All mic data arrives first; the computer source is deliberately late.
        Feed(files,0,0,total);Feed(files,1,0,total);
        var first=new RecordedText(Utc.AddSeconds(29.9),"Microphone","Provisional boundary sentence.");var second=new RecordedText(Utc.AddSeconds(30),"Computer audio","The second part starts here.");var third=new RecordedText(Utc.AddSeconds(59.9),"Microphone","One sentence spans the next audio boundary.");
        files.Transcript([first,second,third]);await files.CheckpointAsync(Ns(total));
        Check(files.AudioPaths.Take(3).All(File.Exists),"Completed MP3 parts exist before Stop");
        files.Audio(new(1,999,Ns(0),Enumerable.Repeat(.4f,64).ToArray()));await files.CheckpointAsync(Ns(total));
        files.Transcript([first with{Text="Corrected boundary sentence."},second,third]);
        Check(File.ReadAllText(files.TextPaths[0]).Contains("Corrected boundary sentence")&&!File.ReadAllText(files.TextPaths[0]).Contains("Provisional"),"Late corrections update the original transcript part");
        Check(File.ReadAllText(files.TextPaths[1]).Contains("second part")&&File.ReadAllText(files.TextPaths[1]).Contains("spans the next audio boundary")&&!File.ReadAllText(files.TextPaths[2]).Contains("spans"),"Paragraphs are assigned once by start time, without duplication");
        long verified=0;
        foreach(string path in files.AudioPaths){string work=path[..^4]+".work.wav";using var stream=new FileStream(work,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);using var reader=new BinaryReader(stream);stream.Position=44;
            while(stream.Position<stream.Length){int i=checked((int)verified);short left=reader.ReadInt16(),right=reader.ReadInt16();short expectedLeft=(short)Math.Round(Value(0,i)*32767),expectedRight=(short)Math.Round((i<64?.4f:Value(1,i))*32767);Check(left==expectedLeft&&right==expectedRight,"Exact stereo sample continuity across a file boundary or late channel update");verified++;}}
        Check(verified==total,"No missing or duplicated captured samples");
        Check(await SessionFiles.Recover(normal,message=>{if(message.StartsWith("Could not"))errors.Add(message);})==0,"Recovery never opens an active meeting");
        await files.End();Check(files.AudioPaths.All(File.Exists)&&!Directory.EnumerateFiles(normal,"*.work.wav",SearchOption.AllDirectories).Any(),"Stop finishes every MP3 and removes successfully exported work files");
        foreach(string path in files.AudioPaths.Take(3)){using var mp3=new Mp3FileReader(path);Check(Math.Abs(mp3.TotalTime.TotalSeconds-30)<.12&&mp3.WaveFormat.Channels==2,"Finalized MP3 part duration and stereo format");}
        // 0.12.7.2: the parts share the meeting folder and name and end in "_partN"; the real start of each part (also after a date
        // rollover) is in its metadata.
        Check(Path.GetFileName(files.AudioPaths[1])==Path.GetFileName(files.MeetingFolder)+"_part2.mp3"&&Path.GetFileName(files.AudioPaths[0]).StartsWith(Utc.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss-fff")),"Part files are named like the meeting and end with their number: "+string.Join(", ",files.AudioPaths.Select(Path.GetFileName)));
        using(var meta=JsonDocument.Parse(File.ReadAllText(files.AudioPaths[1][..^4]+".json")))Check(meta.RootElement.GetProperty("startUtc").GetDateTimeOffset()==Utc.AddSeconds(30)&&meta.RootElement.GetProperty("partIndex").GetInt32()==2,"The metadata of a part hold its real start, including date rollover");
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow=new SessionFiles(new(){DataFolder=Path.Combine(folder,"slow"),RecordingSegmentSeconds=30},errors.Add,async(wave,mp3)=>{entered.TrySetResult();await release.Task;await SessionFiles.EncodeMp3(wave,mp3);});slow.Begin(Origin,Utc);
        try{Feed(slow,0,0,16000);slow.Pulse(Ns(30*16000));await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));Feed(slow,0,30*16000,16000);var checkpoint=slow.CheckpointAsync(Ns(31*16000));await Task.Delay(100);string work=slow.AudioPaths[1][..^4]+".work.wav";Check(new FileInfo(work).Length>=44+16000*4&&!checkpoint.IsCompleted,"Recording continues in the next WAV while MP3 encoding is blocked");release.TrySetResult();await checkpoint;}finally{release.TrySetResult();await slow.End();}
        string failed=Path.Combine(folder,"failed");var failure=new SessionFiles(new(){DataFolder=failed,RecordingSegmentSeconds=30},_=>{},(_,_)=>throw new IOException("Synthetic encoder failure"));failure.Begin(Origin,Utc);Feed(failure,0,0,16000);await failure.End();Check(File.Exists(failure.WorkPath)&&failure.LastError!=null,"Encoder failure preserves a recoverable WAV");Check(await SessionFiles.Recover(failed,message=>{if(message.StartsWith("Could not"))errors.Add(message);})==1&&File.Exists(failure.AudioPath),"Preserved WAV can be recovered to MP3");
        string crashed=Path.Combine(folder,"crashed");var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};start.ArgumentList.Add("--recording-crash-child");start.ArgumentList.Add(crashed);using(var child=Process.Start(start)!){var output=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));await output;await stderr;Check(child.ExitCode!=0,"Crash test exits without graceful recording finalization");}
        Check(Directory.EnumerateFiles(crashed,"*.mp3",SearchOption.AllDirectories).Count()==1&&Directory.EnumerateFiles(crashed,"*.txt",SearchOption.AllDirectories).Count()==2,"A real process kill retains an already committed MP3 and both text checkpoints");int recovered=await SessionFiles.Recover(crashed,message=>{if(message.StartsWith("Could not"))errors.Add(message);});Check(recovered==2&&Directory.EnumerateFiles(crashed,"*.mp3",SearchOption.AllDirectories).Count()==2&&!Directory.EnumerateFiles(crashed,"*.work.wav",SearchOption.AllDirectories).Any(),"Next-launch recovery restores the active part after a real crash");
        Check(errors.Count==0,string.Join("; ",errors));Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,test="segmented_recording",intervalSeconds=30,samplesVerified=verified,completedPartsSavedBeforeStop=3,lateStereoFrames=true,lateTextCorrections=true,slowExportDoesNotStopCapture=true,encoderFailureRecovery=true,realProcessKillRecovery=true,startDateRollover=true}));return 0;
    }
}
