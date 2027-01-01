using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;

namespace TkaScribe;
// Translation column: prompt format, client against a simulated llama-server and the two-column window with a simulated translator.
// What the real TranslateGemma weights do (quality, speed) is NOT covered here; see models/translategemma-4b-MODEL-CARD.md and the release notes.
internal sealed class FakeTranslator : ITranslator
{
    public readonly List<(string Text,string Source,string Target)> Calls=new();public bool Disposed;public Task? Wait;public int FailNext;public string Device {get;set;}="CPU";
    public async Task<string> Translate(string text,string source,string target,CancellationToken token){lock(Calls)Calls.Add((text,source,target));if(FailNext>0){FailNext--;throw new TimeoutException("simulated stuck request");}if(Wait!=null)await Wait.WaitAsync(token);await Task.Delay(30,token);return $"[{source}>{target}] {text}";}
    public ValueTask DisposeAsync(){Disposed=true;return ValueTask.CompletedTask;}
}
internal static class TranslationTests
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    internal static void Run(){
        var options=new TranslationOptions{Language="Klingon",Backend="TPU",Intensity="Extreme"};options.Normalize();Check(options.Language=="German"&&options.Backend=="Auto"&&options.Intensity=="Medium"&&options.CpuThreads==Compute.Threads("Medium"),"Unknown output language, backend and intensity are normalized to the defaults");
        Check(TranslationLanguages.All.Select(x=>x.Name).Contains("German")&&TranslationLanguages.All.Select(x=>x.Name).Contains("English")&&TranslationLanguages.Code("German")=="de"&&TranslationLanguages.All.Select(x=>x.Code).Distinct().Count()==TranslationLanguages.All.Length,"German and English are offered, codes are unique");
        Check(SummaryLanguages.All.Skip(1).All(TranslationLanguages.Known),"Every language the detector can report is a known translation language");
        var lithuanian=new TranslationOptions{Language="Lithuanian"};lithuanian.Normalize();
        Check(lithuanian.Language=="Lithuanian"&&TranslationLanguages.Code("Lithuanian")=="lt"&&TranslatePrompt.Build("Hallo","German","Lithuanian").Contains("German (de) to Lithuanian (lt)"),"0.12.9.11: Lithuanian is offered as an output language and kept after a restart");
        var settings=JsonSerializer.Deserialize<AppSettings>("{\"Translation\":{\"Language\":\"French\",\"Backend\":\"CPU\",\"Intensity\":\"Low\"}}")!;settings.Normalize();Check(settings.Translation.Language=="French"&&settings.Translation.Backend=="CPU"&&settings.Translation.CpuThreads==Compute.Threads("Low"),"Translation settings are read from the settings file");
        var older=JsonSerializer.Deserialize<AppSettings>("{}")!;older.Normalize();Check(older.Translation.Language=="German","Settings files of earlier versions get the default output language");
        var package=ModelStore.Get(ModelStore.TranslationPackage);Check(package.Kind==ModelStore.Translation&&package.Bundled&&package.Files.Length==1&&package.Files[0].Name=="translategemma-4b-it-Q4_K_M.gguf"&&package.Files[0].Sha256.Length==64&&package.Files[0].Url.StartsWith("https://huggingface.co/")&&package.Files[0].Url.Contains("7c938465a870d8624bcfa98a8e4a3510053c19a8"),"Translation model is a pinned, bundled package with a checksum");
        // 0.12.8: TranslateGemma 12B as an optional choice; an unknown or missing choice falls back to the bundled 4B model.
        var large=ModelStore.Get(ModelStore.TranslationLarge);Check(large.Kind==ModelStore.Translation&&!large.Bundled&&large.Files[0].Name=="translategemma-12b-it-Q4_K_M.gguf"&&large.Files[0].Url.Contains("d7d1d8cc4ff53d4bc883ef33eae3894f07833b63")&&ModelStore.Of(ModelStore.Translation).Count()==2,"0.12.8: TranslateGemma 12B is an optional, pinned translation package");
        var chosen=new TranslationOptions{Model="nonsense"};chosen.Normalize();var kept=new TranslationOptions{Model=ModelStore.TranslationLarge};kept.Normalize();Check(new TranslationOptions().Model==ModelStore.TranslationPackage&&chosen.Model==ModelStore.TranslationPackage&&kept.Model==ModelStore.TranslationLarge&&ModelStore.TranslationOf(null).Id==ModelStore.TranslationPackage,"0.12.8: the translation model defaults to 4B, keeps 12B and turns an unknown choice into 4B");
        Check(ModelCards.Of(ModelStore.TranslationLarge).Quality>ModelCards.Of(ModelStore.TranslationPackage).Quality&&ModelCards.Of(ModelStore.TranslationLarge).Speed<ModelCards.Of(ModelStore.TranslationPackage).Speed&&ModelCards.Of(ModelStore.TranslationPackage).Recommended&&!ModelCards.Of(ModelStore.TranslationLarge).Recommended,"0.12.8: the 12B card rates more accurate and slower; 4B stays recommended");
        string prompt=TranslatePrompt.Build("  Hallo Welt  ","German","English");
        Check(prompt.StartsWith("<start_of_turn>user\nYou are a professional German (de) to English (en) translator.")&&prompt.Contains("Please translate the following German text into English:\n\n\nHallo Welt<end_of_turn>")&&prompt.EndsWith("<start_of_turn>model\n"),"TranslateGemma prompt format");
        string longText=string.Concat(Enumerable.Range(0,120).Select(i=>$"Das ist Satz Nummer {i} mit etwas Text. "));var parts=TranslatePrompt.Split(longText);
        Check(parts.Count>=4&&parts.All(p=>p.Length<=TranslatePrompt.MaxPartChars&&p.Length>0)&&string.Join(" ",parts)==longText.Trim()&&parts.Take(parts.Count-1).All(p=>p.EndsWith('.')),"Long blocks are cut at sentence ends and lose no text");
        Check(TranslatePrompt.Split("   ").Count==0&&TranslatePrompt.Split("Kurz.").Count==1&&TranslatePrompt.Split(new string('x',3000)).Count==(int)Math.Ceiling(3000d/TranslatePrompt.MaxPartChars),"Empty, short and unbroken texts are handled");
        // Recognition first: wait above 6 s of waiting audio, go on below 2 s (hysteresis), never longer than MaxYield.
        Check(!TranslationGate.ShouldYield(5.9,false,TimeSpan.Zero)&&TranslationGate.ShouldYield(6.5,false,TimeSpan.Zero)&&TranslationGate.ShouldYield(3,true,TimeSpan.FromSeconds(5))&&!TranslationGate.ShouldYield(1.5,true,TimeSpan.FromSeconds(5))&&!TranslationGate.ShouldYield(30,true,TranslationGate.MaxYield),"Translation waits while recognition has a backlog, with hysteresis and an upper limit");
        Check(TranslatePrompt.MaxPartChars<=300&&TranslatePrompt.Split(string.Concat(Enumerable.Repeat("Ein Satz mit ein paar Wörtern. ",20))).All(p=>p.Length<=300),"A translation request holds about two sentences, so recognition gets the graphics chip back often");
        Check(TranslateGemmaClient.CleanText(" Hello.<end_of_turn> ")=="Hello.","Translation text is cleaned");
        // Simulated server: request shape and answers like llama-server.
        using var listener=new HttpListener();int port=Free();listener.Prefixes.Add($"http://127.0.0.1:{port}/");listener.Start();var seen=new List<string>();string longRequest=string.Concat(Enumerable.Repeat("Ein Satz hier. ",120));int partCount=TranslatePrompt.Split(longRequest).Count;Check(partCount>=4,"A long block is sent in several short requests");
        var serve=Task.Run(()=>{for(int i=0;i<partCount;i++){var context=listener.GetContext();using var reader=new StreamReader(context.Request.InputStream,Encoding.UTF8);lock(seen)seen.Add(context.Request.HttpMethod+" "+context.Request.Url!.AbsolutePath+" "+reader.ReadToEnd());var body=Encoding.UTF8.GetBytes("{\"content\":\"Hello "+i+".<end_of_turn>\"}");context.Response.ContentType="application/json";context.Response.OutputStream.Write(body);context.Response.Close();}});
        using var client=new TranslateGemmaClient(new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{port}/")});
        int pauses=0;client.BeforePart=_=>{Interlocked.Increment(ref pauses);return Task.CompletedTask;};
        string result=client.TranslateAsync(longRequest,"German","English",CancellationToken.None).GetAwaiter().GetResult();serve.Wait(5000);
        Check(pauses==partCount-1,"Between the parts of a long block the translation asks whether recognition needs the chip first");
        Check(result==string.Join(" ",Enumerable.Range(0,partCount).Select(i=>"Hello "+i+"."))&&seen.Count==partCount&&seen.All(s=>s.StartsWith("POST /completion {")&&s.Contains("\"stop\":[\"\\u003Cend_of_turn\\u003E\"]")&&s.Contains("\"temperature\":0")&&s.Contains("German (de) to English (en)")),"Client sends one completion request per part and joins the answers");
        // Streaming: a slow but flowing answer is never cut off, a stalled one or a silent server ends with a timeout.
        {
            var savedFirst=TranslateGemmaClient.FirstTokenTimeout;var savedIdle=TranslateGemmaClient.IdleTimeout;
            try{
                TranslateGemmaClient.FirstTokenTimeout=TimeSpan.FromSeconds(2);TranslateGemmaClient.IdleTimeout=TimeSpan.FromMilliseconds(700);
                string Sse(string content,bool stop=false)=>"data: {\"content\":"+JsonSerializer.Serialize(content)+",\"stop\":"+(stop?"true":"false")+"}\n\n";
                async Task Send(HttpListenerContext context,string text){var bytes=Encoding.UTF8.GetBytes(text);await context.Response.OutputStream.WriteAsync(bytes);await context.Response.OutputStream.FlushAsync();}
                (string Text,Exception? Error,double Seconds) Ask(Func<HttpListenerContext,Task> handler){
                    using var l=new HttpListener();int p=Free();l.Prefixes.Add($"http://127.0.0.1:{p}/");l.Start();
                    _=Task.Run(async()=>{try{var context=await l.GetContextAsync();using(var reader=new StreamReader(context.Request.InputStream))reader.ReadToEnd();context.Response.ContentType="text/event-stream";context.Response.SendChunked=true;await handler(context);}catch{}});
                    using var c=new TranslateGemmaClient(new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{p}/")});var watch=System.Diagnostics.Stopwatch.StartNew();
                    try{return (c.TranslateAsync("Ein kurzer Satz.","German","English",CancellationToken.None).GetAwaiter().GetResult(),null,watch.Elapsed.TotalSeconds);}catch(Exception ex){return ("",ex,watch.Elapsed.TotalSeconds);}
                }
                var flowing=Ask(async context=>{for(int i=0;i<12;i++){await Send(context,Sse("Wort"+i+" "));await Task.Delay(250);}await Send(context,Sse("<end_of_turn>",true));context.Response.Close();});
                Check(flowing.Error==null&&flowing.Text==string.Join(" ",Enumerable.Range(0,12).Select(i=>"Wort"+i))&&flowing.Seconds>2.5,$"A slow but flowing answer that takes longer than the first-token limit is completed ({flowing.Seconds:0.0} s, {flowing.Error?.Message})");
                var stalled=Ask(async context=>{await Send(context,Sse("Wort0 "));await Send(context,Sse("Wort1 "));await Task.Delay(4000);});
                Check(stalled.Error is TimeoutException&&stalled.Seconds<3.5,$"An answer that stops flowing ends with a timeout after the idle limit ({stalled.Seconds:0.0} s)");
                var silent=Ask(async context=>{await Task.Delay(5000);});
                Check(silent.Error is TimeoutException&&silent.Seconds>1.5&&silent.Seconds<4,$"A server that never starts answering ends with a timeout after the first-token limit ({silent.Seconds:0.0} s)");
            }finally{TranslateGemmaClient.FirstTokenTimeout=savedFirst;TranslateGemmaClient.IdleTimeout=savedIdle;}
            var sb=new StringBuilder();
            Check(TranslateGemmaClient.ReadChunk("data: {\"content\":\"Hi\",\"stop\":false}",sb,out bool stop1)&&!stop1&&TranslateGemmaClient.ReadChunk("data: {\"content\":\" you\",\"stop\":true}",sb,out bool stop2)&&stop2&&sb.ToString()=="Hi you"&&!TranslateGemmaClient.ReadChunk("data: [DONE]",sb,out _)&&!TranslateGemmaClient.ReadChunk("",sb,out _)&&!TranslateGemmaClient.ReadChunk("data: {broken",sb,out _)&&TranslateGemmaClient.ReadChunk("{\"content\":\" plain\"}",sb,out bool stop3)&&!stop3&&sb.ToString()=="Hi you plain","Answer lines are read as server-sent events or plain JSON");
            // A stalled request is asked once more without a restart while the server still answers; a dead server or a second stall is reported.
            int calls=0;
            string again=TranslateGemmaClient.RetryIfAlive(()=>{calls++;if(calls==1)throw new TimeoutException();return Task.FromResult("ok");},()=>Task.FromResult(true)).GetAwaiter().GetResult();
            Check(again=="ok"&&calls==2,"A stalled request is asked again once while the server is alive");
            calls=0;bool dead=false;try{TranslateGemmaClient.RetryIfAlive(()=>{calls++;throw new TimeoutException();},()=>Task.FromResult(false)).GetAwaiter().GetResult();}catch(TimeoutException){dead=true;}
            Check(dead&&calls==1,"A stalled request on a server that no longer answers is reported at once (the caller restarts the model)");
            calls=0;bool twice=false;try{TranslateGemmaClient.RetryIfAlive(()=>{calls++;throw new TimeoutException();},()=>Task.FromResult(true)).GetAwaiter().GetResult();}catch(TimeoutException){twice=true;}
            Check(twice&&calls==2,"A second stall is reported after exactly one repeat");
            // Regression (measured 2026-11-21): a broken connection ("response ended prematurely") while the server is fine is repeated, not a restart.
            calls=0;string broken=TranslateGemmaClient.RetryIfAlive(()=>{calls++;if(calls==1)throw new HttpRequestException("The response ended prematurely.");return Task.FromResult("ok");},()=>Task.FromResult(true)).GetAwaiter().GetResult();
            Check(broken=="ok"&&calls==2,"A request whose connection broke is asked again once while the server is alive");
            calls=0;bool gone=false;try{TranslateGemmaClient.RetryIfAlive(()=>{calls++;throw new HttpRequestException("refused");},()=>Task.FromResult(false)).GetAwaiter().GetResult();}catch(HttpRequestException){gone=true;}
            Check(gone&&calls==1,"A broken connection to a server that is gone is reported at once");
        }
        // Every request to a local model server uses a fresh connection (Connection: close), so no request lands on a connection the server just closed.
        {
            using var l=new HttpListener();int p=Free();l.Prefixes.Add($"http://127.0.0.1:{p}/");l.Start();var headers=new List<string>();
            var answer=Task.Run(()=>{for(int i=0;i<2;i++){var c=l.GetContext();lock(headers)headers.Add((c.Request.Headers["Connection"]??"")+"|"+c.Request.KeepAlive);c.Response.StatusCode=200;c.Response.Close();}});
            using var local=LocalHttp.Create($"http://127.0.0.1:{p}/",TimeSpan.FromSeconds(10));
            for(int i=0;i<2;i++)using(local.GetAsync("health").GetAwaiter().GetResult()){}
            answer.Wait(5000);Check(headers.Count==2&&headers.All(h=>h.StartsWith("close",StringComparison.OrdinalIgnoreCase)&&h.EndsWith("|False")),"Local model servers get every request on a fresh connection: "+string.Join(", ",headers));
        }
    }
    static int Free(){var l=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);l.Start();int p=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return p;}
    // --translation-test: the real TranslateGemma weights through the real llama.cpp runtime (set LIVE_TRANSCRIPT_MODELS_ROOT to the folder with the weights).
    internal static int Real(){
        var samples=new (string Text,string Source,string Target,string[] Expect)[]{
            ("Das Projekt wird nächste Woche abgeschlossen, und wir prüfen die Ergebnisse gemeinsam.","German","English",["project","week"]),
            ("The meeting starts at nine o'clock tomorrow morning, please bring the updated budget.","English","German",["neun","Budget"]),
            ("Wir müssen über die Größe der Änderungen und die Kosten für die Prüfung sprechen.","German","French",["coût","changements"]),
            ("The release is planned for Friday.","English","Japanese",["金曜"]),
            ("Okay. Then let's start. First, the status of the project: the development is on schedule, but the tests found two problems in the export. Second, the budget: we are within the limit. Third, the next steps: the team will fix the export by Wednesday and the customer will receive the new version on Friday.","English","German",["Export","Mittwoch"])};
        var total=System.Diagnostics.Stopwatch.StartNew();var service=TranslateGemmaService.Start(new TranslationOptions{Backend=Environment.GetEnvironmentVariable("TKA_TEST_BACKEND")??Compute.Auto,Intensity=Environment.GetEnvironmentVariable("TKA_TEST_INTENSITY")??Compute.Medium});Console.WriteLine($"Model ready after {total.Elapsed.TotalSeconds:0.0} s on {service.Device}");int failed=0;
        try{
            int repeat=int.TryParse(Environment.GetEnvironmentVariable("TKA_TEST_REPEAT"),out var n)?n:1;foreach(var s in Enumerable.Repeat(samples,repeat).SelectMany(x=>x)){
                var watch=System.Diagnostics.Stopwatch.StartNew();string text=service.Translate(s.Text,s.Source,s.Target,CancellationToken.None).GetAwaiter().GetResult();
                bool ok=text.Length>0&&s.Expect.Any(x=>text.Contains(x,StringComparison.OrdinalIgnoreCase));if(!ok)failed++;
                Console.WriteLine($"{(ok?"OK  ":"CHECK")} {s.Source}>{s.Target} {watch.Elapsed.TotalSeconds:0.0} s · {s.Text.Length} chars\n  {s.Text}\n  => {text}");
            }
        }finally{service.DisposeAsync().AsTask().GetAwaiter().GetResult();}
        Console.WriteLine(failed==0?"PASS: real TranslateGemma translations":$"{failed} translation(s) without the expected word");return failed==0?0:1;
    }
}
internal sealed class PreviewTranslator : ITranslator
{
    public Task<string> Translate(string text,string source,string target,CancellationToken token)=>Task.FromResult(text.Contains("next steps")?"Heute besprechen wir die nächsten Schritte für das Projekt.":"Der nächste Meilenstein ist die Veröffentlichung. Lassen Sie uns die offenen Fragen klären.");
    public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
}
internal sealed partial class MainWindow
{
    // Design preview (--ui-preview --translation): the column open with canned translations, no model needed.
    internal async Task PreviewTranslation(){
        TranslatorFactory=()=>new PreviewTranslator();Apply(new(1,Guid.Empty,1,1,2,"final",5000,9000,"The next milestone is the release. Let's review the remaining questions."));
        ToggleTranslation(true,false);for(int i=0;i<40&&tlines.Values.Any(l=>l.Done==null);i++)await Task.Delay(100);UpdateLayout();
    }
    // Runs inside the real window (--ui-test): two columns side by side, queue, language change, failure, release of the model.
    internal async Task CheckTranslation(){
        async Task Settle(){await Task.Delay(100);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        async Task Until(Func<bool> ok,string message){for(int i=0;i<80&&!ok();i++)await Task.Delay(100);Require(ok(),message);}
        Rect Where(Run run)=>run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        string savedLanguage=settings.Translation.Language;bool savedSummary=drawerOpen;var fake=new FakeTranslator();
        try{
            await ClearAll();if(drawerOpen)ToggleSummary(false,false);if(translationOpen)ToggleTranslation(false,false);
            translateTarget.SelectedItem="English";TranslatorFactory=()=>fake;await Settle();
            // The "Ready when you are" text stands over the transcript side only while the translation column is open.
            Require(transcript.Children.Contains(placeholder)&&double.IsNaN(placeholder.Width),"Closed translation column: the placeholder text uses the whole width");
            ToggleTranslation(true,false);await Settle();Require(placeholder.HorizontalAlignment==HorizontalAlignment.Left&&placeholder.Width<transcript.ActualWidth/2&&placeholder.Width>40,"Open translation column: the placeholder text stands over the transcript side only");ToggleTranslation(false,false);await Settle();Require(double.IsNaN(placeholder.Width),"The placeholder text is centred again when the column closes");
            var id=Guid.NewGuid();const string german1="Wir besprechen heute den Projektstand und die nächsten Schritte für das Team.",german2="Das ist noch nicht fertig und wird noch geändert.",english3="The release is planned for next week, and we will review the results together.";
            Apply(new(1,id,0,1,1,"final",0,3000,german1));Apply(new(1,id,0,2,1,"partial",3000,5000,german2));Apply(new(1,id,0,3,1,"final",5000,8000,english3));await Settle();
            Require(!translationOpen&&TranslationColumnWidth==0&&tlines.Values.All(l=>l.Cell.Blocks.Count==0)&&fake.Calls.Count==0&&!TranslatorLoaded&&translateTarget.Visibility==Visibility.Collapsed,"Closed translation column: nothing is translated, loaded or shown");
            Require(translateToggle.IsVisible&&translateToggle.ToolTip is string tip&&tip.Contains("Translation"),"The translation button is in the transcript tools");
            double before=Width;ToggleTranslation(true,false);await Settle();
            Require(translationOpen&&translateTarget.Visibility==Visibility.Visible&&TranslationColumnWidth==1&&tlines.Values.All(l=>l.Cell.Blocks.Count==1),"Opening shows the translation column and the language list");
            Require(Math.Abs(Width-before-translationGrowth)<2&&translationGrowth<=TranscriptColumnWidth/2+1&&TranscriptMinimum==Math.Max(TranscriptColumnWidth*1.5,ChipRowNeed),"The window widens to the left by half the transcript width (as far as the screen allows)");
            Require(SimpleViewActive||System.Windows.Controls.DockPanel.GetDock(loadGroup!)==System.Windows.Controls.Dock.Right&&Math.Abs(loadGroup!.TranslatePoint(new Point(),this).Y-statusTranslation.TranslatePoint(new Point(),this).Y)<1&&Math.Abs(loadGroup.TranslatePoint(new Point(),this).Y-RecognitionMenu.TranslatePoint(new Point(),this).Y)<1,"0.12.9.7: with the translation open both model chips and the load display stand in one line");
            await Until(()=>TranslationOf(id,0,1)=="["+"German>English] "+german1,"A finished German block is translated into English");
            Require(TranslationOf(id,0,3)==english3&&!fake.Calls.Any(c=>c.Text==english3),"A block already in the output language is shown unchanged without a model call");
            Require(string.IsNullOrEmpty(TranslationOf(id,0,2))&&!fake.Calls.Any(c=>c.Text==german2),"A block that is still in progress is not translated");
            var first=tlines[(id,0,1)];var orig=rows[(id,0,1)].Body;Rect left=Where(orig),right=Where(first.Body);
            Require(right.Left>left.Left+100&&Math.Abs(right.Top-left.Top)<2,"Original and translation stand side by side on one line");
            Apply(new(1,id,0,2,2,"final",3000,5000,german2));await Until(()=>TranslationOf(id,0,2)=="[German>English] "+german2,"A block is translated when it is finished");
            Require(Where(tlines[(id,0,2)].Body).Top>Where(first.Body).Top&&Math.Abs(Where(tlines[(id,0,2)].Body).Top-Where(rows[(id,0,2)].Body).Top)<2,"Translations stay level with their original blocks");
            Require(first.Meta.Text=="Microphone  ·  German → English"&&TranslationOf(id,0,1)!=null&&ReferenceEquals(first.Meta.Foreground,Muted)&&ReferenceEquals(rows[(id,0,1)].Meta.Foreground,Muted),"The translation header names the speaker, source and target language, in the same grey as the transcript header");
            ResizeText(2);Require(first.Body.FontSize==settings.FontSize&&rows[(id,0,1)].Body.FontSize==settings.FontSize,"Text size applies to both columns");ResizeText(-2);
            await Settle();{var shadeAt=divider.TranslatePoint(new Point(),this);var shadeEnd=divider.TranslatePoint(new Point(divider.ActualWidth,divider.ActualHeight),this);var mid=transcript.TranslatePoint(new Point(transcript.ActualWidth/2,0),this);var origin=Where(orig);var shift=Where(first.Body);
            // 0.12.8.2 (user request 2026-12-04): no dividing line; the translation half has a light grey background up to the frame edge.
            Require(divider.Name=="TranslationShade"&&divider.IsVisible&&divider.Width is double.NaN&&divider.Background is System.Windows.Media.SolidColorBrush shade&&shade.Color==((System.Windows.Media.SolidColorBrush)FindResource("Control")).Color&&Math.Abs(shadeAt.X-mid.X)<2&&shadeEnd.X>=scroll.TranslatePoint(new Point(scroll.ActualWidth,0),this).X+ShellPadding-1&&shadeEnd.Y>=scroll.TranslatePoint(new Point(0,scroll.ActualHeight),this).Y+ShellPadding-1&&shift.Left>origin.Left&&backlog.ColumnDefinitions[1].Width.Value==1,$"The translation column has a light grey background instead of a dividing line (shade {shadeAt.X:0}–{shadeEnd.X:0}×{shadeAt.Y:0}–{shadeEnd.Y:0}, middle {mid.X:0}, original {origin}, translation {shift}, brush {divider.Background})");}
            // 0.12.8.2 (reported 2026-12-04): with the summary column open, opening the translation narrowed it, so its options wrapped and cut off Rebuild all.
            {ToggleTranslation(false,false);await Settle();ToggleSummary(true,false);await Settle();double summaryBefore=summaryHost.ActualWidth,windowBefore=Width;ToggleTranslation(true,true);await Until(()=>!translationAnimating,"The translation column finishes opening");await Settle();
            Require(Math.Abs(summaryHost.ActualWidth-summaryBefore)<1&&Width>=windowBefore-1,$"Opening the translation keeps the width of the summary column; the window grows instead ({summaryBefore:0} → {summaryHost.ActualWidth:0} px)");
            ToggleSummary(false,false);await Settle();before=Width-translationGrowth;}
            LoadMeter.Add(new(12,34,5.5,56,9,16));Require(LoadMeter.Count>=1&&LoadMeter.ToolTip is string meterTip&&meterTip.Contains("CPU 12 %")&&meterTip.Contains("GPU 34 %")&&meterTip.Contains("SSD 5.5 MiB/s")&&meterTip.Contains("RAM 56 %"),"The load display shows CPU, GPU, SSD and RAM");
            // Regression: blocks that are already in the output language need no model call; a worker that ends without waiting must not block the next ones.
            await Until(()=>tWorker==null&&tQueue.Count==0,"The translation worker is idle");
            const string englishOnly="We are going to review the results together on Friday, and this is the plan for the week.",germanNext="Das ist noch eine Aufgabe für die nächste Woche, und wir werden sie gemeinsam besprechen.";
            Apply(new(1,id,0,20,1,"final",30000,31000,englishOnly));await Settle();await Until(()=>tWorker==null,"The worker finishes after blocks in the output language");Require(TranslationOf(id,0,20)==englishOnly,"A block in the output language is shown unchanged");
            Apply(new(1,id,0,21,1,"final",31000,32000,germanNext));await Until(()=>TranslationOf(id,0,21)=="[German>English] "+germanNext,"A foreign block after blocks in the output language is still translated (the worker restarts)");
            // Recording notes (lock, sleep, missing audio): an entry of its own at its time, labelled, kept as it is in the translation column, never sent to the model.
            {
                var start=epochs.GetValueOrDefault(id,currentStart);BeginPauses(id);Pauses!.Lock(start.AddMinutes(4));Pauses.Suspend(start.AddMinutes(5));Pauses.Resume(start.AddMinutes(20));Pauses.Unlock(start.AddMinutes(21));
                FlushPauses(true,start.AddMinutes(22));await Settle();var note=segments.Ordered.FirstOrDefault(x=>x.sessionId==id&&x.streamId==NoteStream);
                Require(note!=null&&note.text.StartsWith("Recording note · PC was in sleep mode")&&Math.Abs(note.startMs-4*60000)<1&&TranslationOf(id,NoteStream,note.segmentId)==note.text&&!fake.Calls.Any(c=>c.Text==note.text),"A sleep phase gives a recording note at its time that is not translated");
                Require(Text().Contains("Recording note\n"+note!.text)&&rows[(id,NoteStream,note.segmentId)].Body.FontStyle==FontStyles.Italic,"The note is labelled \"Recording note\" in the transcript text and shown in italics");
                Require(Pauses==null,"Stop or Pause ends the pause log of the recording session");
            }
            // Recognition first: with audio waiting for recognition the next block waits; it is translated once the backlog has gone.
            await Until(()=>tWorker==null,"The worker is idle before the priority check");double backlogSeconds=20;PendingRecognitionOverride=()=>backlogSeconds;
            try{
                const string waitsForRecognition="Wir warten mit der Übersetzung, bis die Spracherkennung wieder aufgeholt hat, und machen dann weiter.";
                Apply(new(1,id,0,26,1,"final",36000,37000,waitsForRecognition));await Task.Delay(800);UpdateBacklog();
                Require(TranslationYielding&&!fake.Calls.Any(c=>c.Text==waitsForRecognition)&&backlogTrack[1].ToolTip is string paused&&paused.Contains("paused while the transcription catches up"),"While audio waits for recognition the translation waits and says so");
                backlogSeconds=0;await Until(()=>TranslationOf(id,0,26)=="[German>English] "+waitsForRecognition,"The waiting block is translated once recognition has caught up");Require(!TranslationYielding,"The pause ends with the recognition backlog");
            }finally{PendingRecognitionOverride=null;}
            // A request that gets no answer: the model is restarted and the block is tried again (a GPU problem moves the model to the CPU).
            int before22=fake.Calls.Count;fake.FailNext=1;Apply(new(1,id,0,22,1,"final",32000,33000,"Wir prüfen heute noch einmal den Zeitplan und die offenen Punkte für das Team."));
            await Until(()=>TranslationOf(id,0,22)is {} t22&&t22.StartsWith("[German>English]"),"A block whose request failed is translated after the restart");Require(fake.Calls.Count(c=>c.Text.StartsWith("Wir prüfen heute"))==2&&tFailStreak==0,"The failed request was repeated once and the failure counter was reset");
            fake.Device="GPU";fake.FailNext=1;Apply(new(1,id,0,23,1,"final",33000,34000,"Wir besprechen morgen früh die Ergebnisse der Prüfung und die nächsten Schritte für das Team."));
            await Until(()=>TranslationOf(id,0,23)is {} t23&&t23.StartsWith("[German>English]"),"A block is translated after one GPU problem");Require(!tCpuOnly&&tGpuFailures==0,"One slow answer does not move the translation to the CPU for the meeting");
            fake.FailNext=2;Apply(new(1,id,0,25,1,"final",35000,36000,"Wir klären übermorgen die offenen Fragen zur Planung und zum Budget mit dem ganzen Team."));
            await Until(()=>TranslationOf(id,0,25)is {} t25&&t25.StartsWith("[German>English]"),"A block is translated after two GPU problems in a row");Require(tCpuOnly,"After two GPU problems in a row the model is started on the CPU for the rest of the meeting");tCpuOnly=false;fake.Device="CPU";
            // Stop never waits for ever: with no progress the rest is given up and marked.
            TranslationStallSeconds=1;var never=new TaskCompletionSource();fake.Wait=never.Task;Apply(new(1,id,0,24,1,"final",34000,35000,"Das ist ein Satz, der nie übersetzt wird, weil das Modell nicht mehr antwortet, und wir warten nicht."));await Settle();
            var giveUp=FinishTranslation();Require(await Task.WhenAny(giveUp,Task.Delay(20000))==giveUp,"Stop does not wait for a translation that no longer moves");await Settle();
            Require(TranslationOf(id,0,24)=="⚠ not translated"&&status.Text.Contains("Translation incomplete"),"Blocks that could not be translated are marked and reported");
            fake.Wait=null;TranslationStallSeconds=120;await Until(()=>tWorker==null,"The stuck worker ends after it was given up");            // Backlog bar and saving: translations are held back so that blocks wait.
            string folder=Path.Combine(Path.GetTempPath(),"tka-translation-"+Guid.NewGuid().ToString("N"));string savedFolder=settings.DataFolder;bool savedText=settings.SaveText;
            try{
                settings.DataFolder=folder;settings.SaveText=true;files=new(settings,SetStatus);files.Begin(Clock.Ns,DateTimeOffset.UtcNow);savedSessions.Add(id);epochs[id]=DateTimeOffset.UtcNow;
                var gate=new TaskCompletionSource();fake.Wait=gate.Task;
                for(int i=0;i<4;i++)Apply(new(1,id,0,10+i,1,"final",20000+i*1000,21000+i*1000,"Wir besprechen heute den Projektstand und die nächsten Schritte für das Team, Block "+i+"."));await Settle();UpdateBacklog();
                Require(TranslationPending>=3&&BacklogFractions[1]>0&&backlogTrack[1].ToolTip is string waiting&&waiting.Contains("waiting for translation"),"Blocks that wait for their translation fill the translation backlog bar");
                // 0.12.9.14 (user request 2026-12-07): the bars take only the first third of their column and stay clear of the Scribe Helper.
                Require(backlogTrack.All(t=>t.Parent is System.Windows.Controls.Grid cell&&System.Windows.Controls.Grid.GetColumn(t)==0&&cell.ColumnDefinitions.Count==2&&cell.ColumnDefinitions[0].Width==new GridLength(BacklogShare,GridUnitType.Star)&&cell.ColumnDefinitions[1].Width==new GridLength(1-BacklogShare,GridUnitType.Star))&&BacklogShare<=.34,"0.12.9.14: each backlog bar spans only a third of its column");
                UpdateLayout();if(translationOpen&&backlogTrack[1].IsVisible&&backlogTrack[1].ActualWidth>0&&helperButton.IsVisible){var bar=backlogTrack[1];double barRight=bar.TranslatePoint(new Point(bar.ActualWidth,0),this).X,helperLeft=helperButton.TranslatePoint(new Point(0,0),this).X,barTop=bar.TranslatePoint(new Point(0,0),this).Y,helperBottom=helperButton.TranslatePoint(new Point(0,helperButton.ActualHeight),this).Y;
                    // 0.12.9.17: the helper walks in the header now, far above the bar; the bar must still never cross it.
                    Require((barRight<helperLeft-8||helperBottom<barTop)&&Math.Abs(bar.ActualWidth-((FrameworkElement)bar.Parent).ActualWidth*BacklogShare)<1.5,$"0.12.9.14: the translation backlog bar never crosses the Scribe Helper ({barRight:0}/{helperLeft:0}, {helperBottom:0}/{barTop:0})");}
                var finishing=FinishTranslation();await Task.Delay(300);Require(!finishing.IsCompleted,"Stop waits for the translation backlog");gate.SetResult();await finishing;UpdateBacklog();
                Require(TranslationPending==0&&BacklogFractions[1]==0&&Enumerable.Range(10,4).All(i=>TranslationOf(id,0,10+i-10)!=null&&TranslationOf(id,0,10+i-10)!.StartsWith("[German>English]")),"Stop finishes the whole translation backlog");
                await files.TextsWritten();string translationFile=Path.Combine(Path.GetDirectoryName(files.TextPath)!,files.BaseName+".translation-English_TGemma4B.txt");
                Require(File.Exists(translationFile)&&File.ReadAllText(translationFile).Contains("[German>English] Wir besprechen heute den Projektstand und die nächsten Schritte für das Team, Block 3."),"The translation is saved in a separate text file beside the transcript");
                await files.End();
            }finally{fake.Wait=null;files=null;settings.DataFolder=savedFolder;settings.SaveText=savedText;savedSessions.Remove(id);try{if(Directory.Exists(folder))Directory.Delete(folder,true);}catch(IOException){}}            // The model is released once the recording has ended and nothing is left to translate.
            await Until(()=>!TranslatorLoaded&&fake.Disposed,"The translation model is released when nothing is left to do");int calls=fake.Calls.Count;
            // Language change: everything is translated again.
            fake.Disposed=false;translateTarget.SelectedItem="German";
            await Until(()=>TranslationOf(id,0,3)=="[English>German] "+english3&&TranslationOf(id,0,1)==german1&&TranslationOf(id,0,2)==german2,"Changing the output language translates all blocks again");
            Require(fake.Calls.Count==calls+2&&settings.Translation.Language=="German","Only the blocks in another language need the model; the language is remembered");
            // A failing model: no endless retries, no placeholders stay behind.
            TranslatorFactory=()=>throw new IOException("boom");await Until(()=>!TranslatorLoaded&&fake.Disposed,"The model is released again");
            Apply(new(1,id,0,4,1,"final",8000,9000,"The next meeting is on Friday, and the whole team will be there."));await Until(()=>tFailure!=null,"A model that cannot be loaded is reported once");await Settle();
            Require(status.Text.Contains("Translation unavailable · boom")&&tlines.Values.All(l=>l.Body.Text!="…")&&TranslationPending==0,"A failed load shows the reason and leaves no placeholder or queue");
            // Reopening retries.
            TranslatorFactory=()=>fake;fake.Disposed=false;ToggleTranslation(false,false);await Settle();Require(!translationOpen&&TranslationColumnWidth==0&&tlines.Values.All(l=>l.Cell.Blocks.Count==0)&&Math.Abs(Width-before)<2&&divider.Visibility==Visibility.Collapsed,"Closing hides the column, the dividing line and gives the width back");
            ToggleTranslation(true,false);await Until(()=>TranslationOf(id,0,4)=="[English>German] The next meeting is on Friday, and the whole team will be there.","Reopening the column tries the translation again");
            // Clear all.
            await ClearAll();Require(tlines.Count==0&&!TranscriptRows.Any()&&sections.Count==1&&translationOpen,"Clear all empties both columns");
            Apply(new(1,Guid.NewGuid(),0,1,1,"final",0,1000,"Neuer Anfang nach dem Löschen der Ansicht und mit ausreichend vielen Wörtern."));await Settle();Require(tlines.Count==1&&tlines.Values.First().Cell.Blocks.Count==1,"New blocks after Clear all get both columns");
            ToggleTranslation(false,false);await Settle();Console.WriteLine("PASS: translation column opens beside the transcript, translates finished blocks, follows language changes, reports failures and releases the model");
        }finally{
            TranslatorFactory=null;if(translationOpen)ToggleTranslation(false,false);translateTarget.SelectedItem=savedLanguage;
            await ClearAll();await DisposeTranslation();if(savedSummary!=drawerOpen)ToggleSummary(savedSummary,false);
        }
    }
}
