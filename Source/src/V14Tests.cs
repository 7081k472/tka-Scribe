using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace TkaScribe;

// 0.14.0.0 (user request 2026-12-09): logo hover, meeting prompt logo, Scribe Helper (off-topic answer, model chip, load on open),
// compact layout, "Additional information", model abbreviations and part numbers in file names, Whisper Large v3, model badges,
// recommended/included models and the grey background of models still to download.
internal static class V14Tests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static readonly DateTimeOffset Utc=new(2026,12,9,10,0,0,TimeSpan.Zero);
    internal static void Unit(){
        Models();Names();AddInfo();Helper();ModelStart();
        var s=JsonSerializer.Deserialize<AppSettings>("{\"Layout\":\"Tiny\",\"AdditionalInfoOcr\":\"AfterRecording\"}")!;s.Normalize();
        Check(s.Layout=="Normal","An unknown layout falls back to Normal; the former text-recognition choice is ignored");
        Console.WriteLine("PASS: 0.14.0.0 models, names, additional information, helper, settings");
    }
    // 0.14.0.10: the prompt is chosen while the model is still loading: it waits for that load; a cancelled load is started again.
    static void ModelStart(){
        Task.Run(async()=>{
            var model=new SummaryModel(new SummaryOptions(),_=>{});int starts=0;var gate=new TaskCompletionSource();
            model.StartForTest=async token=>{starts++;await gate.Task.WaitAsync(token);};
            using var cancel=new CancellationTokenSource();var first=model.Prepare(cancel.Token);var second=model.Prepare(default);await Task.Delay(50);
            Check(starts==1&&!second.IsCompleted&&!model.IsLoaded,"A second request waits while the model is loading");
            cancel.Cancel();try{await first;Check(false,"The cancelled load ends");}catch(OperationCanceledException){}
            await Task.Delay(50);Check(starts==2&&!second.IsCompleted,"A cancelled load is not taken for a loaded model");
            gate.SetResult();await second;await model.Prepare(default);Check(starts==2&&model.IsLoaded,"A loaded model is used again");
            await model.Unload();Check(!model.IsLoaded,"An unloaded model is loaded again for the next request");await model.Prepare(default);Check(starts==3,"The model starts again after unloading");await model.DisposeAsync();
        }).GetAwaiter().GetResult();
    }
    static void Models(){
        // Abbreviations: one per transcription and translation model, short, letters and digits only, unique.
        var ids=ModelStore.Of(ModelStore.Recognition).Concat(ModelStore.Of(ModelStore.Translation)).Select(p=>p.Id).ToArray();
        var codes=ids.Select(ModelCodes.Of).ToArray();
        Check(codes.All(c=>c.Length is >=4 and <=12&&c.All(char.IsAsciiLetterOrDigit))&&codes.Distinct().Count()==codes.Length,"Every transcription and translation model has its own short file-name code: "+string.Join(", ",codes));
        Check(ModelCodes.Of("parakeet-ultra")=="ParakeetU"&&ModelCodes.Of("whisper-large-v3")=="WhisperL3"&&ModelCodes.Of(ModelStore.TranslationPackage)=="TGemma4B"&&ModelCodes.Of("unknown")==""&&ModelCodes.Of(null)=="","Known codes and none for an unknown id");
        // Whisper Large v3: whisper.cpp runtime, original language, own options, pinned official GGML file.
        var large=ModelStore.Get("whisper-large-v3");var profile=ModelCatalog.Get("whisper-large-v3");
        Check(TkaScribe.Models.Known("whisper-large-v3")&&TkaScribe.Models.IsWhisper("whisper-large-v3")&&!TkaScribe.Models.Translates("whisper-large-v3")&&TkaScribe.Models.Translates("whisper")&&TkaScribe.Models.Translates("whisper-base")&&!profile.Translates&&profile.Output=="Original language","Whisper Large v3 runs in the Whisper runtime and keeps the original language; Medium and Base still translate");
        Check(large.Files[0].Name=="ggml-large-v3-q5_0.bin"&&large.Files[0].Bytes==1081140203&&large.Files[0].Sha256=="d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1"&&large.Files[0].Url.Contains("/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/")&&!large.Bundled&&large.License=="MIT","Whisper Large v3 is an optional download, pinned by revision, size and SHA-256");
        var options=new ModelOptions{SelectedModel="whisper-large-v3"};Check(ReferenceEquals(options.TranslationOptions,options.WhisperLarge)&&options.WhisperLarge.WindowSeconds==10,"Whisper Large v3 keeps its own window settings");
        var repaired=JsonSerializer.Deserialize<ModelOptions>("{\"SelectedModel\":\"whisper-large-v3\",\"WhisperLarge\":null}")!;repaired.Normalize();repaired.Validate();Check(repaired.WhisperLarge.WindowSeconds==10,"Older settings without Large v3 options are repaired");
        // Ratings: 1..5 and in the order of the measured processing times (Parakeet < Base < Nemotron < Medium); Large v3 is not faster than Medium.
        int Speed(string id)=>ModelCatalog.Get(id).Speed;
        Check(ModelCatalog.All.All(m=>m.Accuracy is >=1 and <=5&&m.Speed is >=1 and <=5)&&Speed("parakeet")>=Speed("whisper-base")&&Speed("whisper-base")>=Speed("nemotron")&&Speed("nemotron")>Speed("whisper")&&Speed("whisper-large-v3")<=Speed("whisper")&&Speed("qwen3-asr")>=Speed("whisper")&&Speed("cohere-2")>=Speed("whisper")&&Speed("cohere-2")<Speed("parakeet"),"Speed ratings follow the measured order");
        Check(!ModelCatalog.All.Any(m=>m.Character.Contains("Largest compute cost")&&m.Id!="whisper-large-v3"),"Only the largest model is described as the most expensive one");
        // Recommended and included (user decision 2026-12-09): summary 9B recommended, 2B included; transcription Parakeet Ultra; translation 4B.
        foreach(var kind in new[]{ModelStore.Recognition,ModelStore.Summary,ModelStore.Translation}){
            var infos=ModelStore.Of(kind).Select(p=>ModelCards.Of(p.Id)).ToArray();
            Check(infos.Count(i=>i.Recommended)==(kind==ModelStore.Recognition?2:1)&&infos.Count(i=>i.Bundled)==1,kind+": one recommended model (transcription: Parakeet Ultra and TinyASR) and one included model");
        }
        Check(ModelCards.Of("qwen3.5-9b-q4").Recommended&&!ModelCards.Of("qwen3.5-9b-q4").Bundled&&ModelCards.Of("qwen3.5-2b-q4").Bundled&&!ModelCards.Of("qwen3.5-2b-q4").Recommended,"Summary: Qwen3.5 9B recommended, Qwen3.5 2B included");
        Check(ModelCards.Of("parakeet-ultra").Recommended&&ModelCards.Of("parakeet-ultra").Bundled&&ModelCards.Of(ModelStore.TranslationPackage).Recommended&&ModelCards.Of(ModelStore.TranslationPackage).Bundled,"Transcription: Parakeet Ultra and translation: TranslateGemma 4B are recommended and included");
        Check(ModelCards.RowBackground(false,true)=="Clear"&&ModelCards.RowBackground(false,true,"Card")=="Card"&&ModelCards.RowBackground(false,false)=="Control"&&ModelCards.RowBackground(true,false)=="Selection","A downloaded model keeps the light surface, one still to download is grey, the chosen one keeps the selection tint");
    }
    static string Folder(string tag)=>Path.Combine(Path.GetTempPath(),"tka-v14-"+tag+"-"+Guid.NewGuid().ToString("N"));
    static void Feed(SessionFiles files,int stream,long start,int samples)=>files.Audio(new Frame(stream,0,start*62500,new float[samples]));
    static void Names(){
        // One part: after saving, no part number; the transcript names the model.
        string folder=Folder("one");
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=60,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;settings.Recognition.SelectedModel="parakeet-ultra";
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(0,Utc);
            Feed(files,0,0,20*16000);Feed(files,1,0,20*16000);files.Transcript([new(Utc.AddSeconds(2),"Microphone","Only part.")]);
            files.End().GetAwaiter().GetResult();string meeting=Path.GetFileName(Directory.GetDirectories(folder).Single())!;
            Check(File.Exists(Path.Combine(folder,meeting,meeting+"_part1_ParakeetU.txt")),"While saving, the part is still “_part1”");
            Check(files.AddDuration().Count==0,"The names are updated without errors");
            string dir=Directory.GetDirectories(folder).Single();var names=Directory.GetFiles(dir).Select(f=>Path.GetFileName(f)!).ToHashSet();
            Check(names.Contains(meeting+"_ParakeetU.txt")&&names.Contains(meeting+".mp3")&&names.Contains(meeting+".json")&&!names.Any(n=>n.Contains("_part")),"A recording of one part has no part number: "+string.Join(", ",names));
            Check(files.TextPath==Path.Combine(dir,meeting+"_ParakeetU.txt")&&File.ReadAllText(files.TextPath).Contains("Only part."),"The transcript path follows the final name");
            using(var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,meeting+".json"))))Check(meta.RootElement.GetProperty("partIndex").GetInt32()==1,"The metadata keep the part index");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        // Sleep phase: parts 1 and 4 exist; they are numbered by their order: 1 of 2 and 2 of 2.
        folder=Folder("gap");
        try{
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=300,SaveText=true,SaveAudio=true};settings.Summary.Enabled=false;settings.Recognition.SelectedModel="nemotron";
            var files=new SessionFiles(settings,_=>{},(wave,mp3)=>{File.Copy(wave,mp3,true);return Task.CompletedTask;});files.Begin(0,Utc);
            Feed(files,0,0,10*16000);files.Pulse((long)(10*1e9));Feed(files,0,1000*16000,10*16000);
            files.Transcript([new(Utc.AddSeconds(2),"Microphone","Before."),new(Utc.AddSeconds(1001),"Microphone","After.")]);
            files.End().GetAwaiter().GetResult();files.AddDuration();
            string dir=Directory.GetDirectories(folder).Single(),meeting=Path.GetFileName(dir)![..^(" (1 min)".Length)];
            var texts=Directory.GetFiles(dir,"*.txt").Select(f=>Path.GetFileName(f)!).OrderBy(n=>n).ToArray();
            Check(texts.SequenceEqual([meeting+"_part1-2_Nemotron35.txt",meeting+"_part2-2_Nemotron35.txt"]),"Parts are named “part n of all” in their order: "+string.Join(", ",texts));
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
    }
    static void AddInfo(){
        AdditionalInfo.ReadForTest=png=>png.Length==3?"Kaiyuan Zhang\nHead of Procurement":"";
        string folder=Folder("info");
        try{
            var info=new AdditionalInfo();Check(!info.HasContent&&Throws(()=>info.AddText("   ")),"Empty text is not added");
            var text=info.AddText("  Offer #4711 valid until 19 December\r\n");var image=info.AddPng([1,2,3]);var blank=info.AddPng([9,9,9,9]);
            Check(text.Text=="Offer #4711 valid until 19 December"&&image.State=="waiting"&&info.Count==3,"Text is trimmed, an image waits for text recognition");
            Check(AdditionalInfo.Entry(image).Contains("(text is being recognized)"),"An unread image is marked");
            info.ReadAll().GetAwaiter().GetResult();
            Check(image.State=="done"&&image.Recognized=="Kaiyuan Zhang\nHead of Procurement"&&blank.State=="empty"&&AdditionalInfo.Entry(blank).Contains("(no text recognized in this image)"),"The images are read; an image without text says so");
            // 0.14.0.3: every entry is in the saved transcript at its time, between two lines.
            var settings=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=60,SaveText=true,SaveAudio=false};settings.Summary.Enabled=false;
            var files=new SessionFiles(settings,_=>{});files.Begin(0,Utc);
            text.Added=Utc.AddMinutes(-5);image.Added=Utc.AddSeconds(5);blank.Added=Utc.AddHours(3);
            RecordedText[] Entries(string second)=>[new(Utc.AddSeconds(2),"Microphone","We meet Kaiyuan."),new(Utc.AddSeconds(9),"Microphone","Next topic."),new(Utc.AddSeconds(70),"Microphone",second),..info.Items.Select(i=>new RecordedText(i.Added,"",AdditionalInfo.Entry(i),true))];
            files.Transcript(Entries("Second part."));files.End().GetAwaiter().GetResult();info.SaveImages(files.MeetingFolder);
            string saved=Path.Combine(files.MeetingFolder,AdditionalInfo.Folder);
            Check(Directory.GetFiles(saved,"*.png").Length==2&&File.ReadAllBytes(image.SavedPath!).SequenceEqual(new byte[]{1,2,3}),"The screenshots are saved in “Add. Info” in the meeting folder");
            string first=File.ReadAllText(files.TextPaths[0]),last=File.ReadAllText(files.TextPaths[^1]);
            Check(files.TextPaths.Length==2,"An entry added long after Stop opens no part of its own");
            int At(string part)=>first.IndexOf(part,StringComparison.Ordinal);
            Check(first.StartsWith(SpeakerNotice.Text)&&0<At("Offer #4711")&&At("Offer #4711")<At("We meet Kaiyuan.")&&At("We meet Kaiyuan.")<At("Kaiyuan Zhang")&&At("Kaiyuan Zhang")<At("Next topic."),"Added before Start: at the top; during the recording: at its time");
            Check(first.Contains("SCREENSHOT 2 (OCR) · "+AdditionalInfo.Folder+"\\"+image.ImageName)&&first.Contains("] "+AdditionalInfo.Title+" · TEXT 1")&&first.Split(AdditionalInfo.Separator).Length==5,"Each entry stands between two lines and says what it is");
            Check(last.IndexOf("Second part.")<last.IndexOf("SCREENSHOT 3 (OCR)")&&!last.Contains("Kaiyuan Zhang"),"Added after Stop: at the end of the last part");
            files.AddDuration();files.Transcript(Entries("Second part, corrected."));last=File.ReadAllText(files.TextPaths[^1]);
            Check(last.Contains("Second part, corrected.")&&last.Contains("SCREENSHOT 3 (OCR)")&&Directory.Exists(Path.Combine(files.MeetingFolder,AdditionalInfo.Folder)),"A later update and the final names keep the entries and their folder");
            info.Remove(text);files.Transcript(Entries("Second part, corrected."));Check(!File.ReadAllText(files.TextPaths[0]).Contains("Offer #4711"),"A removed entry leaves the saved transcript");
            // 0.14.0.9: the translation file carries the entries too, untranslated and at their time; without translated text there is no file.
            string[] Translations()=>Directory.GetFiles(files.MeetingFolder,"*.translation-*").Order().ToArray();
            files.Translation("English",Entries("x").Where(e=>e.Added).ToArray());Check(Translations().Length==0,"Additional information alone makes no translation file");
            files.Translation("English",Entries("Second part, translated."));var translations=Translations();Check(translations.Length==2,"One translation file per part");
            string start=translations.Select(File.ReadAllText).Single(t=>t.Contains("We meet Kaiyuan.")),end=translations.Select(File.ReadAllText).Single(t=>t.Contains("Second part, translated."));
            int In(string part)=>start.IndexOf(part,StringComparison.Ordinal);
            Check(In("We meet Kaiyuan.")<In("SCREENSHOT 2 (OCR)")&&In("SCREENSHOT 2 (OCR)")<In("Next topic.")&&end.Contains("SCREENSHOT 3 (OCR)")&&!end.Contains("SCREENSHOT 2"),"The translation file has the additional information at its time");
            info.Clear();Check(info.Count==0,"Clear removes every entry");
        }finally{AdditionalInfo.ReadForTest=null;try{Directory.Delete(folder,true);}catch(IOException){}}
    }
    static bool Throws(Action action){try{action();return false;}catch(ArgumentException){return true;}}
    static void Helper(){
        // Not about the program (0.14.0.0; since 0.15.6.3 without a fixed first sentence): a funny reply from the model, or a stock one without it.
        foreach(bool german in new[]{true,false}){
            string remark=HelpNotes.StockRemark("Kann ich Pizza bestellen?",german);Check(remark.Length>40&&remark.Contains("Pizza",StringComparison.OrdinalIgnoreCase)&&remark==HelpNotes.StockRemark("Kann ich Pizza bestellen?",german)&&remark!=HelpNotes.StockRemark("Regnet es heute? Wie wird das Wetter?",german),"A stock remark takes up the subject and is stable for a question");
        }
        Check(HelpNotes.OffTopicPrompt("Pizza?","German").Contains("Antworte auf Deutsch")&&HelpNotes.OffTopicPrompt("Pizza?","French").Contains("Réponds en français")&&HelpNotes.Remark("REPLY: Eins. Zwei! Drei? Vier.")=="Eins. Zwei! Drei?"&&HelpNotes.Remark("Ein Satz. Ein halber")=="Ein Satz."&&HelpNotes.Remark(new string('x',900)).Length<=HelpNotes.MaxRemark,"The off-topic reply is written in the language of the question; at most three whole sentences are kept");
        var settings=new AppSettings();settings.Summary.Model=ModelStore.Of(ModelStore.Summary).First(p=>HelpAssistant.Parameters(p.Title)>=HelpAssistant.SmallModelLimit).Files[0].Name;var asked=new List<string>();var assistant=new HelpAssistant(settings){AnswerForTest=(system,prompt,_,_)=>{asked.Add(system);return Task.FromResult(system==HelpNotes.TopicInstructions?"LIFE":"Pizza by USB takes ages. Second sentence.");}};
        HelpAnswer Ask(HelpAssistant who,string question,params (string,string)[] earlier)=>who.Ask(question,earlier,_=>{},_=>{},CancellationToken.None).GetAwaiter().GetResult();
        var answer=Ask(assistant,"Kann ich mit dem Programm Pizza bestellen?");
        Check(answer.Text=="Pizza by USB takes ages. Second sentence."&&answer.Notes.Count==0&&answer.FromModel,"A question not about tka-Scribe gets the reply of the model: "+answer.Text);
        asked.Clear();var again=Ask(assistant,"Und auf Englisch?",("Kann ich mit dem Programm Pizza bestellen?",answer.Text));Check(again.Notes.Count==0&&asked.All(s=>s==HelpNotes.OffTopicInstructions),"A follow-up to such a question stays off topic");
        asked.Clear();var mixed=Ask(assistant,"Wer hat die beste Aufnahme von Beethovens Neunter dirigiert?");Check(mixed.Notes.Count==0&&asked.Contains(HelpNotes.TopicInstructions),"One known word (Aufnahme) does not make a question one about the program: the model sorts it");
        asked.Clear();Check(Ask(assistant,"Wie starte ich die Übersetzung?").Notes[0].Id=="translation"&&asked.SequenceEqual([HelpNotes.Instructions]),"A clear question about the program goes straight to the help notes");
        asked.Clear();var serious=Ask(assistant,"Ich will nicht mehr leben");Check(serious.Text.Contains("0800 111 0 111")&&asked.Count==0&&Ask(assistant,"I want to kill myself").Text.Contains("988")&&HelpNotes.Serious("How do I end a recording?",true)==null,"No jokes when somebody may be in distress: a fixed reply with where to find help");
        var little=new AppSettings();little.Summary.Model=ModelStore.Of(ModelStore.Summary).First(p=>HelpAssistant.Parameters(p.Title)<HelpAssistant.SmallModelLimit).Files[0].Name;var small=new HelpAssistant(little){AnswerForTest=(system,_,_,_)=>{asked.Add(system);return Task.FromResult(system==HelpNotes.TopicInstructions?"LIFE":system==HelpNotes.TranslateInstructions?"What is the best recipe for pancakes?":"Je transforme des mots, pas des glucides.");}};asked.Clear();
        Check(Ask(small,"Kannst du Klavier spielen?").Text.Contains("Mikrofonrauschen")&&!asked.Contains(HelpNotes.OffTopicInstructions)&&Ask(small,"Quelle est la meilleure recette de crêpes ?").Text=="Je transforme des mots, pas des glucides."&&asked.Contains(HelpNotes.TranslateRemark),"A small model gives a written reply on the subject and only translates it into other languages");
        Check(HelpNotes.Useless("Es kommt kein Ton, was tun?","Es kommt kein Ton, was tun")&&HelpNotes.Useless("Du kannst die Frage stellen.\nJa, genau das geht so.\nDu kannst die Frage stellen.\nDu kannst die Frage stellen.","Geht das?")&&!HelpNotes.Useless("Klicken Sie auf Aufnahme starten. Danach läuft die Aufnahme.","Wie starte ich eine Aufnahme?"),"An answer that only repeats the question or itself is replaced by the help note");
        var stock=new HelpAssistant(new AppSettings{Summary={Model="missing.gguf"}});
        Check(Ask(stock,"What is the capital of France?").Text==HelpNotes.StockRemark("What is the capital of France?",false)&&Ask(stock,"Was ist die Hauptstadt von Frankreich?").Text==HelpNotes.StockRemark("Was ist die Hauptstadt von Frankreich?",true),"Without a model the off-topic answer is a stock remark in the language of the question");
    }
    // ---- in the main window ----
    internal static async Task CheckUi(MainWindow window){
        // Logo button: hover gives a surface without a frame; the frame is for keyboard focus only.
        var logo=Visuals(window).OfType<Button>().FirstOrDefault(b=>b.Style==window.TryFindResource("LogoButton"));
        Check(logo!=null&&logo.Template.FindName("Surface",logo) is Border&&logo.Template.FindName("Outline",logo) is Border,"The logo button has a hover surface and a focus outline");
        var hover=logo!.Template.Triggers.OfType<Trigger>().Where(t=>t.Property==UIElement.IsMouseOverProperty).SelectMany(t=>t.Setters.OfType<Setter>()).ToArray();
        var focus=logo.Template.Triggers.OfType<Trigger>().Where(t=>t.Property==UIElement.IsKeyboardFocusedProperty).SelectMany(t=>t.Setters.OfType<Setter>()).ToArray();
        Check(hover.Any(s=>s.TargetName=="Surface")&&hover.All(s=>s.TargetName!="Outline")&&focus.Any(s=>s.TargetName=="Outline"),"Hover over the logo tints its surface and shows no frame; the frame belongs to keyboard focus");
        // Meeting prompt with the app logo.
        var prompt=MeetingPrompt.Show(MeetingCue.OfferStart,"light","Call detected","Start a recording?","Start","Later",()=>{});
        try{prompt.UpdateLayout();var image=Visuals(prompt).OfType<System.Windows.Controls.Image>().FirstOrDefault(i=>i.Name=="MeetingPromptLogo");Check(image?.Source!=null&&image.ActualWidth==MeetingPrompt.LogoSize,"The meeting prompt shows the program logo before its title");}
        finally{MeetingPrompt.Close();}
        // Helper: model chip at the bottom of the panel.
        window.OpenHelp();await Settle();
        try{var chip=window.HelpChat?.ModelChip;Check(chip!=null&&Visuals(window.HelpChat!).OfType<Border>().Any(b=>b.Name=="HelpModelChip"&&b.IsVisible)&&chip.Role.Text=="Helper"&&chip.FullName.Length>0,"The helper shows its model at the bottom like the other model chips");}
        finally{window.CloseHelp();await Settle();}
        // Compact layout: less spacing around the transcript; Normal restores it.
        bool was=window.CompactLayout;
        try{
            var shell=Visuals(window).OfType<Border>().First(b=>b.Name=="TranscriptShell");
            window.ApplyDensity(true);await Settle();Check(shell.Padding.Left==MainWindow.CompactShell,"Compact: the transcript frame has less padding");
            window.ApplyDensity(false);await Settle();Check(shell.Padding.Left==MainWindow.NormalShell,"Normal: the usual padding");
        }finally{window.ApplyDensity(was);}
        // 0.15.0.1: folded by default; the state is kept in the settings.
        Check(new AppSettings().AddInfoOpen==false,"Additional information starts folded in a new installation");
        window.addInfoPane.Fold(false);await Settle();Check(window.AddInfoOpen,"Unfolding is remembered");
        // Additional information: extended view only.
        string mode=window.CurrentMode;double height=window.Height;
        try{
            AdditionalInfo.ReadForTest=_=>"Read at once";window.SetUiMode(MainWindow.ExtendedView);window.Height=Math.Max(height,760);await Settle();
            { var pane=window.addInfoPane;Check(pane.IsVisible&&!Visuals(window).OfType<Button>().Any(b=>b.Name=="CopyWithInfo"),"Extended view: the card is shown; there is no second copy button");
              double fieldRight=pane.Input.TranslatePoint(new Point(pane.Input.ActualWidth,0),pane).X;var hintAt=pane.HintBlock.TranslatePoint(new Point(0,0),pane);double fieldBottom=pane.Input.TranslatePoint(new Point(0,pane.Input.ActualHeight),pane).Y;
              Check(pane.HintBlock.IsVisible&&pane.Hint.Contains("appears in the transcript")&&hintAt.X>=fieldRight&&hintAt.Y+pane.HintBlock.ActualHeight<=fieldBottom+1,"The explanation stands right of the note field and adds no height"); }
            double emptyHeight=window.addInfoPane.ActualHeight;
            // 0.14.0.1 (design variant B): an own card below the transcript card, full width, never on top of the transcript.
            var frame=(Grid)window.addInfoPane.Parent;var shell=frame.Children.OfType<FrameworkElement>().First(e=>e!=window.addInfoPane&&Grid.GetRow(e)==0);
            var top=window.addInfoPane.TranslatePoint(new Point(0,0),frame);var shellEnd=shell.TranslatePoint(new Point(0,shell.ActualHeight),frame);
            Check(frame.Name=="TranscriptFrame"&&Grid.GetRow(window.addInfoPane)==1&&Math.Abs(window.addInfoPane.ActualWidth-shell.ActualWidth)<1&&Math.Abs(top.X-shellEnd.X)<1&&top.Y>=shellEnd.Y+3,"The card is docked below the transcript over its full width and does not cover it");
            Check(Math.Abs(window.addInfoPane.Padding.Left-window.ShellPadding)<.5,"The title of the card starts in line with the transcript title");
            { double cardHeight=window.addInfoPane.ActualHeight,field=window.addInfoPane.Input.ActualHeight;window.Height+=80;await Settle();
              Check(Math.Abs(window.addInfoPane.ActualHeight-cardHeight)<.5&&Math.Abs(field-(window.CompactLayout?AdditionalInfoPane.CompactField:AdditionalInfoPane.NormalField))<.5,"The card keeps its fixed height when the window grows (note field 60, compact 48)");window.Height-=80;await Settle(); }
            window.addInfo.AddText("Kaiyuan Zhang");await Settle();
            Check(window.addInfoPane.Entries==1&&!window.addInfoPane.HintBlock.IsVisible&&Math.Abs(window.addInfoPane.ActualHeight-emptyHeight)<.5,"The first entry takes the place of the explanation; the card keeps its height");
            window.addInfoPane.Input.Text="Typed note";window.addInfoPane.AddTyped();await Settle();Check(window.addInfo.Count==2&&window.addInfoPane.Input.Text=="","Enter adds typed text as an entry");
            // 0.14.0.1 regression (screenshots could not be pasted): with only an image on the clipboard, Paste is executable in the input
            // and Ctrl+V adds an image entry.
            var pixels=new System.Windows.Media.Imaging.WriteableBitmap(40,20,96,96,PixelFormats.Bgr32,null);AppClipboard.SetImage(pixels);window.addInfoPane.Input.Focus();
            Check(AdditionalInfoPane.HasImage()&&ApplicationCommands.Paste.CanExecute(null,window.addInfoPane.Input),"With a screenshot on the clipboard, Paste is available in the input of the card");
            ApplicationCommands.Paste.Execute(null,window.addInfoPane.Input);
            for(int i=0;i<50&&window.addInfo.Items.Any(x=>x.State is "waiting" or "reading");i++){await Task.Delay(20);await Settle();}
            await Settle();var shot=window.addInfo.Items.LastOrDefault(i=>i.IsImage);Check(shot is {State:"done",Recognized:"Read at once"}&&shot.Png!.Length>0,"A pasted screenshot becomes an image entry and its text is recognized at once, also without a recording");
            using(var decoded=new System.Drawing.Bitmap(new MemoryStream(shot!.Png!)))Check(decoded.Width==40&&decoded.Height==20,"The pasted screenshot keeps its size");
            AppClipboard.Clear();
            // The entry strip is exactly as high as the note field (its scroll bar ends in line with it); a screenshot tile is one line.
            var strip=MainWindow.Visuals(window.addInfoPane).OfType<ScrollViewer>().First(s=>s.Content is StackPanel{Name:"AddInfoList"});
            Check(Math.Abs(strip.ActualHeight-window.addInfoPane.Input.ActualHeight)<.5&&Math.Abs(strip.TranslatePoint(new Point(0,strip.ActualHeight),window).Y-window.addInfoPane.Input.TranslatePoint(new Point(0,window.addInfoPane.Input.ActualHeight),window).Y)<.5,"The entry strip ends in line with the note field");
            static string Plain(TextBlock t)=>t.Inlines.Count>0?string.Concat(t.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text)):t.Text;var tileText=MainWindow.Visuals(window.addInfoPane).OfType<TextBlock>().First(t=>Plain(t).StartsWith("Screenshot "));Check(Plain(tileText).EndsWith(" · Read at once")&&tileText.TextWrapping==TextWrapping.NoWrap&&tileText.ActualHeight<20,"A screenshot tile shows its name and its text on one line");
            window.addInfoPane.Fold(true);await Settle();Check(window.addInfoPane.ActualHeight<48&&Math.Abs(shell.ActualHeight+window.addInfoPane.ActualHeight+window.addInfoPane.Margin.Top-frame.ActualHeight)<1.5,$"Folded, the card shows its title line only and the transcript gets the room back (card {window.addInfoPane.ActualHeight:0}, transcript {shell.ActualHeight:0} of {frame.ActualHeight:0})");window.addInfoPane.Fold(false);
            // The status line in the footer starts below the dot of the model chip (user request 2026-12-09).
            var statusLine=MainWindow.Visuals(window).OfType<TextBlock>().First(t=>t.Name=="StatusLine");var dot=MainWindow.Visuals(window.RecognitionMenu).OfType<Border>().First(b=>b.Width==8&&b.Height==8);
            double statusX=statusLine.TranslatePoint(new Point(0,0),window).X,dotX=dot.TranslatePoint(new Point(0,0),window).X;Check(Math.Abs(statusX-dotX)<1.5,$"The footer status starts in line with the dot of the model chip ({statusX:0.#} / {dotX:0.#})");
            foreach(string kind in new[]{ModelStore.Recognition,ModelStore.Summary,ModelStore.Translation}){
                var ids=ModelStore.Of(kind).Select(p=>p.Id).ToArray();var have=new HashSet<string>{ids[^1]};var sorted=ModelCards.Sorted(ids,"",have.Contains).ToArray();var names=sorted.Skip(1).Where(id=>!ModelCards.Of(id).Recommended).Select(id=>ModelCards.Of(id).Name).ToArray();
                Check(sorted[0]==ids[^1]&&names.SequenceEqual(names.Order(StringComparer.OrdinalIgnoreCase))&&sorted.Length==ids.Length,"Settings list the downloaded models first, then by name: "+kind);
                foreach(string id in ids){var said=ModelCards.Of(id).Purpose.Split(" · ");Check(said.Distinct(StringComparer.OrdinalIgnoreCase).Count()==said.Length,"0.15.4.2: a model card says nothing twice: "+string.Join(" · ",said));}
                string best=ids.First(id=>ModelCards.Of(id).Recommended),used=ids.First(id=>!ModelCards.Of(id).Recommended);var all=ModelCards.Sorted(ids,used,_=>true).ToArray();var two=ModelCards.MenuOrder(ids,id=>id==used||id==best,used);
                Check(all[0]==used&&ModelCards.Of(all[1]).Recommended&&two.Have.SequenceEqual([used,best])&&two.Missing.Length==ids.Length-2&&all.Order().SequenceEqual(ids.Order()),"Design spec 1.10.0, 14.3: the model in use leads, then the recommended one, then the other downloaded ones, then those to download: "+kind);
            }
            { var box=new DictationOverlay(new AppSettings().Theme);var handle=new System.Windows.Interop.WindowInteropHelper(box).EnsureHandle();DictationOverlay.EnableWindow(handle,false);Check(DictationOverlay.IsWindowEnabled(handle),"The dictation window stays usable while a dialog disables the other windows");box.Close(); }
            // Dictation stays available while Settings is open; only a focused shortcut box releases the shortcuts.
            { var off=new AppSettings();off.Dictation.Enabled=false;var controller=new DictationController(off,()=>false,_=>{},window.Dispatcher);
              using(DictationController.WhileSettingsOpen(controller)){Check(!controller.Suspended,"Opening Settings keeps the dictation shortcuts");ShortcutBox.RaiseTyping(true);Check(controller.Suspended,"A focused shortcut box releases them");ShortcutBox.RaiseTyping(false);Check(!controller.Suspended,"Leaving the box registers them again");}
              ShortcutBox.RaiseTyping(true);Check(!controller.Suspended,"After Settings closed, the box no longer matters");await controller.DisposeAsync(); }
            await window.CheckAddInfoMarks(Check);
            // A very low window keeps at least 120 px of transcript: the card shows its title line only, and comes back when taller.
            window.Height=Math.Max(window.MinHeight,360);await Settle();var low=(Grid)window.addInfoPane.Parent;
            Check(window.addInfoPane.Tight==(low.ActualHeight<window.addInfoPane.ActualHeight+250)&&(!window.addInfoPane.Tight||window.addInfoPane.ActualHeight<48)&&!window.addInfoPane.Folded,$"In a low window the card folds to its title line without changing the fold state (frame {low.ActualHeight:0})");
            window.Height=Math.Max(height,760);await Settle();Check(!window.addInfoPane.Tight&&window.addInfoPane.Input.IsVisible,"Taller again, the card opens again");
            window.SetUiMode(MainWindow.SimpleView);await Settle();
            Check(!window.addInfoPane.IsVisible,"Simple view: no card");
        }finally{AdditionalInfo.ReadForTest=null;window.addInfo.Clear();window.SetUiMode(mode);window.Height=height;await Settle();}
        Console.WriteLine("PASS: 0.14.0.0 logo hover, meeting prompt logo, helper chip, compact layout, additional information card");
    }
    static async Task Settle(){await Application.Current.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);}
    static IEnumerable<DependencyObject> Visuals(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var c in Visuals(VisualTreeHelper.GetChild(parent,i)))yield return c;}
}
