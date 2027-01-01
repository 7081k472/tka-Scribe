using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace TkaScribe;

// 0.12.6: Scribe Helper (help notes, search, prompt, chat window, the pixel figure).
internal static class HelpTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        var notes=HelpNotes.All;
        Check(notes.Count>=40&&notes.Select(n=>n.Id).Distinct().Count()==notes.Count&&notes.All(n=>n.Answer.Length>40&&n.Questions.Length>=2&&n.Title.Length>0),"The help notes are complete: at least 40 notes, unique ids, each with questions and an answer");
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.Manual.index.html")!){using var reader=new StreamReader(stream);string manual=reader.ReadToEnd();var missing=notes.Where(n=>!manual.Contains("id=\""+n.See+"\"")).Select(n=>n.Id+"→"+n.See).ToArray();Check(missing.Length==0,"Every help note points to a section of the manual: "+string.Join(", ",missing));}
        Check(!notes.Any(n=>n.Answer.Contains("Start Transcription")||n.Answer.Contains("Summary & Interpretation")||n.Answer.Contains("Description und Manual")),"The help notes use the current terms");
        foreach(var (question,id) in new[]{("Wie starte ich die Übersetzung?","translation"),("How can I translate the transcript?","translation"),("How do I dictate?","dictation"),("Wie mache ich aus dem Diktat eine E-Mail?","dictation-prompt"),
            ("Where are my recordings saved?","files"),("Wie lösche ich das Transkript?","clear"),("Welches Modell für Deutsch?","models-recognition"),("Wie benenne ich einen Sprecher?","speaker-names"),("Das Diktatfenster kommt verzögert","dictation-fast"),("Wie nehme ich den Bildschirm auf?","screens"),("Zwei Sprecher zusammenführen","speaker-merge"),("Wie durchsuche ich alle Besprechungen?","search-meetings"),("How do I search all my meetings?","search-meetings"),("The same person was saved twice with a headset","speaker-merge")}){
            var found=HelpNotes.Find(question);Check(found.Count>0&&found[0].Id==id,$"“{question}” finds the note {id} first (found: {string.Join(", ",found.Select(n=>n.Id))})");
        }
        Check(HelpNotes.Find("xyzzy qwrtz").Count==0&&HelpNotes.Find("   ").Count==0&&HelpNotes.Find("Übersetzung").Count<=3&&HelpNotes.Find("Kann ich mit dem Programm Pizza bestellen?",out double pizza).Count<=3&&pizza<HelpAssistant.LeastFit&&HelpNotes.Find("Wie starte ich die Übersetzung?",out double clear).Count>0&&clear>=HelpAssistant.SureFit,"A question without known words finds nothing, one that is not about the program fits too little to count, a clear one fits well; at most three notes are used");
        Check(HelpNotes.Match("übersetzung","übersetze")&&HelpNotes.Match("aufnahmen","aufnahme")&&HelpNotes.Match("dictate","dictation")&&!HelpNotes.Match("ab","abc")&&!HelpNotes.Match("model","mode"),"Word stems match by a shared beginning, short words only exactly");
        var prompt=HelpNotes.Prompt("Und auf Deutsch?",HelpNotes.Find("translation"),[("How do I translate?","Click the translation symbol.")]);
        Check(HelpNotes.Language("Wie starte ich die Übersetzung?")=="German"&&HelpNotes.Language("Where are my recordings saved?")=="English"&&HelpNotes.FollowUp("Und auf Deutsch?")&&!HelpNotes.FollowUp("Where are my recordings saved?"),"The language of a question and follow-ups are recognised");
        Check(prompt.StartsWith("HELP NOTES:")&&prompt.Contains("EARLIER IN THIS CHAT:")&&prompt.Contains("QUESTION:\nUnd auf Deutsch?")&&prompt.EndsWith("Antworte auf Deutsch, in ganzen Sätzen. Behalte die englischen Namen von Schaltflächen, Menüs und Einstellungen bei.")&&HelpNotes.Plain([],"Wo ist die Pizza?").StartsWith("Ich helfe")&&HelpNotes.Prompt("Où sont mes fichiers ?",[],[]).EndsWith("Réponds en français. Write the whole answer in French.")&&HelpNotes.Instructions.Contains("language of the question")&&HelpNotes.Instructions.Contains("Add nothing that is not written in the notes"),"The prompt holds the notes, the last answers and the question; the model answers in the language of the question and only from the notes");
        // 0.15.6.3 (user request 2026-12-31): the answer is always in the language of the question.
        foreach(var (question,name) in new[]{("Wie starte ich die Übersetzung?","German"),("Sprecher zusammenführen","German"),("Was kostet das?","German"),("Transkript löschen","German"),("kann man das ausdrucken","German"),("How do I use the glossary?","English"),("What was recorded in the last meeting?","English"),("Can the man in the video die?","English"),("Can I dictate in German?","English"),("shortcut for dictation","English"),("delete a recording","English"),("Kann ich auf Englisch diktieren?","German"),("Comment traduire la transcription ?","French"),("Où sont mes enregistrements ?","French"),("¿Cómo puedo traducir el texto?","Spanish"),("Donde estan mis grabaciones","Spanish"),("Come posso tradurre la trascrizione?","Italian"),("Como posso traduzir a transcrição?","Portuguese"),("Hoe start ik een opname?","Dutch"),("Jak rozpocząć nagrywanie?","Polish"),("Как начать запись?","Russian"),("録音を開始するには？","Japanese"),("und auf Deutsch?","German"),("In English please","English"),("Réponds en allemand : où est le manuel ?","German")}){
            string found=HelpNotes.Language(question);Check(found==name,$"0.15.6.3: “{question}” is {name} (found: {found})");
        }
        Check(HelpNotes.Language("Pizza?","French")=="French"&&HelpNotes.Language("Pizza?")=="English","0.15.6.3: without a sign of its language a question counts as the one before, then as the program language");
        Check(notes.Where(n=>n.Set!=null).Select(n=>n.Set!).Distinct().SelectMany(p=>HelpSettings.Facts(new AppSettings(),p)).All(HelpSettings.HasGerman)&&HelpSettings.German("Level adjustment: on")=="Pegelanpassung: an","0.15.6.3: every current setting has a German name");
        {var found=HelpNotes.Find("Wie lang ist ein Aufnahmeteil?");string german=HelpNotes.Plain(HelpNotes.Find("How long is one recording part?"),"Wie lang ist eine Aufnahme?",new AppSettings()),english=HelpNotes.Plain(HelpNotes.Find("How long is one recording part?"),"How long is one recording part?",new AppSettings());
         Check(german.Contains("Auf diesem PC eingestellt:")&&!german.Contains("Set on this PC")&&english.Contains("Set on this PC now:"),"0.15.6.3: without a model the note is shown in the language of the question");}
        Check(HelpNotes.Clean("**Start recording** first\n## Steps")=="Start recording first\nSteps"&&HelpNotes.Plain([]).Contains("manual"),"Markdown is removed from answers; without a note the manual is suggested");
        // 0.12.8.3 (user request 2026-12-04): settings questions, current values from the configuration file, Go to setting, small models.
        Check(notes.Count>=60&&notes.Where(n=>n.Set!=null).All(n=>HelpSettings.Page(n.Set!)>=0)&&notes.Count(n=>n.Set!=null)>=35,"0.12.8.3: the extended help notes name valid settings pages");
        var configured=new AppSettings();configured.Dictation.PasteShortcut="Ctrl+Alt+D";configured.Screenshots.IntervalSeconds=30;configured.RecordingSegmentSeconds=600;
        Check(notes.Where(n=>n.Set!=null).Select(n=>n.Set!).Distinct().All(p=>HelpSettings.Facts(configured,p).Count>0),"0.12.8.3: every settings page a note names has current values");
        foreach(var (question,id) in new[]{("Wie oft wird ein Screenshot gemacht?","screen-interval"),("Can I change the screenshot interval?","screen-interval"),("How long is one recording part?","recording-parts"),("Muss ich die Tasten halten?","dictation-mode"),("Wie lange bleibt das Modell geladen?","keep-ready"),("Wo sind die Einstellungen?","settings-overview")}){
            var found=HelpNotes.Find(question);Check(found.Count>0&&found[0].Id==id,$"0.12.8.3: “{question}” finds the note {id} first (found: {string.Join(", ",found.Select(n=>n.Id))})");
        }
        var shots=HelpNotes.Find("Wie oft wird ein Screenshot gemacht?");var shotPrompt=HelpNotes.Prompt("Wie oft wird ein Screenshot gemacht?",shots,[],configured);
        Check(shotPrompt.Contains("CURRENT SETTINGS:\nSettings › Screens:")&&shotPrompt.Contains("every: 30 seconds")&&HelpNotes.Instructions.Contains("CURRENT SETTINGS")&&new HelpAnswer("",shots,true).Setting=="Screens","0.12.8.3: the prompt holds what is set now on the page of the question");
        var plainShortcut=HelpNotes.Plain(HelpNotes.Find("How do I change the shortcut?"),"How do I change the shortcut?",configured);var plainParts=HelpNotes.Plain(HelpNotes.Find("How long is one recording part?"),"",configured);
        Check(plainShortcut.Contains("Set on this PC now:")&&plainShortcut.Contains("Ctrl+Alt+D")&&plainParts.Contains("every: 10 minutes"),"0.12.8.3: without a model the answer adds the current values");
        Check(SettingsWindow.PagePath(HelpSettings.Page("Screens"))=="Settings › Screens"&&SettingsWindow.PagePath(HelpSettings.Page("Summary"))=="Settings › Models › Summary"&&SettingsWindow.PagePath(HelpSettings.Page("Prompts"))=="Settings › Prompts & Style","0.12.8.3: Go to setting names the page as the settings list shows it");
        Check(HelpAssistant.Parameters("Qwen3.5 2B · Q4_K_M")==2&&HelpAssistant.Parameters("Qwen3.5 4B · Q4_K_M")==4&&HelpAssistant.Parameters("Qwen3.5 9B · Q4_K_M")==9&&HelpAssistant.Parameters("Qwen3.6 35B-A3B · IQ4_XS")==35&&HelpAssistant.Parameters("Ternary Bonsai 2.5 27B · Q2_0")==27
            &&ModelStore.Of(ModelStore.Summary).Count(p=>HelpAssistant.Parameters(p.Title)<HelpAssistant.SmallModelLimit)==2,"0.12.8.3: the parameter count is read from the model name; 2B and 4B count as small");
        Console.WriteLine("PASS: Scribe Helper notes, search in German and English, prompt and plain answers, settings values and Go to setting");
    }
    // --ui-preview … --mascot: the walking figure at chosen moments, four times enlarged: the speech bubble and the special tricks (design review).
    internal static Window MascotSheet(string theme){
        var window=new Window{Width=1340,Height=1000,Background=System.Windows.Media.Brushes.White};AppTheme.Apply(window,theme);window.SetResourceReference(Window.BackgroundProperty,"Bg");
        var panel=new WrapPanel{Margin=new Thickness(12)};
        void Add(string label,TimeSpan at){var bot=new HelperBot(animate:false){TestClock=()=>at};var stack=new StackPanel{Margin=new Thickness(8)};
            var box=new Border{Child=bot,LayoutTransform=new System.Windows.Media.ScaleTransform(3,3),BorderThickness=new Thickness(.34)};box.SetResourceReference(Border.BorderBrushProperty,"Line");stack.Children.Add(box);
            var text=new TextBlock{Text=label,FontSize=12,Margin=new Thickness(0,4,0,0)};text.SetResourceReference(TextBlock.ForegroundProperty,"Ink");stack.Children.Add(text);panel.Children.Add(stack);}
        Add("? bubble, right",TimeSpan.FromSeconds(36.4));Add("? bubble, left",HelperBot.Leg+TimeSpan.FromSeconds(36.4));
        foreach(var (trick,moments) in new[]{(HelperBot.Trick.Rain,new[]{1000,2500,4200}),(HelperBot.Trick.Beam,new[]{600,2400,3300,5000}),(HelperBot.Trick.Rope,new[]{300,1500,3300}),(HelperBot.Trick.Fly,new[]{800,1600,2650}),(HelperBot.Trick.Plant,new[]{1000,3000,4500}),(HelperBot.Trick.Plane,new[]{1300,2500,3500}),(HelperBot.Trick.Guitar,new[]{1000,2000,3800})}){
            long leg=Enumerable.Range(0,200).First(n=>HelperBot.TrickOf(n).Trick==trick);var start=HelperBot.Leg*leg+TimeSpan.FromMilliseconds(HelperBot.TrickOf(leg).Start);
            foreach(int ms in moments)Add($"{trick} {ms} ms",start+TimeSpan.FromMilliseconds(ms));}
        window.Content=panel;return window;
    }
    // --ui-preview … --help-chat: the main window with the chat panel open above the figure and a sample question for the manual
    // (the answer is a shortened help note, not model output).
    internal static Window Preview(string theme,AppSettings settings){
        var window=new MainWindow(true,theme);
        window.Loaded+=(_,_)=>window.Dispatcher.BeginInvoke(new Action(()=>{window.OpenHelp();window.HelpChat!.PreviewConversation("How do I start the translation?","Click the translation symbol (a character and an A) above the transcript. The transcript gets two columns: the original on the left, the translation on the right. Choose the output language beside the symbol; click the symbol again to close the column.");}),System.Windows.Threading.DispatcherPriority.Loaded);
        return window;
    }
    // --help-eval "question" ... or @file (one question per line; + in front continues the conversation): answers with the real summary model
    // (manual check of answer quality and time; not part of --test). --german: German program, --fit: only language and notes.
    internal static int Eval(string[] arguments){
        if(arguments.Contains("--german")){ProgramLanguage.LanguageOverride=Localization.German;ProgramLanguage.Set(null);}
        var questions=arguments.Where(a=>!a.StartsWith("--")).SelectMany(a=>a.StartsWith('@')?File.ReadAllLines(a[1..]).Where(l=>l.Trim().Length>0):["+"+a]).ToArray();
        var settings=AppSettings.Load();if(arguments.FirstOrDefault(a=>a.StartsWith("--model=")) is {} chosen)settings.Summary.Model=chosen[8..];Console.WriteLine($"model: {settings.Summary.Model}");var assistant=new HelpAssistant(settings);var earlier=new List<(string,string)>();
        try{
            foreach(string line in questions){
                string question=line.TrimStart('+').Trim();if(!line.StartsWith('+'))earlier.Clear();var found=HelpNotes.Find(question,out double fit);string head=$"Q: {question}\n   {HelpNotes.Language(question)} · fit {fit:0.00} · found {string.Join(", ",found.Select(n=>n.Id))}";
                if(arguments.Contains("--fit")){Console.WriteLine(head);continue;}
                var watch=System.Diagnostics.Stopwatch.StartNew();double first=-1;
                var answer=assistant.Ask(question,earlier,_=>{if(first<0)first=watch.Elapsed.TotalSeconds;},_=>{},CancellationToken.None).GetAwaiter().GetResult();earlier.Add((question,answer.Text));
                Console.WriteLine($"{head}\n   notes: {string.Join(", ",answer.Notes.Select(n=>n.Id))} · model: {answer.FromModel} · first text {first:0.0} s · done {watch.Elapsed.TotalSeconds:0.0} s\nA: {answer.Text}\n");
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{assistant.DisposeAsync().AsTask().GetAwaiter().GetResult();}
    }
    // In the running main window: the figure in the status row, the chat with a stand-in model, follow-up questions, stop and closing.
    internal static async Task CheckUi(MainWindow window){
        static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        static IEnumerable<DependencyObject> Tree(DependencyObject root){yield return root;int n=System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);for(int i=0;i<n;i++)foreach(var c in Tree(System.Windows.Media.VisualTreeHelper.GetChild(root,i)))yield return c;}
        window.Width=1180; // wide enough for the panel to end in line with the figure
        await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
        var button=Tree(window).OfType<Button>().Single(b=>b.Name=="ScribeHelper");var anchor=window.HelperAnchor!;
        // 0.12.8 (user decision 2026-12-04): the clock is gone; the figure is a third larger (4 px per pixel) and walks above the version.
        Require(!Tree(window).OfType<TextBlock>().Any(t=>t.IsVisible&&System.Text.RegularExpressions.Regex.IsMatch(t.Text??"",@"^\d\d:\d\d:\d\d$")),"0.12.8: the footer shows no clock");
        var b=button.TranslatePoint(new Point(),window);var c=anchor.TranslatePoint(new Point(),window);var chip=window.RecognitionMenu.TranslatePoint(new Point(),window);var bot=(HelperBot)button.Content;
        window.AlignHelper();window.UpdateLayout();b=button.TranslatePoint(new Point(),window);
        Require(button.IsVisible&&button.ActualHeight<=40&&Math.Abs(bot.ActualWidth-HelperBot.StageWidth)<.5&&Math.Abs(bot.ActualHeight-HelperBot.StageHeight)<.5&&HelperBot.FigureWidth==20&&HelperBot.FigureHeight==20&&HelperBot.StageHeight<30&&HelperBot.StageWidth==102&&HelperBot.LineWidth==68&&HelperBot.Range==46&&b.Y+button.ActualHeight<=c.Y+1,$"0.12.8.4: the pixel robot (20 × 20 px) walks 46 px on a 68 px line; the small top bubble leaves the box at 102 px ({button.ActualWidth:0}×{button.ActualHeight:0})");
        // 0.12.8.6 (user request 2026-12-04): the bubble is 7 × 9 pixels with an empty row above and below the "?".
        Require(HelperBot.Bubble.Count==9&&HelperBot.Bubble.All(r=>r.Length==HelperBot.BubbleSize)&&HelperBot.Bubble[1]=="#.....#"&&HelperBot.Bubble[7]=="#.....#"&&HelperBot.Bubble.Count*HelperBot.BubblePixel<=HelperBot.StageHeight,"0.12.8.6: the ? bubble has an empty row above and below the question mark and still fits the box");
        // 0.12.9.8 (user decision 2026-12-07, H1): the figure walks on the bottom line of the transcript frame, near its right end, without a line of its own.
        // 0.12.9.17 (user request 2026-12-08): it walks in the header beside the logo, its feet on the header line (HeaderDivider).
        {var divider=Tree(window).OfType<Border>().Single(x=>x.Name=="HeaderDivider");var header=Tree(window).OfType<Border>().Single(x=>x.Name=="AppHeader");double Feet()=>bot.TranslatePoint(new Point(0,HelperBot.StageHeight-1),window).Y;double Line()=>divider.TranslatePoint(new Point(0,0),window).Y;
         Require(header.IsAncestorOf(button)&&!bot.ShowLine&&Math.Abs(Feet()-Line())<1,$"0.12.9.17: the figure stands on the header line beside the logo (feet {Feet():0}, line {Line():0})");
         window.ToggleSummary(true,false);await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);window.UpdateLayout();bool onLine=Math.Abs(Feet()-Line())<1;window.ToggleSummary(false,false);
         Require(onLine,"0.12.9.17: with the summary column open the figure stays on the header line");}
        // 0.12.8.1 (user decision 2026-12-04, "Mini-Robo 2c"): one colour, dark-grey speech bubble, 30 s still, then one slow walk with the bubble.
        Require(bot.FigureBrush is System.Windows.Media.SolidColorBrush figure&&figure.Color==((System.Windows.Media.SolidColorBrush)window.FindResource("Navy")).Color&&bot.BubbleBrush is System.Windows.Media.SolidColorBrush bubble&&bubble.Color==((System.Windows.Media.SolidColorBrush)window.FindResource("Ink")).Color,"0.12.9.8: the figure is drawn in the scheme solid colour (logo, Start) only, the speech bubble in the text colour (near-black / dark grey)");
        var timeline=new HelperBot();
        Require(Enumerable.Range(0,30).All(s=>timeline.PoseAt(TimeSpan.FromSeconds(s)) is {Walking:false,Asking:false,X:0}),"0.12.8.1: it stands still for the first 30 s");
        var walk=timeline.PoseAt(TimeSpan.FromSeconds(31.5));Require(walk.Walking&&walk.X>0&&walk.X<HelperBot.Range&&walk.Side==1,"0.12.8.1: then it walks slowly to the other end of its line");
        Require(Enumerable.Range(0,12).Select(i=>timeline.PoseAt(TimeSpan.FromSeconds(30)+TimeSpan.FromMilliseconds(i*250+10))).Count(p=>p.Step is 1 or 3)>=4,"0.12.8.1: it lifts its feet in turn while it walks");
        var ask=timeline.PoseAt(TimeSpan.FromSeconds(36.4));Require(ask.Asking&&ask.Side==1&&ask.X==HelperBot.Range&&timeline.Pixels(ask with{Wave=1}).Contains((8,6)),"0.12.8.1: there the ? speech bubble appears on that side and it raises the arm towards it");
        Require(Enumerable.Range(0,7).Select(i=>timeline.PoseAt(TimeSpan.FromSeconds(35.5)+TimeSpan.FromMilliseconds(i*300)).Wave).Distinct().Count()==2,"0.12.8.1: it waves while the bubble is shown");
        var still=timeline.PoseAt(TimeSpan.FromSeconds(65));Require(!still.Walking&&!still.Asking&&still.X==HelperBot.Range,"0.12.8.1: then it stands still for 30 s again");
        var back=timeline.PoseAt(HelperBot.Leg+TimeSpan.FromSeconds(31.5));Require(back.Walking&&back.Side==-1&&back.X<HelperBot.Range,"0.12.8.1: the next time it walks back");
        int blinks=Enumerable.Range(0,3600).Count(i=>timeline.PoseAt(TimeSpan.FromMilliseconds(i*10)).Lid>0);var open=timeline.Pixels(timeline.PoseAt(TimeSpan.Zero) with{Lid=0});var shut=timeline.Pixels(timeline.PoseAt(TimeSpan.Zero) with{Lid=1});
        Require(blinks>0&&blinks<300&&!open.Contains((2,3))&&shut.Contains((2,3))&&!shut.Contains((2,4)),$"0.12.8.1: it blinks now and then, the closed eye leaves a slit ({blinks} of 3600 samples)");
        var small=new HelperBot(compact:true);Require(small.Width==30&&small.Height==30&&!small.PoseAt(TimeSpan.FromSeconds(32)).Walking,"0.12.8.1: in the head of the help panel the figure only blinks");
        // 0.12.8.2 (user request 2026-12-04): five extra tricks while it stands still, rare (about one rest in six, never the first) and at uneven moments.
        {var legs=Enumerable.Range(0,600).Select(n=>(Leg:n,Plan:HelperBot.TrickOf(n))).Where(x=>x.Plan.Trick!=HelperBot.Trick.None).ToList();var normal=legs.Where(x=>!HelperBot.Specials.Contains(x.Plan.Trick)).ToList();var gaps=normal.Zip(normal.Skip(1),(a,c)=>c.Leg-a.Leg).ToList();
         Require(HelperBot.TrickOf(0).Trick==HelperBot.Trick.None&&legs.Count>=200&&legs.Count<=340&&gaps.Distinct().Count()>3&&gaps.Min()>=1&&legs.Select(x=>x.Plan.Trick).Distinct().Count()==16&&legs.Select(x=>x.Plan.Start).Distinct().Count()>10,$"0.12.8.2: the tricks come rarely and irregularly ({legs.Count} of 600 rests)");
         // 0.12.8.4 (user choice 2026-12-04): the special tricks come in turn; 0.12.8.8 (user request 2026-12-04): eleven of them, every 3rd rest (about every 2 minutes).
         var specials=legs.Where(x=>HelperBot.Specials.Contains(x.Plan.Trick)).ToList();
         Require(HelperBot.SpecialEvery==3&&HelperBot.Leg.TotalSeconds*HelperBot.SpecialEvery is >100 and <140&&specials.Count==200&&specials.All(x=>x.Leg%HelperBot.SpecialEvery==2)&&specials.Take(11).Select(x=>x.Plan.Trick).Distinct().Count()==11&&specials.All(x=>x.Plan.Start+HelperBot.Length(x.Plan.Trick)<HelperBot.Rest.TotalMilliseconds),$"0.12.8.8: the eleven special tricks come every {HelperBot.SpecialEvery}rd rest (about every 2 minutes), in turn, and end inside the rest");
         foreach(var trick in Enum.GetValues<HelperBot.Trick>().Skip(1)){var (n,plan)=legs.First(x=>x.Plan.Trick==trick);var at=HelperBot.Leg*n+TimeSpan.FromMilliseconds(plan.Start);
            var poses=Enumerable.Range(0,40).Select(i=>timeline.PoseAt(at+TimeSpan.FromMilliseconds(i*100))).ToList();var plain=timeline.Pixels(timeline.PoseAt(at-TimeSpan.FromMilliseconds(500)) with{Lid=0});
            Require(poses.All(p=>!p.Walking&&!p.Asking)&&poses.Count(p=>p.Trick==trick)>=20&&timeline.PoseAt(at-TimeSpan.FromMilliseconds(1)).Trick==HelperBot.Trick.None,$"0.12.8.2: {trick} plays while it stands still, then ends");
            bool shows=trick switch{HelperBot.Trick.Hop=>poses.Any(p=>p.Lift>=3&&timeline.Pixels(p).Contains((1,6))),HelperBot.Trick.LookAround=>poses.Any(p=>!timeline.Pixels(p).SetEquals(plain)&&p.Frame!=0),HelperBot.Trick.Antenna=>poses.Any(p=>timeline.Pixels(p).Contains((3,0)))&&poses.Any(p=>timeline.Pixels(p).Contains((6,0))),HelperBot.Trick.Doze=>poses.Where(p=>p.Trick==trick).All(p=>p.Lid==2&&timeline.Pixels(p).Contains((2,4))),
                HelperBot.Trick.Stumble=>poses.Any(p=>p.Turn!=0&&p.Lid>0&&!timeline.Pixels(p).SetEquals(timeline.Pixels(p with{Turn=0})))&&poses.Any(p=>p.Frame>=4&&p.Turn==0),
                HelperBot.Trick.Idea=>poses.Any(p=>p.Frame==2&&p.Lift>0)&&poses.Any(p=>p.Frame==2&&timeline.Pixels(p).Contains(p.X<HelperBot.Range/2?(1,6):(8,6))),
                HelperBot.Trick.Note=>poses.Any(p=>p.Frame==1)&&poses.Any(p=>p.Frame==0&&p.At>3000),
                HelperBot.Trick.Ball=>poses.Any(p=>p.Step!=0)&&poses.Any(p=>p.Frame==1&&timeline.Pixels(p).Contains((1,6))&&timeline.Pixels(p).Contains((8,6))),
                HelperBot.Trick.Rain=>poses.Any(p=>p.Frame==1&&!timeline.Pixels(p).SetEquals(timeline.Pixels(p with{Frame=0}))),
                HelperBot.Trick.Beam=>poses.Any(p=>p.Frame is >0 and <100&&timeline.Pixels(p).Count<timeline.Pixels(p with{Frame=100}).Count)&&poses.Any(p=>p.X!=poses[0].X)&&timeline.PoseAt(at+TimeSpan.FromMilliseconds(HelperBot.Length(trick)+100)).X==poses[0].X,
                HelperBot.Trick.Rope=>poses.Any(p=>p.Lift>0)&&poses.Any(p=>p.Frame==1&&timeline.Pixels(p).Contains((1,6))&&timeline.Pixels(p).Contains((8,6))),
                HelperBot.Trick.Fly=>poses.Any(p=>p.Frame is -1 or 1&&!timeline.Pixels(p).SetEquals(plain))&&poses.Any(p=>p.Frame==2&&timeline.Pixels(p).Contains((1,6))&&timeline.Pixels(p).Contains((8,6))),
                HelperBot.Trick.Plant or HelperBot.Trick.Plane or HelperBot.Trick.Guitar=>poses.Any(p=>p.Frame==1&&!timeline.Pixels(p).SetEquals(timeline.Pixels(p with{Frame=0,Lift=0}))),_=>poses.Any(p=>timeline.Pixels(p).Contains((1,6))&&!timeline.Pixels(p).Contains((8,6)))&&poses.Any(p=>timeline.Pixels(p).Contains((8,6))&&!timeline.Pixels(p).Contains((1,6)))};
            Require(shows,$"0.12.8.2: {trick} changes the figure as intended");}}
        bot.Arms(true);Require(bot.Waving,"A click raises its arms");bot.Arms(false);
        var assistant=window.HelpService;var questions=new List<string>();
        assistant.AnswerForTest=async(system,prompt,partial,token)=>{questions.Add(prompt);partial("Click the **translation symbol** …");await Task.Delay(60,token);return prompt.Contains("Und auf Deutsch")?"Klicke auf das Übersetzungssymbol über dem Transkript.":"Click the **translation symbol** above the transcript.";};
        try{
            // Opening and closing the summary column above changes the window: settle first, then measure where the figure is now.
            await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);window.AlignHelper();window.UpdateLayout();
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));var chat=window.HelpChat!;await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);window.UpdateLayout();b=button.TranslatePoint(new Point(),window);
            var p=chat.TranslatePoint(new Point(),window);
            Require(window.HelpOpen&&chat.IsVisible&&Window.GetWindow(chat)==window&&Tree(chat).OfType<WrapPanel>().Single(w=>w.Name=="HelpExamples").Children.Count==HelpPanel.Examples.Length,"A click opens the help chat inside the main window with example questions");
            Require(p.Y>=b.Y+button.ActualHeight-1&&p.Y<=b.Y+button.ActualHeight+20&&Math.Abs(p.X+chat.ActualWidth-(b.X+button.ActualWidth))<2&&p.Y+chat.ActualHeight<=window.ActualHeight&&p.X>=0,$"0.12.9.17: the chat panel opens right below the figure in the header, inside the window (panel {p.X:0},{p.Y:0} {chat.ActualWidth:0}×{chat.ActualHeight:0}; figure {b.X:0},{b.Y:0})");
            var box=Tree(chat).OfType<TextBox>().Single(t=>t.Name=="HelpQuestion");box.Text="How do I start the translation?";chat.Send();Require(chat.Answering,"The question is being answered");await chat.Current;
            Require(chat.LastAnswer=="Click the translation symbol above the transcript."&&chat.LastNotes.Count>0&&chat.LastNotes[0].Id=="translation"&&questions[0].Contains("[1] Translation")&&chat.NoteButtons==1,"The answer comes from the summary model with the translation note, without Markdown; the checked note can be shown below it");
            box.Text="Und auf Deutsch?";chat.Send();await chat.Current;Require(chat.LastAnswer.StartsWith("Klicke")&&questions[1].Contains("EARLIER IN THIS CHAT:")&&questions[1].Contains("[1] Translation")&&chat.Questions==2,"A short follow-up uses the earlier question to find the notes");
            // 0.12.8.3 (user request 2026-12-04): the small default model is named in the head; a settings answer offers Go to setting.
            Require(chat.SmallModelNote.IsVisible&&chat.SmallModelNote.Text.Contains("small")&&chat.SmallModelNote.Text.Contains("2B"),"0.12.8.3: with a model under 6B parameters the head says that mistakes are more likely");
            {int opened=-1;window.OpenSettingsForTest=page=>opened=page;
             box.Text="Wie ändere ich die Tastenkombination fürs Diktat?";chat.Send();await chat.Current;await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);var go=Tree(chat).OfType<Button>().LastOrDefault(x=>x.Name=="HelpGoToSetting");
             Require(go!=null&&chat.SettingButtons==3&&(go.Content as string??"").Contains("Settings › Dictation")&&questions[^1].Contains("CURRENT SETTINGS:")&&questions[^1].Contains(assistant.Settings.Dictation.PasteShortcut),$"0.12.8.3: a question about a setting gets its current value from the configuration and a Go to setting button (button: {go?.Content}, count {chat.SettingButtons}, notes {string.Join(",",chat.LastNotes.Select(n=>n.Id))})");
             go!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Require(opened==SettingsWindow.PageNames.ToList().IndexOf("Dictation"),"0.12.8.3: Go to setting opens the settings on the Dictation page");
             window.OpenSettingsForTest=null;}
            assistant.AnswerForTest=async(_,_,_,token)=>{await Task.Delay(5000,token);return "late";};box.Text="Where are my recordings saved?";chat.Send();await Task.Delay(50);
            chat.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(chat)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});await chat.Current;Require(!chat.Answering&&chat.IsVisible,"Esc stops a running answer first");
            chat.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(chat)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Require(!window.HelpOpen&&!chat.IsVisible,"A second Esc closes the chat");
            window.OpenHelp();Require(chat.IsVisible&&window.HelpChat==chat&&chat.Questions==0&&chat.NoteButtons==0&&chat.LastAnswer.Length==0,"0.12.7: after closing, the chat opens again with a new, empty conversation");
            box.Text="How do I start the translation?";assistant.AnswerForTest=async(_,_,_,token)=>{await Task.Delay(5000,token);return "late";};chat.Send();chat.CloseButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await chat.Current;
            Require(!window.HelpOpen&&!chat.Answering&&chat.Questions==0,"✕ stops a running answer, closes the chat and clears the conversation");
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Require(window.HelpOpen,"The figure opens the chat again");button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Require(!window.HelpOpen,"A second click on the figure closes it");
        }finally{assistant.AnswerForTest=null;window.CloseHelp();}        Console.WriteLine("PASS: Scribe Helper figure in the status row (fills its box, walks, looks around, waves, ? bubble), help chat panel above it with streamed answers, follow-up, stop, close and new conversation");
    }
}
