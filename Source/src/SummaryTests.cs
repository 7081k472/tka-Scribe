using System.Diagnostics;
using System.Text.Json;
namespace TkaScribe;
internal static class SummaryTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal sealed class Fake : ISummaryModel
    {
        public readonly List<(string Evidence,string Memory,string Language,bool Final)> Calls=new();public bool Fail,Block;public TaskCompletionSource? Pending;
        public async Task<SummaryContent> Generate(string evidence,string memory,string language,bool final,CancellationToken token){Calls.Add((evidence,memory,language,final));if(Pending!=null)await Pending.Task.WaitAsync(token);if(Block)await Task.Delay(Timeout.Infinite,token);if(Fail){Fail=false;throw new IOException("Simulated model failure");}return new("Faithful summary "+Calls.Count,[],[],[],"Known fact "+Calls.Count);}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    public static async Task Run(){
        Check(new ModelOptions().SelectedModel=="parakeet-ultra"&&new SummaryOptions().ContextTokens==8192&&new SummaryOptions().CpuThreads==4&&!new SummaryOptions().OverallOnStop,"New Parakeet/context/CPU/no-overall defaults");
        foreach(int size in new[]{8192,16384,32768}){var roundtrip=JsonSerializer.Deserialize<SummaryOptions>(JsonSerializer.Serialize(new SummaryOptions{ContextTokens=size}))!;roundtrip.Normalize();Check(roundtrip.ContextTokens==size,"Selected summary context survives settings roundtrip");}
        var options=JsonSerializer.Deserialize<SummaryOptions>("{\"Language\":\"English\",\"IntervalMinutes\":3.5,\"Enabled\":true}")!;options.Normalize();Check(options.IntervalMinutes==3.5&&options.Language=="English"&&options.Enabled,"Summary preferences roundtrip");
        options.IntervalMinutes=double.NaN;options.Normalize();Check(options.IntervalMinutes==2,"Invalid summary interval repaired");
        var start=DateTimeOffset.UtcNow;var fake=new Fake();string saved="",status="";var evidence=new List<SummaryEvidence>{new("s:Microphone:0",start,start.AddSeconds(90),"The release is planned for Friday.")};
        await using var meeting=new MeetingSummary(fake,_=>{},s=>status=s,s=>saved=s);
        await meeting.Update(evidence,start.AddMinutes(2),"German");Check(fake.Calls.Count==1&&saved.Contains("Faithful summary"),"First interval is committed and saved");
        await meeting.Update(evidence,start.AddMinutes(4),"German");Check(fake.Calls.Count==1,"Unchanged transcript is not summarized twice");
        evidence[0]=evidence[0] with{Text="The release is planned for Friday. Correction: Monday, not Friday.",End=start.AddMinutes(5)};
        await meeting.Update(evidence,start.AddMinutes(6),"English");Check(fake.Calls[^1].Evidence.Contains("NEW CONTINUATION")&&fake.Calls[^1].Memory.Contains("Known fact 1")&&fake.Calls[^1].Language=="English","Growing paragraphs retain meeting context and use the newly selected language");
        evidence[0]=evidence[0] with{Text="The release is postponed to Monday; Friday was cancelled."};fake.Fail=true;int sections=meeting.Sections.Count;await meeting.Update(evidence,start.AddMinutes(8),"English");Check(meeting.Sections.Count==sections&&status.Contains("failed"),"Failure retains complete prior sections");
        await meeting.Update(evidence,start.AddMinutes(9),"English");Check(fake.Calls[^1].Evidence.Contains("CORRECTED TRANSCRIPT"),"Failed input is retried and ASR revisions remain corrections");
        await meeting.Update(evidence,start.AddMinutes(10),"English",true);Check(meeting.Finished&&meeting.Sections.Last().Overall&&fake.Calls[^1].Evidence.Contains("Friday was cancelled"),"Stop reviews the actual corrected transcript and creates an overall section");
        fake.Fail=true;int beforeRebuild=meeting.Sections.Count;await meeting.Update(evidence,start.AddMinutes(11),"German",true,true);Check(meeting.Sections.Count==beforeRebuild,"Failed rebuild retains all earlier sections");
        await meeting.Update(evidence,start.AddMinutes(11),"German",false,true);Check(meeting.Sections.Count==1&&meeting.Sections[0].Snapshot&&!meeting.Finished,"Rebuild replaces completed and interval sections with one current summary and permits continuation");
        evidence.Add(new("s:Computer audio:1",start.AddMinutes(11),start.AddMinutes(12),"Customer training is now booked."));await meeting.Update(evidence,start.AddMinutes(12),"German");Check(meeting.Sections.Count==2&&fake.Calls[^1].Evidence.Contains("Customer training is now booked"),"Automatic interval updates continue after Rebuild all");
        Check(SummaryFormatting.Plain("A **key point** remains.")=="A key point remains.","Bold markup exports as clean plain text");
        var instructionSettings=JsonSerializer.Deserialize<SummaryOptions>(JsonSerializer.Serialize(new SummaryOptions{Instructions="Nur offene Fragen; **Kernpunkte** hervorheben."}))!;Check(!instructionSettings.Enabled&&instructionSettings.Instructions.Contains("Nur offene Fragen"),"Summaries default off and global instructions roundtrip in settings");
        var longFake=new Fake();await using var hour=new MeetingSummary(longFake,_=>{},_=>{},_=>{});var hourText=Enumerable.Range(0,60).Select(i=>new SummaryEvidence($"s:Computer audio:{i}",start.AddMinutes(i),start.AddMinutes(i+1),$"MARKER_{i:D2} "+new string('x',300))).ToArray();await hour.Update(hourText,start.AddHours(1),"German",true);
        Check(longFake.Calls.Count>2&&Enumerable.Range(0,60).All(i=>longFake.Calls.Any(c=>c.Evidence.Contains($"MARKER_{i:D2}"))),"All original evidence from a simulated 60-minute meeting is reviewed in bounded batches");
        var blocked=new Fake{Block=true};await using var cancel=new MeetingSummary(blocked,_=>{},_=>{},_=>{});var pending=cancel.Update(evidence,start.AddMinutes(2),"German");cancel.Cancel();await pending;blocked.Block=false;await cancel.Update(evidence,start.AddMinutes(2),"German");Check(cancel.Sections.Count==1,"Cancelled generation can be retried without losing completed work");
        string oversized=new string('a',25000);Check(string.Concat(MeetingSummary.Batches([oversized])).TrimEnd('\n')==oversized,"Long paragraphs are split without truncation");
        string folder=Path.Combine(Path.GetTempPath(),"tka-summary-test-"+Guid.NewGuid());try{var files=new SessionFiles(new(){SaveAudio=false,SaveText=false,Summary=new(){Enabled=true},DataFolder=folder},_=>{});files.Begin(Clock.Ns,start);try{files.Summary(saved);Check(File.Exists(files.SummaryPath)&&files.BaseName==Path.GetFileName(files.MeetingFolder)+"_part1"&&Path.GetFileName(files.SummaryPath)==Path.GetFileName(files.MeetingFolder)+".summary.txt"&&Path.GetDirectoryName(files.SummaryPath)==files.MeetingFolder,"Summary lies once per meeting in the meeting folder, named like it: "+files.SummaryPath);}finally{await files.End();}}finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    // Real capture of every connected display on this desktop (file sizes are measurements of this PC only).
    public static int ScreenCapture(string folder){
        Directory.CreateDirectory(folder);var results=new List<object>();int count=0,blank=0;
        foreach(int quality in ScreenshotOptions.Qualities){string target=Path.Combine(folder,"q"+quality);using var recorder=new ScreenRecorder(new(){Enabled=false,JpegQuality=quality},_=>target,s=>Console.Error.WriteLine(s));var watch=Stopwatch.StartNew();int saved=recorder.CaptureAll(DateTimeOffset.UtcNow);watch.Stop();
            // Regression for mixed display scaling: a display captured with mismatched coordinates is entirely black.
            var images=recorder.Shots.Select(s=>{using var image=new System.Drawing.Bitmap(s.Path);int lit=0,total=0;for(int x=image.Width/46;x<image.Width;x+=image.Width/23)for(int y=image.Height/34;y<image.Height;y+=image.Height/17){var c=image.GetPixel(x,y);total++;if(c.R+c.G+c.B>24)lit++;}return new{display=s.Display,pixels=$"{image.Width}x{image.Height}",bytes=new FileInfo(s.Path).Length,litSamplePercent=lit*100/total};}).ToArray();
            if(images.Any(i=>i.litSamplePercent==0))blank++;
            results.Add(new{quality,saved,images,milliseconds=Math.Round(watch.Elapsed.TotalMilliseconds)});count=Math.Max(count,saved);}
        Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,test="screen_capture_all_displays",displaysCaptured=count,anyDisplayEntirelyBlack=blank>0,results},new JsonSerializerOptions{WriteIndented=true}));
        return count>0&&blank==0?0:1;
    }
    // The small model words its answer differently every time and now and then leaves out a detail (0.14.0.5: "Montag"). Only such a miss of
    // the wording is repeated once, with a fresh model, and reported; every other failure counts at once.
    sealed class WordingException(string message):Exception(message);
    static void Wording(bool ok,string message){if(!ok)throw new WordingException(message);}
    // Real model: a dictation prompt that is chosen shortly after the model started to load (0.14.0.10; was refused with 503).
    internal static async Task<int> PromptWhileLoading(string model,int delay){
        await using var summary=new SummaryModel(new SummaryOptions{Model=model},_=>{});var load=summary.Prepare(default);await Task.Delay(delay);bool loading=!load.IsCompleted;
        try{var text=await summary.Rewrite(DictationPromptText.System,"Rewrite as a short polite e-mail: hallo anna ich komme morgen etwas später",null,default);await load;Console.WriteLine($"PASS: prompt {(loading?"while the model was loading":"after loading")}: {text.Length} characters");return 0;}
        catch(Exception ex){Console.Error.WriteLine((loading?"while loading: ":"")+ex.Message);return 1;}
    }
    public static async Task<int> Inference(string language,string? recognition=null,string? english=null,string? german=null){
        try{return await InferenceOnce(language,recognition,english,german);}
        catch(WordingException ex){Console.WriteLine("NOTE: summary test repeated once, the model's wording missed: "+ex.Message);return await InferenceOnce(language,recognition,english,german);}
    }
    static async Task<int> InferenceOnce(string language,string? recognition,string? english,string? german){
        var summaryOptions=new SummaryOptions{Language=language,Backend=Environment.GetEnvironmentVariable("TKA_TEST_BACKEND")??Compute.Auto,Thinking=Environment.GetEnvironmentVariable("TKA_TEST_THINKING")=="1"};if(Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_SUMMARY_MODEL") is {Length:>0} chosenModel)summaryOptions.Model=chosenModel;var model=new SummaryModel(summaryOptions,s=>Console.Error.WriteLine(s));string saved="";var messages=new List<string>();var start=DateTimeOffset.Now;await using var meeting=new MeetingSummary(model,_=>{},s=>{messages.Add(s);Console.Error.WriteLine(s);},s=>saved=s);
        var evidence=new List<SummaryEvidence>{new("test:Microphone:0",start,start.AddMinutes(2),"We are reviewing Project Atlas. The budget limit is 50000 euros. Anna proposes releasing on Friday, but no decision has been made. Ben will check the test results by Thursday.")};
        var watch=Stopwatch.StartNew();await meeting.Update(evidence,start.AddMinutes(2),language);double first=watch.Elapsed.TotalSeconds;
        evidence.Add(new("test:Computer audio:1",start.AddMinutes(2),start.AddMinutes(4),"Correction: the release will NOT happen on Friday. The team agrees to release on Monday if the tests pass. The budget remains 50000 euros, not 60000. Ben still owns the test review. Whether customer training is needed remains unresolved."));
        var speech=recognition==null?Task.CompletedTask:ConcurrentRecognition(recognition,english!,german!);
        await meeting.Update(evidence,start.AddMinutes(4),language);await speech;await meeting.Update(evidence,start.AddMinutes(4),language,true);
        Check(meeting.Finished&&meeting.Sections.Count==3&&!messages.Any(x=>x.StartsWith("Summary failed")),"Real local summary completes intervals and final review");
        Console.WriteLine(JsonSerializer.Serialize(new{kind="synthetic_meeting_summary_real_local_inference",model=summaryOptions.Model,language,firstIntervalSeconds=first,totalSeconds=watch.Elapsed.TotalSeconds,peakWorkingSetBytes=model.PeakWorkingSetBytes,concurrentRecognitionModel=recognition==null?null:Models.IdFor(recognition),dualSourceAsrSucceeded=recognition!=null,sections=meeting.Sections,archive=saved}));
        if(language is "German" or "English"){
            var overall=meeting.Sections.Last().Text;string monday=language=="German"?"Montag":"Monday";
            Wording(overall.Contains(monday,StringComparison.OrdinalIgnoreCase)&&System.Text.RegularExpressions.Regex.IsMatch(overall,@"50[., ]?000"),"Overall summary preserves the corrected release day and budget");
            Wording(meeting.Sections.Skip(1).All(s=>s.Text.Contains("test",StringComparison.OrdinalIgnoreCase)&&System.Text.RegularExpressions.Regex.IsMatch(s.Text,@"\b(if|provided|conditional|subject|only|sofern|falls|wenn|vorausgesetzt|Voraussetzung|Bedingung|bedingt|bei)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)),"Conditional approval remains conditional in plain interval/overall summaries");
        }
        return 0;
    }
    static async Task ConcurrentRecognition(string recognition,string english,string german){
        float[] Read(string path){using var reader=new NAudio.Wave.WaveFileReader(path);byte[] bytes=new byte[reader.Length];int read=0,n;while((n=reader.Read(bytes,read,bytes.Length-read))>0)read+=n;var resampler=new Resampler(reader.WaveFormat.SampleRate);return resampler.Push(Capture.Decode(bytes,read,reader.WaveFormat)).Concat(resampler.Finish()).ToArray();}
        var samples=new[]{Read(english),Read(german)};var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();
        await using var engine=new Engine(events.Enqueue,Console.Error.WriteLine,composeParagraphs:false);await engine.Start(recognition,false,false,true,drafts:true);
        long sequence=0;for(int i=0;i<samples.Max(x=>x.Length);i+=5120){for(int s=0;s<2;s++)if(i<samples[s].Length)engine.Enqueue(new(s,sequence++,engine.OriginNs+(long)(i/16000.0*1e9),samples[s][i..Math.Min(i+5120,samples[s].Length)]));await Task.Delay(320);}
        await engine.DisposeAsync();Check(!engine.Failed&&!events.Any(e=>e.errorCode=="QUEUE_OVERFLOW"),"No recognition audio is lost while summaries run");
        string Text(int s)=>string.Join(" ",events.Where(e=>e.streamId==s&&e.kind=="final").Select(e=>e.text));
        Check(Text(0).Contains("country",StringComparison.OrdinalIgnoreCase)&&Text(1).Contains("Projekt",StringComparison.OrdinalIgnoreCase),"Both source languages remain recognizable during summary generation");
    }
    public static async Task<int> Instructions(){
        var options=new SummaryOptions{Language="German"};await using var model=new SummaryModel(options,Console.Error.WriteLine);using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        const string evidence="The team agrees to release on Monday, but only if the tests pass. Maria will send the test report by Friday. It is unresolved who will organize customer training.";
        options.Instructions="Nur offene Fragen darstellen. Keine Entscheidungen, keine Aufgaben und keine Einleitung. Kernbegriffe gern fett hervorheben.";
        var questions=await model.Generate(evidence,"","German",true,timeout.Token);Console.WriteLine(JsonSerializer.Serialize(new{style="open_questions_only",content=questions.Render("German")}));
        Check(questions.Decisions.Length==0&&questions.Tasks.Length==0&&!questions.Render("German").Contains("Montag",StringComparison.OrdinalIgnoreCase)&&!questions.Render("German").Contains("Maria",StringComparison.OrdinalIgnoreCase),"Global question-only instruction filters visible decisions and tasks in overall summaries");
        options.Instructions="Ausschließlich als zusammenhängenden Fließtext schreiben, keine Aufzählungen und keine gesonderten Listen. Hebe zentrale Aussagen fett hervor.";
        var prose=await model.Generate(evidence,"","German",false,timeout.Token);Console.WriteLine(JsonSerializer.Serialize(new{style="prose_only_with_emphasis",content=prose.Render("German"),peakWorkingSetBytes=model.PeakWorkingSetBytes}));
        Check(prose.Prose.Length>0&&prose.Decisions.Length+prose.Tasks.Length+prose.Questions.Length==0,"Global prose-only instruction overrides default list formatting");Check(questions.Render("German").Contains("**")||prose.Prose.Contains("**"),"Key points can be highlighted in model output");return 0;
    }
    public static async Task<int> Contexts(){
        foreach(int size in new[]{8192,16384,32768}){
            var options=new SummaryOptions{ContextTokens=size,Backend=Environment.GetEnvironmentVariable("TKA_TEST_BACKEND")??Compute.Auto,Thinking=Environment.GetEnvironmentVariable("TKA_TEST_THINKING")=="1"};await using var model=new SummaryModel(options,Console.Error.WriteLine);using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(8));var watch=Stopwatch.StartNew();
            var result=await model.Generate("The team agrees to release on Monday, but only if the tests pass. Maria will send the test report by Friday. It is unresolved who will organize customer training.","","German",false,timeout.Token);
            Check(result.Decisions.Length+result.Tasks.Length+result.Questions.Length==0&&!result.Render("German").Contains("**")&&result.Prose.Length>0,"Default output is plain prose without special categories or highlighting");
            Check(result.Prose.Contains("Montag",StringComparison.OrdinalIgnoreCase)&&result.Prose.Contains("test",StringComparison.OrdinalIgnoreCase),"Plain summary retains the conditional release context");
            Console.WriteLine(JsonSerializer.Serialize(new{contextTokens=size,cpuThreads=options.CpuThreads,seconds=watch.Elapsed.TotalSeconds,peakWorkingSetBytes=model.PeakWorkingSetBytes,summary=result.Render("German")}));
        }return 0;
    }
    public static async Task<int> Load(string recognition,string english,string german){
        float[] Read(string path){using var reader=new NAudio.Wave.WaveFileReader(path);byte[] bytes=new byte[reader.Length];int read=0,n;while((n=reader.Read(bytes,read,bytes.Length-read))>0)read+=n;var resampler=new Resampler(reader.WaveFormat.SampleRate);return resampler.Push(Capture.Decode(bytes,read,reader.WaveFormat)).Concat(resampler.Finish()).ToArray();}
        var samples=new[]{Read(english),Read(german)};var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();
        await using var summary=new SummaryModel(new(),Console.Error.WriteLine);using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(8));
        await summary.Generate("The meeting begins. Project Atlas has a budget of 50000 euros.","","German",false,timeout.Token);
        await using var engine=new Engine(events.Enqueue,Console.Error.WriteLine,composeParagraphs:false);await engine.Start(recognition,false,false,true,drafts:true);
        var work=summary.Generate("The team discussed Project Atlas. The Friday release is cancelled. Monday is approved only if all tests pass. Ben will check results by Thursday. The need for customer training is still unresolved. No budget increase was agreed.","Budget: 50000 euros. No final release decision before this interval.","German",false,timeout.Token);
        long sequence=0;for(int i=0;i<samples.Max(x=>x.Length);i+=5120){for(int s=0;s<2;s++)if(i<samples[s].Length)engine.Enqueue(new(s,sequence++,engine.OriginNs+(long)(i/16000.0*1e9),samples[s][i..Math.Min(i+5120,samples[s].Length)]));await Task.Delay(320);}
        await engine.DisposeAsync();var result=await work;Check(!engine.Failed&&!events.Any(e=>e.errorCode=="QUEUE_OVERFLOW"),"Recognition continues without lost queued audio during summary generation");Check(events.Where(e=>e.kind=="final"&&e.text.Length>0).Select(e=>e.streamId).Distinct().Count()==2,"Both audio sources produce final text under summary load");
        Console.WriteLine(JsonSerializer.Serialize(new{kind="short_dual_source_reference_replay_with_simultaneous_summary",recognition=Models.IdFor(recognition),summaryPeakWorkingSetBytes=summary.PeakWorkingSetBytes,generationSeconds=summary.LastGenerationSeconds,queueOverflows=0,summary=result.Render("German")}));return 0;
    }
}

