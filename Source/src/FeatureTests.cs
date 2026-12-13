using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
namespace TkaScribe;

// Regression coverage for 0.10: model catalog/downloads, topic suffix, screenshots and screen-aware summaries.
internal static class FeatureTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    sealed class Server(byte[] content) : HttpMessageHandler
    {
        public int Requests,Ranged;public bool IgnoreRange,Corrupt;public int FailAfter=-1;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            Requests++;long from=IgnoreRange?0:request.Headers.Range?.Ranges.First().From??0;if(from>0)Ranged++;
            byte[] body=content[(int)from..];if(Corrupt){body=(byte[])body.Clone();body[^1]^=0xFF;}
            if(FailAfter>=0){body=body[..Math.Min(FailAfter,body.Length)];FailAfter=-1;}
            return Task.FromResult(new HttpResponseMessage(from>0?HttpStatusCode.PartialContent:HttpStatusCode.OK){Content=new ByteArrayContent(body)});
        }
    }
    // Serves a few bytes and then goes silent until the request is cancelled (a stalled connection).
    sealed class StallHandler(byte[] content,int bytesBeforeStall) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            int from=(int)(request.Headers.Range?.Ranges.First().From??0);var body=content[from..Math.Min(content.Length,from+bytesBeforeStall)];
            return Task.FromResult(new HttpResponseMessage(from>0?HttpStatusCode.PartialContent:HttpStatusCode.OK){Content=new StreamContent(new StallStream(body))});
        }
        sealed class StallStream(byte[] data) : Stream
        {
            int position;
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){
                if(position<data.Length){int n=Math.Min(buffer.Length,data.Length-position);data.AsMemory(position,n).CopyTo(buffer);position+=n;return n;}
                await Task.Delay(Timeout.Infinite,token);return 0;
            }
            public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
            public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;public override long Length=>throw new NotSupportedException();
            public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
            public override void Flush(){}public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        }
    }
    sealed class ScreenTextFake : ISummaryModel
    {
        public readonly List<string> Evidence=new();
        public Task<SummaryContent> Generate(string evidence,string memory,string language,bool final,CancellationToken token){Evidence.Add(evidence);return Task.FromResult(new SummaryContent("Summary "+Evidence.Count,[],[],[],"Memory"));}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    internal static async Task Run(){
        SpeakerTests.Unit();LagTests.Run();WindowPlacementTests.Unit();Catalog();Topics();Housekeeping();ForeignSettings();await Verification();await Downloads();await Screens();
        Console.WriteLine("PASS: pinned model catalog and defaults, resumable verified downloads, shared-file deletion, topic file suffix, deduplicated JPEG screenshots in the transcript-named folder and screen text in summaries");
    }
    // Settings written on another PC: unknown devices, a start-with-Windows flag without registration and a drive that does not exist here.
    static void ForeignSettings(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-foreign-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        string? free=Enumerable.Range('D',23).Select(c=>(char)c).Select(c=>c+":\\").FirstOrDefault(d=>!Directory.Exists(d));
        try{
            string path=Path.Combine(folder,"tka-Scribe.json");string drive=free??"Q:\\";
            File.WriteAllText(path,JsonSerializer.Serialize(new{MicrophoneId="{0.0.1.00000000}.{0f0f0f0f-0000-0000-0000-000000000001}",PlaybackId="{0.0.0.00000000}.{0f0f0f0f-0000-0000-0000-000000000002}",StartWithWindows=true,DataFolder=drive+"Gone\\Meetings",Theme="dark"}));
            var loaded=AppSettings.Load([path]);
            Check(loaded.MicrophoneId!=null&&loaded.PlaybackId!=null&&loaded.StartWithWindows&&loaded.Theme=="dark","Settings from another PC load with their device ids and flags intact (no repair, no registration)");
            Check(File.ReadAllText(path).Contains("Gone"),"Loading never rewrites the file");
            string oldEntry="\"D:\\Old place\\tka-Scribe.exe\" --startup";string target=@"E:\New place\tka-Scribe.exe";
            Check(WindowsStartup.Repoint(oldEntry,target,_=>false)=="\"E:\\New place\\tka-Scribe.exe\" --startup","After the folder was moved the start-with-Windows entry is re-pointed to the new place");
            Check(WindowsStartup.Repoint(oldEntry,target,_=>true)==null&&WindowsStartup.Repoint("\"D:\\x\\other.exe\" --startup",target,_=>false)==null&&WindowsStartup.Repoint("not quoted",target,_=>false)==null&&WindowsStartup.Repoint(null,target,_=>false)==null&&WindowsStartup.Repoint("\"E:\\New place\\tka-Scribe.exe\" --startup",target,_=>false)==null,"A second copy, a foreign program, a bad entry or an already correct entry is left alone");
            string formerEntry="\"E:\\New place\\tka-Live2.exe\" --startup";
            Check(WindowsStartup.RenameFormer(formerEntry,target,_=>false)=="\"E:\\New place\\tka-Scribe.exe\" --startup"&&WindowsStartup.Repoint("\"D:\\Old place\\tka-Live2.exe\" --startup",target,_=>false)=="\"E:\\New place\\tka-Scribe.exe\" --startup","A start-with-Windows entry of the former tka-Live2.exe launcher becomes a tka-Scribe entry after the rename");
            Check(WindowsStartup.RenameFormer(formerEntry,target,_=>true)==null&&WindowsStartup.RenameFormer("\"E:\\New place\\other.exe\" --startup",target,_=>false)==null&&WindowsStartup.RenameFormer(null,target,_=>false)==null,"An old copy that is still installed, a foreign program or a missing entry is not taken over");
            Check(Acceleration.Fingerprint(@"C:\One\models\parakeet-ultra.q8_0.gguf",4)==Acceleration.Fingerprint(@"F:\Elsewhere\deeper\models\parakeet-ultra.q8_0.gguf",4),"The acceleration calibration key does not depend on the folder, so moving the app keeps it");
            if(free==null){Console.WriteLine("SKIP: no free drive letter to test an unreachable data folder");return;}
            string fallback=Path.Combine(folder,"fallback");SessionFiles.FallbackFolderOverride=fallback;var messages=new List<string>();
            var files=new SessionFiles(new AppSettings{SaveText=true,SaveAudio=false,DataFolder=loaded.DataFolder},messages.Add);files.Begin(Clock.Ns,DateTimeOffset.UtcNow);
            Check(files.Folder==fallback&&Directory.Exists(fallback)&&messages.Any(m=>m.Contains("not writable")),"A data folder on a drive that does not exist here falls back to the user profile folder with a message");
            files.End().GetAwaiter().GetResult();
        }finally{SessionFiles.FallbackFolderOverride=null;if(Directory.Exists(folder))Directory.Delete(folder,true);}
        Console.WriteLine("PASS: settings from another PC (unknown devices, startup flag, unreachable drive) load and fall back safely");
    }
    // Large model files are fully verified once per process; a changed file is verified again.
    static async Task Verification(){
        string path=Path.Combine(Path.GetTempPath(),"tka-verify-"+Guid.NewGuid().ToString("N")+".bin");const string abc="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        try{
            FileVerification.Forget();File.WriteAllText(path,"abc");int start=FileVerification.Reads;
            Check(await FileVerification.MatchesAsync(path,abc)&&FileVerification.Reads==start+1,"The first check reads the whole file");
            Check(await FileVerification.MatchesAsync(path,abc.ToUpperInvariant())&&FileVerification.Reads==start+1,"An unchanged file is not read again");
            File.WriteAllText(path,"abd");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(5));
            Check(!await FileVerification.MatchesAsync(path,abc)&&FileVerification.Reads==start+2,"A changed file is verified again and rejected");
            Check(!await FileVerification.MatchesAsync(path,abc)&&FileVerification.Reads==start+3,"A rejected file is never remembered as proven");
            File.WriteAllText(path,"abc");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(9));
            Check(await FileVerification.MatchesAsync(path,abc)&&FileVerification.Reads==start+4,"A restored file is verified again and accepted");
            Check(!await FileVerification.MatchesAsync(path,new string('0',64))&&FileVerification.Reads==start+5,"Another expected checksum is never answered from the memory");
        }finally{File.Delete(path);FileVerification.Forget();}
        Console.WriteLine("PASS: model checksum is verified once per process and again after any change");
    }
    // Diagnostic logs: bounded count and size, calibration cache untouched, writes flushed about once per second.
    static void Housekeeping(){
        string dir=Path.Combine(Path.GetTempPath(),"tka-diag-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string? previous=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT");
        try{
            var now=DateTime.UtcNow;
            for(int i=0;i<30;i++){string p=Path.Combine(dir,$"old{i:D2}.jsonl");File.WriteAllText(p,new string('x',1000));File.SetLastWriteTimeUtc(p,now.AddMinutes(-100+i));}
            string calibration=Path.Combine(dir,"acceleration-abc.json"),note=Path.Combine(dir,"note.txt");File.WriteAllText(calibration,"{}");File.WriteAllText(note,"n");
            int removed=Diagnostics.Prune(dir,19,50L*1024*1024);var left=Directory.GetFiles(dir,"*.jsonl").Select(x=>Path.GetFileName(x)).OrderBy(x=>x).ToArray();
            Check(removed==11&&left.Length==19&&left[0]=="old11.jsonl"&&left[^1]=="old29.jsonl","Only the newest session logs are kept");
            Check(File.Exists(calibration)&&File.Exists(note),"Calibration cache and other files are never removed by log retention");
            string sizeDir=Path.Combine(dir,"sizes");Directory.CreateDirectory(sizeDir);for(int i=0;i<4;i++){string p=Path.Combine(sizeDir,$"s{i}.jsonl");File.WriteAllBytes(p,new byte[30000]);File.SetLastWriteTimeUtc(p,now.AddMinutes(i));}
            Check(Diagnostics.Prune(sizeDir,19,70000)==2&&File.Exists(Path.Combine(sizeDir,"s3.jsonl"))&&File.Exists(Path.Combine(sizeDir,"s2.jsonl"))&&!File.Exists(Path.Combine(sizeDir,"s0.jsonl")),"The total size of kept logs is capped, newest first");
            Check(Diagnostics.Prune(Path.Combine(dir,"missing"),19,1)==0,"A missing folder is not an error");
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",dir);var session=Guid.NewGuid();string log=Path.Combine(dir,session+".jsonl");
            using(var diagnostics=new Diagnostics(session,_=>{})){
                Check(Directory.GetFiles(dir,"*.jsonl").Length<=Diagnostics.KeepSessions,"Starting a session prunes old logs to the retention limit");
                diagnostics.Record(new{index=1});long first=new FileInfo(log).Length;Check(first==0,"A log entry is not flushed immediately");
                Thread.Sleep(Diagnostics.FlushMilliseconds+150);diagnostics.Record(new{index=2});
                string[] lines;using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))using(var reader=new StreamReader(stream))lines=reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries);
                Check(lines.Length==2,"Entries are flushed about once per second");diagnostics.Record(new{index=3});
            }
            Check(File.ReadAllLines(log).Length==3,"Disposing the log writes every remaining entry");
        }finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",previous);if(Directory.Exists(dir))Directory.Delete(dir,true);}
        string crashDir=Path.Combine(Path.GetTempPath(),"tka-crash-"+Guid.NewGuid().ToString("N"));
        try{
            Exception failure;try{throw new InvalidOperationException("outer problem",new IOException("inner problem"));}catch(Exception ex){failure=ex;}
            string? written=CrashReport.Write("Test",failure,Path.Combine(crashDir,"nested"));string note=written==null?"":File.ReadAllText(written);
            Check(written!=null&&Path.GetFileName(written).StartsWith("crash-")&&note.Contains("System.InvalidOperationException")&&note.Contains("outer problem")&&note.Contains("System.IO.IOException")&&note.Contains("Stack trace")&&note.Contains(BuildInfo.Display),"A crash note names the exception types, messages, stack and build; the folder is created");
            string? second=CrashReport.Write("Test",null,Path.Combine(crashDir,"nested"));Check(second!=null&&second!=written&&File.Exists(written),"A second note never overwrites the first");
            string blocker=Path.Combine(crashDir,"blocker");File.WriteAllText(blocker,"file");Check(CrashReport.Write("Test",failure,blocker)==null,"A failing write is swallowed");
        }finally{if(Directory.Exists(crashDir))Directory.Delete(crashDir,true);}
        Console.WriteLine("PASS: diagnostic log retention (count and size), untouched calibration cache, flush about once per second, crash note writer");
    }
    static void Catalog(){
        Check(new ModelOptions().SelectedModel=="parakeet-ultra"&&new SummaryOptions().Model==ModelStore.DefaultSummary,"Parakeet Ultra and Qwen3.5 2B Q4_K_M are the defaults");
        Check(new SummaryOptions().Language==SummaryLanguages.Recording&&SummaryLanguages.All[0]==SummaryLanguages.Recording,"The summary language defaults to the recording language, listed first");
        var german=LanguageDetector.Detect(["Wir haben heute das Budget für das nächste Jahr besprochen und die Aufgaben sind nicht klar, aber es wird noch geprüft."]);var english=LanguageDetector.Detect(["We discussed the budget for next year and it is not clear who will do the work, but the team will check it."]);
        Check(german.Language=="German"&&german.Confident&&english.Language=="English"&&english.Confident,"The detector tells German and English speech apart");
        Check(LanguageDetector.Detect(["Nous avons parlé du budget et les tâches ne sont pas claires pour nous, mais ce sera vérifié avec vous."]).Language=="French"&&LanguageDetector.Detect(["Hemos hablado del presupuesto y no está claro para el equipo, pero lo vamos a revisar con ustedes."]).Language=="Spanish"&&LanguageDetector.Detect(["Wij hebben het budget besproken en het is niet duidelijk wie het werk doet, maar we kijken er ook naar."]).Language=="Dutch","The detector recognises French, Spanish and Dutch");
        Check(LanguageDetector.Detect(["今天我们讨论了明年的预算和任务安排。"]).Language=="Chinese"&&LanguageDetector.Detect(["今日は来年の予算について話し合いました。タスクはまだ決まっていません。"]).Language=="Japanese"&&LanguageDetector.Detect(["Сегодня мы обсудили бюджет на следующий год и задачи."]).Language=="Russian"&&LanguageDetector.Detect(["Сьогодні ми обговорили бюджет на наступний рік і завдання, які їй їхні."]).Language=="Ukrainian","The detector recognises scripts: Chinese, Japanese, Russian, Ukrainian");
        var mixed=Enumerable.Repeat("Wir haben das Budget besprochen und die Aufgaben sind nicht klar.",6).Append("We will check the budget.");Check(LanguageDetector.Detect(mixed).Language=="German","The language spoken most of the meeting wins over a short remark in another language");
        Check(LanguageDetector.Resolve("French",["Wir haben das Budget besprochen."])=="French"&&LanguageDetector.Resolve(SummaryLanguages.Recording,["Wir haben das Budget besprochen und es ist nicht klar, aber das wird noch geprüft."])=="German"&&LanguageDetector.Resolve(SummaryLanguages.Recording,["ok"],"German")=="German"&&LanguageDetector.Resolve(SummaryLanguages.Recording,[])=="English","A chosen language is used as is; Recording language follows the transcript, keeps the earlier result for too little text and falls back to English");
        var bundled=ModelStore.All.Where(x=>x.Bundled).Select(x=>x.Id).ToArray();Check(bundled.SequenceEqual(new[]{"parakeet-ultra","qwen3.5-2b-q4","translategemma-4b-q4"}),"Exactly the three default models are bundled (recognition, summary, translation)");
        Check(ModelStore.All.All(x=>x.Files.Length>0&&x.Files.All(f=>f.Bytes>0&&f.Sha256.Length==64&&f.Sha256.All(Uri.IsHexDigit)&&f.Url.StartsWith("https://huggingface.co/")))&&ModelStore.All.Select(x=>x.Id).Distinct().Count()==ModelStore.All.Length,"Every catalog file has a pinned size, SHA-256 and HTTPS source");
        Check(ModelStore.Of(ModelStore.Recognition).Select(x=>x.Id).OrderBy(x=>x).SequenceEqual(ModelCatalog.All.Select(x=>x.Id).OrderBy(x=>x))&&ModelCatalog.All[0].Id=="parakeet-ultra","Menu and download catalog list the same recognition models, default first");
        Check(ModelStore.Of(ModelStore.Summary).Select(x=>x.Id).SequenceEqual(new[]{"qwen3.5-2b-q4","qwen3.5-4b-q4","qwen3.5-9b-q4","qwen3.6-35b-a3b-iq4xs","bonsai-2.5-27b-q2"})&&!ModelStore.Get("bonsai-2.5-27b-q2").Bundled&&ModelStore.Get("bonsai-2.5-27b-q2").Files[0].Url.Contains("28a7093cc25bc151cc2b284c5570f12ce343fdcf")&&ModelStore.Get("qwen3.5-2b-q4").Bundled&&!ModelStore.Get("qwen3.5-9b-q4").Bundled&&ModelStore.SummaryFor(ModelStore.DefaultSummary)?.Id=="qwen3.5-2b-q4"&&ModelStore.Of(ModelStore.Summary).All(x=>x.Files.Length==1),"Four text-only summary levels (fast, medium, balanced, high quality) and the optional Ternary Bonsai 2.5 (0.12.8, pinned revision); the small one (Qwen3.5 2B) is bundled and the default");
        Check(Models.IsParakeet("parakeet-ultra")&&Models.IdFor(@"C:\x\parakeet-ultra.q8_0.gguf")=="parakeet-ultra"&&Models.Hash("parakeet")=="e3880d0aaaaf2c308ea2c35016b2b895c423eb3fda924c1b463d1c19b7f4d32e"&&Models.FileName("whisper")=="whisper-medium-q4_1.bin","Existing model identities are unchanged and Ultra uses the Parakeet pipeline");
        var legacy=new AppSettings{Recognition=new(){SelectedModel="parakeet"}};AppSettings.AdoptDefaults(legacy,_=>false);Check(legacy.Recognition.SelectedModel=="parakeet","The former recognition default stays selected while the new weights are absent");
        AppSettings.AdoptDefaults(legacy,_=>true);Check(legacy.Recognition.SelectedModel=="parakeet-ultra","An installed new default replaces only the former recognition default");
        var chosen=new AppSettings{Recognition=new(){SelectedModel="nemotron"}};AppSettings.AdoptDefaults(chosen,_=>true);Check(chosen.Recognition.SelectedModel=="nemotron","A deliberately chosen model is never replaced");
        string path=Path.Combine(Path.GetTempPath(),"tka-defaults-"+Guid.NewGuid()+".json");
        try{new AppSettings{Recognition=new(){SelectedModel="parakeet"}}.Also(s=>File.WriteAllText(path,JsonSerializer.Serialize(s)));Check(AppSettings.Load([path]).Recognition.SelectedModel=="parakeet","Settings saved by this version keep Parakeet v3 when it was chosen");}finally{File.Delete(path);}
        var summary=new SummaryOptions{Model="unknown.gguf"};summary.Normalize();Check(summary.Model==ModelStore.DefaultSummary,"Unknown summary model falls back to the default");
        foreach(string retired in ModelStore.RetiredSummary){summary.Model=retired;summary.Normalize();Check(summary.Model==ModelStore.DefaultSummary,"Retired summary model moves to the default: "+retired);}
        var shots=JsonSerializer.Deserialize<ScreenshotOptions>("{\"IntervalSeconds\":7,\"JpegQuality\":1,\"SummaryTextChars\":7,\"SummaryImages\":99}")!;shots.Normalize();Check(!new ScreenshotOptions().Enabled&&shots.IntervalSeconds==15&&shots.JpegQuality==50&&shots.Ocr&&shots.SummaryText&&shots.SummaryTextChars==3000,"Screenshots default off, every 15 seconds, screen text on; invalid values are repaired and the retired image setting is ignored");
    }
    static T Also<T>(this T value,Action<T> action){action(value);return value;}
    static void Topics(){
        Check(SessionFiles.CleanTopic(" Project Alpha ")=="Project-Alpha"&&SessionFiles.CleanTopic("a/b\\c:d*e?f\"g<h>i|j")=="a-b-c-d-e-f-g-h-i-j"&&SessionFiles.CleanTopic("..__  ")==""&&SessionFiles.CleanTopic(null)==""&&SessionFiles.CleanTopic("Größe Ø 5")=="Größe-Ø-5"&&SessionFiles.CleanTopic(new string('x',200)).Length==60,"Topic becomes a safe, bounded file name suffix");
    }
    static async Task Downloads(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-models-"+Guid.NewGuid());string? previous=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT");var factory=ModelStore.ClientFactory;
        try{
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",folder);
            byte[] content=RandomNumberGenerator.GetBytes(300_000);string sha=Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
            var package=new ModelPackage("test","recognition","Test","",false,"",[new("weights.bin",content.Length,sha,"https://example.invalid/weights.bin")]);
            var server=new Server(content);ModelStore.ClientFactory=()=>new HttpClient(server,false);string target=Path.Combine(folder,"weights.bin");
            server.FailAfter=100_000;try{await ModelStore.Fetch(package,default);throw new Exception("Interrupted download was accepted");}catch(IOException){}
            Check(!File.Exists(target)&&new FileInfo(target+".partial").Length==100_000,"An interrupted download keeps only a .partial file");
            long reported=0;await ModelStore.Fetch(package,default,(done,total)=>reported=done);Check(server.Ranged==1&&File.ReadAllBytes(target).SequenceEqual(content)&&!File.Exists(target+".partial")&&reported==content.Length,"Download resumes with a range request and activates the verified file");
            int requests=server.Requests;await ModelStore.Fetch(package,default);Check(server.Requests==requests,"An installed model is not downloaded again");
            File.Delete(target);File.WriteAllBytes(target+".partial",content[..50_000]);server.IgnoreRange=true;await ModelStore.Fetch(package,default);Check(File.ReadAllBytes(target).SequenceEqual(content),"A server that ignores range requests restarts cleanly instead of corrupting the file");
            File.Delete(target);server.IgnoreRange=false;server.Corrupt=true;try{await ModelStore.Fetch(package,default);throw new Exception("Corrupt download was accepted");}catch(InvalidDataException){}
            Check(!File.Exists(target)&&!File.Exists(target+".partial"),"A checksum mismatch never activates or keeps the file");
            // A connection that goes silent ends with a clear message and keeps the partial file; a user cancel stays a cancel.
            var stalled=new StallHandler(content,60_000);ModelStore.ClientFactory=()=>new HttpClient(stalled,false);var normalIdle=ModelStore.IdleTimeout;ModelStore.IdleTimeout=TimeSpan.FromMilliseconds(400);
            try{
                var watch=Stopwatch.StartNew();try{await ModelStore.Fetch(package,default);throw new Exception("A stalled download was accepted");}catch(IOException ex) when(ex.Message.Contains("no data for")){}
                Check(watch.Elapsed<TimeSpan.FromSeconds(10)&&new FileInfo(target+".partial").Length==60_000&&!File.Exists(target),"A stalled connection ends the download with a message and keeps the partial file");
                ModelStore.IdleTimeout=TimeSpan.FromSeconds(30);using var user=new CancellationTokenSource();var running=ModelStore.Fetch(package,user.Token);await Task.Delay(200);user.Cancel();
                try{await running;throw new Exception("A user cancel was ignored");}catch(OperationCanceledException){}
                Check(File.Exists(target+".partial")&&!File.Exists(target),"A user cancel stays a pause and keeps the partial file");
            }finally{ModelStore.IdleTimeout=normalIdle;ModelStore.ClientFactory=()=>new HttpClient(server,false);}
            // Shared files (Whisper speech detector, Qwen3-VL vision encoder) survive deleting one owner.
            foreach(string id in new[]{"whisper","whisper-base"})foreach(var file in ModelStore.Get(id).Files){using var stream=new FileStream(ModelStore.PathOf(file),FileMode.Create);stream.SetLength(file.Bytes);}
            Check(ModelStore.Installed("whisper")&&ModelStore.Installed("whisper-base"),"Installed state requires every file at its pinned size");
            ModelStore.Delete("whisper");Check(!ModelStore.Installed("whisper")&&ModelStore.Installed("whisper-base")&&File.Exists(Path.Combine(folder,"ggml-silero-v6.2.0.bin")),"Deleting a model keeps files shared with another installed model");
            ModelStore.Delete("whisper-base");Check(!Directory.EnumerateFiles(folder,"*.bin").Any(f=>!f.EndsWith("weights.bin")),"Deleting the last owner removes shared files too");
        }finally{ModelStore.ClientFactory=factory;Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",previous);if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    static async Task Screens(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-screens-"+Guid.NewGuid());var start=new DateTimeOffset(2026,11,10,9,0,0,TimeSpan.Zero);
        try{
            var settings=new AppSettings{SaveAudio=false,SaveText=true,DataFolder=folder,RecordingSegmentSeconds=30,Screenshots=new(){Enabled=true,JpegQuality=50}};
            var files=new SessionFiles(settings,_=>{},topic:"Project Alpha");Check(files.ScreenshotFolder(start)==null,"No screenshot folder before recording starts");files.Begin(Clock.Ns,start);
            Check(Path.GetFileNameWithoutExtension(files.TextPath).EndsWith("_Project-Alpha_part1_ParakeetU")&&Path.GetFileName(files.SummaryPath).EndsWith("_Project-Alpha.summary.txt"),"Topic is appended to transcript and summary names, before the part number (and the model code after it)");
            string? first=files.ScreenshotFolder(start.AddSeconds(5)),second=files.ScreenshotFolder(start.AddSeconds(31));
            Check(first!=null&&first==Path.GetDirectoryName(files.TextPath)&&second==first&&Path.GetFileName(first).EndsWith("_Project-Alpha")&&Directory.EnumerateFiles(first,Path.GetFileName(first)+"_part2*.txt").Any(),"All parts lie in the one meeting folder, named like the meeting; screenshots of every part go there");
            Check(files.CurrentPartFolder==first,"The meeting folder is known while recording");Check(Path.GetDirectoryName(files.SummaryPath)==first&&Directory.GetFiles(first!).All(f=>Path.GetFileName(f).StartsWith(Path.GetFileName(first)!)),"The files of the meeting (transcripts, summary, metadata) lie together in its folder");
            using var recorder=new ScreenRecorder(new(){Enabled=false,JpegQuality=50},utc=>files.ScreenshotFolder(utc),_=>{});
            using var image=new System.Drawing.Bitmap(640,360,System.Drawing.Imaging.PixelFormat.Format24bppRgb);using(var g=System.Drawing.Graphics.FromImage(image)){g.Clear(System.Drawing.Color.White);using var font=new System.Drawing.Font("Segoe UI",9);g.DrawString("Quarterly budget 2027 · small text",font,System.Drawing.Brushes.Black,10,10);}
            string? saved=recorder.Store(image,1,start.AddSeconds(5),first!);Check(saved!=null&&File.Exists(saved)&&Path.GetDirectoryName(saved)==first&&Path.GetFileName(saved).StartsWith("S_")&&Path.GetFileName(saved).EndsWith("_display1.jpg"),"Screenshot is stored as JPEG with the prefix S_ in the transcript-named folder");
            byte[] header=File.ReadAllBytes(saved!)[..3];Check(header[0]==0xFF&&header[1]==0xD8&&header[2]==0xFF&&new FileInfo(saved!).Length<640*360*3/4,"File is a compressed JPEG");
            using(var decoded=new System.Drawing.Bitmap(saved!))Check(decoded.Width==640&&decoded.Height==360,"Screenshots keep the full display resolution");
            Check(recorder.Store(image,1,start.AddSeconds(15),first!)==null&&recorder.Count==1,"An unchanged display is not saved again");
            Check(recorder.Store(image,2,start.AddSeconds(15),first!)!=null,"Each display is tracked separately");
            using(var g=System.Drawing.Graphics.FromImage(image))g.DrawLine(System.Drawing.Pens.Red,0,0,100,100);Check(recorder.Store(image,1,start.AddSeconds(25),first!)!=null&&recorder.Count==3,"A changed display is saved");
            { var spare=new ScreenRecorder(new(){Enabled=false},_=>null,_=>{});bool twice=true;try{spare.Dispose();spare.Dispose();}catch{twice=false;}Check(twice,"A stopped recorder can be disposed again when the next recording starts (restart regression)"); }
            var fake=new ScreenTextFake();await using var meeting=new MeetingSummary(fake,_=>{},_=>{},_=>{});var speech=new List<SummaryEvidence>{new("s:Microphone:0",start,start.AddSeconds(20),"We review the budget.")};
            var onScreen=new List<SummaryEvidence>{new("screen:Screen 1:1",start.AddSeconds(5),start.AddSeconds(5),"Budget 2027 / Quarterly plan"),new("screen:Screen 2:2",start.AddSeconds(8),start.AddSeconds(8),"Roadmap Q3")};
            await meeting.Update(speech,start.AddMinutes(2),"English",screenText:onScreen);
            Check(fake.Evidence.Count==1&&fake.Evidence[0].Contains("Screen 1: Budget 2027 / Quarterly plan")&&fake.Evidence[0].Contains("Screen 2: Roadmap Q3")&&fake.Evidence[0].Contains("Microphone: We review the budget."),"Screen text joins the transcript evidence, labelled by display");
            await meeting.Update(speech,start.AddMinutes(4),"English",screenText:onScreen);Check(fake.Evidence.Count==1,"Screen text is used only once and adds no work without new content");
            var textOnly=new SummaryTests.Fake();await using var plain=new MeetingSummary(textOnly,_=>{},_=>{},_=>{});await plain.Update(speech,start.AddMinutes(2),"English");Check(textOnly.Calls.Count==1&&!textOnly.Calls[0].Evidence.Contains("Screen"),"Without screen text the evidence is the transcript alone");
            await files.End();Check(files.ScreenshotFolder(start.AddSeconds(40))==null,"No screenshots are filed after the recording has ended");
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
