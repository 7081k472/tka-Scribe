using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace TkaScribe;
// Translation column: the transcript becomes a table with two columns (original | translation) that run side by side, block by block.
// TranslateGemma 4B (TextTranslation.cs) is loaded while a recording runs with the column open and translates every finished block.
internal sealed partial class MainWindow
{
    readonly Button translateToggle=IconButton("","Translation · show the transcript with a translation column");
    readonly ComboBox translateTarget=new(){Name="TranslationLanguage",Height=30,MinWidth=100,FontSize=14,Margin=new Thickness(0,0,8,0),Visibility=Visibility.Collapsed};
    bool translationOpen,translationAnimating;double translationGrowth;
    // The transcript keeps its opening width, plus half of it while the translation column is open.
    // 0.12.9.7: at least as wide as the model chips and the load display need on one line (ChipRowNeed).
    internal double TranscriptOpening=>Math.Max(TranscriptColumnWidth,ChipRowNeed);
    internal double TranscriptMinimum=>Math.Max(TranscriptColumnWidth*(translationOpen?1.5:1),ChipRowNeed);
    sealed class TranslationLine{public TableRow Row=null!;public TableCell Cell=null!,Original=null!;public Paragraph Paragraph=null!;public Run Meta=null!,Body=null!;public string? Done,Language,Text,Source;public bool Queued;public int Retries;}
    // Progress counter (finished or given-up blocks), used to notice a translation that no longer moves; failures in a row; GPU problem seen.
    int tProgress,tFailStreak,tGpuFailures;bool tCpuOnly;internal static int TranslationStallSeconds=120;
    readonly Dictionary<(Guid,int,long),TranslationLine> tlines=new();
    // Work: the queue holds blocks to translate (oldest first); one loop translates them one at a time.
    readonly List<(Guid,int,long)> tQueue=new();Task? tWorker,tLoad;ITranslator? translator;CancellationTokenSource tCancel=new();int tGeneration;string? tFailure,tSource;
    // Tests replace the model with a simulated translator.
    internal Func<ITranslator>? TranslatorFactory;
    internal bool TranslationOpen=>translationOpen;internal ComboBox TranslationLanguageBox=>translateTarget;internal Button TranslationButton=>translateToggle;
    internal int TranslationPending=>tQueue.Count+(tWorker!=null?1:0);internal bool TranslatorLoaded=>translator!=null;
    internal string? TranslationOf(Guid session,int stream,long segment)=>tlines.TryGetValue((session,stream,segment),out var line)?line.Text:null;
    internal bool TranslationAnimating=>translationAnimating;internal double TranslationColumnWidth=>sections.Count==0?0:sections.Max(s=>s.Table.Columns[1].Width.Value);
    void SetUpTranslation(StackPanel tools){
        translateToggle.Name="TranslationToggle";translateToggle.Margin=new Thickness(0,0,4,0);
        translateTarget.ItemsSource=TranslationLanguages.All.Select(x=>x.Name).ToArray();translateTarget.SelectedItem=settings.Translation.Language;DefaultMark.Apply(translateTarget,x=>Equals(x,TranslationLanguages.Default));
        translateTarget.ToolTip="Output language of the translation column";System.Windows.Automation.AutomationProperties.SetName(translateTarget,"Translation output language");
        translateTarget.SelectionChanged+=(_,_)=>{if(translateTarget.SelectedItem is string name&&name!=settings.Translation.Language)ChangeTranslationLanguage(name);};
        translateToggle.Click+=(_,_)=>UserToggleTranslation();
        // A finished download (or any model change) lets a failed load try again.
        ModelStore.Changed+=()=>Dispatcher.BeginInvoke(new Action(()=>{if(tFailure!=null&&translator==null&&tLoad==null){tFailure=null;if(translationOpen)RequestAllTranslations();}}));
        tools.Children.Add(translateTarget);tools.Children.Add(translateToggle);
    }
    // 0.12.8: the translation chip chooses the model; the running server is replaced in ReconcileTranslation, a failed load tries again.
    internal void ChooseTranslationModel(string id){
        if(settings.Translation.Model==id)return;settings.Translation.Model=ModelStore.TranslationOf(id).Id;try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}
        SetStatus("Translation model: "+ModelStore.TranslationOf(id).Title+" · used for the next blocks");
        if(tFailure!=null&&translator==null&&tLoad==null){tFailure=null;if(translationOpen)RequestAllTranslations();}
    }
    void ChangeTranslationLanguage(string name){
        settings.Translation.Language=name;try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}
        // Everything shown so far is translated again into the new language; a running translation is stopped.
        tGeneration++;tCancel.Cancel();tCancel=new();tQueue.Clear();tFailure=null;
        foreach(var line in tlines.Values){line.Queued=false;line.Done=line.Language=line.Text=line.Source=null;line.Meta.Text="";line.Body.Text="";}
        if(translationOpen)RequestAllTranslations();
    }
    // ---- table ----
    void ResetTranslationTable(){
        tGeneration++;tCancel.Cancel();tCancel=new();tQueue.Clear();tlines.Clear();tFailure=null;tCpuOnly=false;tFailStreak=0;tGpuFailures=0;
        foreach(var section in sections)document.Document.Blocks.Remove(section.Table);sections.Clear();NewSection(0);
    }
    // 0.15.6.1: the transcript is a row of tables with about SectionRows paragraphs each. WPF lays out a whole table again for every change in it;
    // with one table every new word cost more the longer the meeting was (measured: 0.4 s at 500 paragraphs, 0.7 s at 1000; now 0.02–0.03 s).
    internal const int SectionRows=40;
    sealed record Section(Table Table,TableRowGroup Group);
    readonly List<Section> sections=new();
    IEnumerable<TableRow> TranscriptRows=>sections.SelectMany(s=>s.Group.Rows);
    int SectionOf(TableRow row)=>sections.FindIndex(s=>s.Group==row.Parent);
    GridLength TranslationWidth=>translationOpen?new GridLength(1,GridUnitType.Star):new GridLength(0);
    Section NewSection(int at){
        var table=new Table{CellSpacing=0,Margin=new Thickness(0)};table.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});table.Columns.Add(new TableColumn{Width=TranslationWidth});
        var section=new Section(table,new TableRowGroup());table.RowGroups.Add(section.Group);
        if(at<sections.Count)document.Document.Blocks.InsertBefore(sections[at].Table,table);else document.Document.Blocks.Add(table);
        sections.Insert(at,section);return section;
    }
    void AddRow(TableRow row){var last=sections[^1];if(last.Group.Rows.Count>=SectionRows)last=NewSection(sections.Count);last.Group.Rows.Add(row);}
    void InsertRow(TableRow row,TableRow before){
        int at=SectionOf(before);if(at<0){AddRow(row);return;}
        var rows=sections[at].Group.Rows;rows.Insert(rows.IndexOf(before),row);
        // Many late paragraphs at one place: the section is divided. Moving rows would end a selection, so this waits until nothing is selected.
        if(rows.Count<2*SectionRows||!document.Selection.IsEmpty)return;
        var moved=rows.Skip(SectionRows).ToList();foreach(var r in moved)rows.Remove(r);var next=NewSection(at+1);foreach(var r in moved)next.Group.Rows.Add(r);
    }
    TranslationLine NewTranslationLine((Guid,int,long) key,Paragraph original){
        var meta=new Run{FontFamily=AppTheme.UiFont,FontSize=12,Foreground=Muted};Typography.SetNumeralAlignment(meta,FontNumeralAlignment.Tabular);var body=new Run{Foreground=Muted,FontSize=settings.FontSize};
        var paragraph=new Paragraph{Margin=new Thickness(0,4,0,8)};paragraph.Inlines.Add(meta);paragraph.Inlines.Add(new LineBreak());paragraph.Inlines.Add(body);
        var line=new TranslationLine{Row=new TableRow(),Original=new TableCell(original),Cell=new TableCell(),Paragraph=paragraph,Meta=meta,Body=body};
        line.Row.Cells.Add(line.Original);line.Row.Cells.Add(line.Cell);ShowColumn(line);tlines[key]=line;return line;
    }
    void InsertTranslationLine(TranslationLine line,(Guid,int,long) before)=>InsertRow(line.Row,tlines[before].Row);
    void AddTranslationLine(TranslationLine line)=>AddRow(line.Row);
    // The translation cell holds its paragraph only while the column is open, so a closed column never changes the row height.
    void ShowColumn(TranslationLine line){
        line.Cell.Blocks.Clear();
        if(translationOpen){line.Cell.Blocks.Add(line.Paragraph);line.Cell.Padding=new Thickness(14,0,0,0);line.Cell.BorderThickness=new Thickness(0);line.Original.Padding=new Thickness(0,0,14,0);}
        else{line.Cell.Padding=new Thickness(0);line.Cell.BorderThickness=new Thickness(0);line.Original.Padding=new Thickness(0);}
    }
    void ApplyTranslationLayout(){
        foreach(var section in sections)section.Table.Columns[1].Width=TranslationWidth;
        foreach(var line in tlines.Values)ShowColumn(line);
        translateTarget.Visibility=translationOpen?Visibility.Visible:Visibility.Collapsed;simpleTranslate.IsChecked=translationOpen;divider.Visibility=translationOpen?Visibility.Visible:Visibility.Collapsed;FitPlaceholder();placeShade?.Invoke();backlog.ColumnDefinitions[1].Width=translationOpen?new GridLength(1,GridUnitType.Star):new GridLength(0);
        if(translateToggle.Content is FrameworkElement translateIcon)Iconography.Fill(translateIcon,translationOpen);
        if(translationOpen){translateToggle.SetResourceReference(ForegroundProperty,"AccentLabel");translateToggle.SetResourceReference(BackgroundProperty,"Selection");}else{translateToggle.ClearValue(ForegroundProperty);translateToggle.ClearValue(BackgroundProperty);}
        string tip=translationOpen?"Translation · hide the translation column":"Translation · show the transcript with a translation column";translateToggle.ToolTip=tip;System.Windows.Automation.AutomationProperties.SetName(translateToggle,tip);
    }
    // Header of a translated block: speaker (or audio source), source language → target language; the source language is known once the block was translated.
    string TranslationHead((Guid,int,long) key,TranslationLine line,string target){
        string who=speakerOf.TryGetValue(key,out int speaker)?SpeakerLabel(speaker):key.Item2==0?"Microphone":"Computer audio";
        return who+"  ·  "+(line.Source!=null?line.Source+" → ":"→ ")+target;
    }
    void RefreshTranslationHead((Guid,int,long) key){if(tlines.TryGetValue(key,out var line)&&line.Meta.Text.Length>0)line.Meta.Text=TranslationHead(key,line,line.Language??settings.Translation.Language);}
    void ResizeTranslation(){foreach(var line in tlines.Values)line.Body.FontSize=settings.FontSize;}
    void ApplyText(TranslationLine line){if(line.Body.Text!=(line.Text??""))line.Body.Text=line.Text??"";}
    // Texts are not replaced while the user selects text (same rule as the transcript itself).
    void RefreshTranslationBodies(){foreach(var line in tlines.Values)ApplyText(line);}
    // ---- queue ----
    void TranslationEvent((Guid,int,long) key,TranscriptEvent e){
        if(!translationOpen||e.kind!="final"||string.IsNullOrWhiteSpace(e.text)||!tlines.TryGetValue(key,out var line))return;
        if(line.Done==e.text&&line.Language==settings.Translation.Language)return;
        Enqueue(key,line);PumpTranslations();
    }
    void Enqueue((Guid,int,long) key,TranslationLine line){
        if(key.Item2==NoteStream){if(segments.TryGet(key.Item1,key.Item2,key.Item3,out var note)){line.Done=line.Text=note.text;line.Language=settings.Translation.Language;line.Source=null;line.Meta.Text="Recording note";line.Body.Foreground=Muted;line.Body.FontStyle=FontStyles.Italic;if(document.Selection.IsEmpty)ApplyText(line);}return;}if(line.Queued)return;line.Queued=true;tQueue.Add(key);
        if(line.Text==null){line.Text="…";line.Body.Foreground=Muted;line.Meta.Text=TranslationHead(key,line,settings.Translation.Language);if(document.Selection.IsEmpty)ApplyText(line);}
    }
    void RequestAllTranslations(){
        foreach(var e in segments.Ordered){
            var key=(e.sessionId,e.streamId,e.segmentId);
            if(e.kind=="final"&&!string.IsNullOrWhiteSpace(e.text)&&tlines.TryGetValue(key,out var line)&&!(line.Done==e.text&&line.Language==settings.Translation.Language))Enqueue(key,line);
        }
        PumpTranslations();
    }
    void PumpTranslations(){if(tWorker!=null||tQueue.Count==0||!translationOpen||TranslationBlocked||clearing||tFailure!=null)return;tWorker=TranslateLoop(tGeneration);}
    async Task TranslateLoop(int generation){
        // Never finish before the caller has stored this task in tWorker: a loop that ends without waiting (for example when all waiting blocks are
        // already in the output language) would otherwise leave a finished task in tWorker and no worker would ever start again.
        await Task.Yield();
        try{
            while(generation==tGeneration&&tQueue.Count>0&&translationOpen&&!TranslationBlocked&&tFailure==null){
                var model=await ObtainTranslator();if(model==null||generation!=tGeneration||tQueue.Count==0)break;
                // Recognition has priority: both models share the graphics chip (and the memory bandwidth), and a long translation request
                // delays the recognition calls. While audio waits for recognition the next block waits too, but never longer than MaxYield.
                if(await YieldToRecognition(generation)&&(generation!=tGeneration||tQueue.Count==0))break;
                var key=tQueue[0];tQueue.RemoveAt(0);
                if(!tlines.TryGetValue(key,out var line))continue;line.Queued=false;
                if(!segments.TryGet(key.Item1,key.Item2,key.Item3,out var e)||e.kind!="final"||string.IsNullOrWhiteSpace(e.text))continue;
                string text=e.text,target=settings.Translation.Language,source=SourceLanguageFor(text),result;
                try{result=source==target?text:await model.Translate(text,source,target,tCancel.Token);tFailStreak=0;tGpuFailures=0;}
                catch(OperationCanceledException){break;}
                catch(Exception ex) when(ex is TimeoutException or System.Net.Http.HttpRequestException or IOException){
                    // The model did not answer (stuck request, stopped server): restart it, on the CPU after a GPU problem, and try the block again.
                    tFailStreak++;line.Retries++;await RestartTranslator(model,ex.Message);
                    if(tFailStreak>=6){line.Text=null;line.Body.Text="";FailTranslation("Translation stopped · "+ex.Message,ex.Message);break;}
                    if(line.Retries<=2){tQueue.Insert(0,key);line.Queued=true;}
                    else{line.Done=text;line.Language=target;line.Text="⚠ not translated";line.Source=source;line.Meta.Text=TranslationHead(key,line,target);line.Body.Text=line.Text;tProgress++;}
                    continue;
                }
                catch(Exception ex){line.Text=null;line.Body.Text="";FailTranslation("Translation stopped · "+ex.Message,ex.Message);break;}
                if(generation!=tGeneration||!tlines.TryGetValue(key,out var current)||!ReferenceEquals(current,line))continue;
                tProgress++;line.Done=text;line.Language=target;line.Text=result;line.Source=source;line.Meta.Text=TranslationHead(key,line,target);line.Body.Foreground=Ink;if(document.Selection.IsEmpty)ApplyText(line);
                FollowLatest();
            }
        }finally{tWorker=null;if(!TranslationBlocked)_=Dispatcher.BeginInvoke(new Action(PumpTranslations));}
    }
    // Audio still waiting for recognition, in seconds; tests replace it.
    internal Func<double>? PendingRecognitionOverride;
    double PendingRecognitionSeconds=>PendingRecognitionOverride?.Invoke()??(engine?.PendingSamples/16000d??0);
    internal bool TranslationYielding {get;private set;}
    // Returns true when it waited. Polls four times a second on the UI thread (the loop runs there).
    async Task<bool> YieldToRecognition(int generation){
        var started=DateTime.UtcNow;bool waited=false;
        while(generation==tGeneration&&translationOpen&&TranslationGate.ShouldYield(PendingRecognitionSeconds,waited,DateTime.UtcNow-started)){
            if(!waited){waited=true;TranslationYielding=true;UpdateBacklog();}
            try{await Task.Delay(TranslationGate.Poll,tCancel.Token);}catch(OperationCanceledException){break;}
        }
        if(waited){TranslationYielding=false;UpdateBacklog();}
        return waited;
    }
    // Language of a block: detected from the block itself; short or unclear blocks follow the recent transcript.
    string SourceLanguageFor(string text){
        var (language,confident)=LanguageDetector.Detect([text]);if(confident){tSource=language;return language;}
        var (recent,sure)=LanguageDetector.Detect(segments.Ordered.Where(x=>x.kind=="final"&&!string.IsNullOrWhiteSpace(x.text)).TakeLast(12).Select(x=>x.text).Append(text));
        if(sure){tSource=recent;return recent;}
        return tSource??recent;
    }
    // ---- model ----
    async Task<ITranslator?> ObtainTranslator(){
        if(translator!=null)return translator;
        tLoad??=LoadTranslator();await tLoad;return translator;
    }
    // The model is stopped and, after a GPU problem, the next start uses the CPU for the rest of this meeting. The reason goes to the status line and to diagnostics/translation.log.
    async Task RestartTranslator(ITranslator model,string reason){
        if(ReferenceEquals(translator,model))translator=null;
        // One slow answer on the GPU is no reason to give it up for the whole meeting: the CPU is used after the second failure in a row.
        bool gpu=model.Device=="GPU";if(gpu&&++tGpuFailures>=2)tCpuOnly=true;
        string detail=model is TranslateGemmaService service?" · server "+(service.Alive?"running":"stopped")+(service.TokensPerSecond>0?$" · {service.TokensPerSecond:0.0} tokens/s":"")+" · "+service.LastOutput:"";
        LogTranslation($"restart ({model.Device}): {reason}{detail}");Diagnostics.Mark("translation_restart",model.Device+" · "+reason);SetStatus("Translation restarted"+(gpu&&tCpuOnly?" on the CPU":"")+" · "+reason);
        try{await Task.Run(()=>model.DisposeAsync().AsTask());}catch(Exception fault){Faults.Note("closing the translation model",fault);}
    }
    static void LogTranslation(string text){
        try{string folder=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT")??PortablePaths.Diagnostics;Directory.CreateDirectory(folder);string path=Path.Combine(folder,"translation.log");
            if(File.Exists(path)&&new FileInfo(path).Length>200_000)File.Delete(path);File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+text+Environment.NewLine);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
    async Task LoadTranslator(){
        await Task.Yield(); // see TranslateLoop: the caller stores this task first
        try{
            var chosen=ModelStore.TranslationOf(settings.Translation.Model);
            if(TranslatorFactory==null&&!ModelStore.Installed(chosen.Id))throw new FileNotFoundException(chosen.Title+" is not installed · download it in Settings › Models");
            var factory=TranslatorFactory;var options=settings.Translation;if(tCpuOnly)options=new TranslationOptions{Language=options.Language,Backend=Compute.Cpu,Intensity=options.Intensity,Model=options.Model};
            var made=await Task.Run(()=>factory?.Invoke()??TranslateGemmaService.Start(options));
            // Between the parts of a long block the recognition gets its turn as well (the translator runs its loop on this UI thread).
            if(made is TranslateGemmaService service)service.BeforePart=_=>YieldToRecognition(tGeneration);
            if(TranslationBlocked||!translationOpen){await Task.Run(()=>made.DisposeAsync().AsTask());}else translator=made;
        }catch(Exception ex){FailTranslation("Translation unavailable · "+ex.Message,ex.Message);}
        finally{tLoad=null;}
    }
    // After a failure nothing is retried until the column is reopened, the language changes or a model download finishes;
    // blocks that were waiting show no placeholder.
    void FailTranslation(string message,string reason){
        tFailure=reason;SetStatus(message);tQueue.Clear();
        foreach(var line in tlines.Values){line.Queued=false;if(line.Done==null){line.Text=null;line.Body.Text="";line.Meta.Text="";}}
    }
    // Once a second: load the model while a recording runs with the column open, release it when nothing is left to do.
    void ReconcileTranslation(){
        if(TranslationBlocked||clearing)return;
        // 0.12.8: another translation model was chosen (chip or Settings): the running server is released, the next block loads the new one.
        if(translator is TranslateGemmaService running&&running.ModelId!=ModelStore.TranslationOf(settings.Translation.Model).Id&&tWorker==null&&tLoad==null){var old=translator;translator=null;_=Task.Run(()=>old.DisposeAsync().AsTask());}
        bool recording=engine!=null||paused||busy||capturing,want=translationOpen&&(recording||tQueue.Count>0||tWorker!=null);
        if(want&&translator==null&&tLoad==null&&tFailure==null)tLoad=LoadTranslator();
        else if(!want&&translator!=null&&tWorker==null&&tLoad==null){var idle=translator;translator=null;_=Task.Run(()=>idle.DisposeAsync().AsTask());}
    }
    internal async Task DisposeTranslation(){
        tGeneration++;tCancel.Cancel();tQueue.Clear();
        if(tWorker is {} worker)try{await worker;}catch(Exception fault){Faults.Note("translation",fault);}
        if(tLoad is {} load)try{await load;}catch(Exception fault){Faults.Note("loading the translation model",fault);}
        var model=translator;translator=null;if(model!=null)try{await Task.Run(()=>model.DisposeAsync().AsTask());}catch(Exception fault){Faults.Note("closing the translation model",fault);}
    }
    // ---- transcript frame: divider between the columns, backlog bars, load display ----
    Border divider=null!;Grid backlog=null!;readonly Border[] backlogFill=new Border[2],backlogTrack=new Border[2];
    readonly ResourceMeter resources=new();
    // 0.12.8.2 (user request 2026-12-04): no vertical line between original and translation any more; while the column is open, the translation
    // half has a light grey background (token bg-elevated, "Control") that reaches to the right and bottom edge of the transcript frame.
    void BuildTranscriptHost(DockPanel field){
        divider=new Border{Name="TranslationShade",IsHitTestVisible=false,Visibility=Visibility.Collapsed,CornerRadius=new CornerRadius(0,0,5,0)};AppTheme.Bind(divider,Border.BackgroundProperty,"Control");
        var frame=new Grid();frame.Children.Add(divider);frame.Children.Add(scroll);
        var host=new Grid();host.Children.Add(transcript);scroll.Content=host;transcript.SizeChanged+=(_,_)=>{FitPlaceholder();PlaceShade();};
        frame.SizeChanged+=(_,_)=>PlaceShade();scroll.ScrollChanged+=(_,_)=>PlaceShade();Panel.SetZIndex(frame,0);
        // Two thin bars under the text frame: audio still waiting for recognition (left) and blocks still waiting for translation (right).
        backlog=new Grid{Name="BacklogBars",Height=3,Visibility=Visibility.Collapsed,Margin=new Thickness(0,6,0,0)};backlog.ColumnDefinitions.Add(new());backlog.ColumnDefinitions.Add(new(){Width=new GridLength(0)});
        for(int i=0;i<2;i++){
            var fill=new Border{CornerRadius=new CornerRadius(1.5),HorizontalAlignment=HorizontalAlignment.Stretch,RenderTransformOrigin=new Point(0,.5),RenderTransform=new ScaleTransform(0,1)};AppTheme.Bind(fill,Border.BackgroundProperty,"Accent");
            var track=new Border{CornerRadius=new CornerRadius(1.5),Child=fill,ToolTip=i==0?"Transcription backlog: nothing waiting":"Translation backlog: nothing waiting"};AppTheme.Bind(track,Border.BackgroundProperty,"Line");
            // 0.12.9.14 (user request 2026-12-07): each bar spans only the first third of its column, so the translation bar no longer runs
            // through the Scribe Helper, which walks on the frame line at the right end.
            var cell=new Grid{Name=i==0?"TranscriptionBacklogCell":"TranslationBacklogCell"};cell.ColumnDefinitions.Add(new(){Width=new GridLength(BacklogShare,GridUnitType.Star)});cell.ColumnDefinitions.Add(new(){Width=new GridLength(1-BacklogShare,GridUnitType.Star)});
            cell.Children.Add(track);Grid.SetColumn(cell,i);backlog.Children.Add(cell);backlogFill[i]=fill;backlogTrack[i]=track;
        }
        DockPanel.SetDock(backlog,Dock.Bottom);Panel.SetZIndex(backlog,1);field.Children.Add(backlog);field.Children.Add(frame);
        // From the middle of the transcript (where the translation cells start) to the frame's inner edge; 16 px is the frame's padding.
        void PlaceShade(){
            if(divider.Visibility!=Visibility.Visible||transcript.ActualWidth<=0||!frame.IsVisible)return;
            try{double left=transcript.TranslatePoint(new Point(transcript.ActualWidth/2,0),frame).X;double below=Math.Max(0,field.ActualHeight-frame.TranslatePoint(new Point(0,frame.ActualHeight),field).Y);double pad=ShellPadding;var m=new Thickness(Math.Max(0,left),0,-pad,-pad-below);if(divider.Margin!=m)divider.Margin=m;}catch(InvalidOperationException){}
        }
        placeShade=()=>Dispatcher.BeginInvoke(new Action(PlaceShade),System.Windows.Threading.DispatcherPriority.Loaded);field.SizeChanged+=(_,_)=>PlaceShade();backlog.IsVisibleChanged+=(_,_)=>placeShade();
    }
    Action? placeShade;
    // The "Ready when you are" text belongs to the transcript side: with the translation column open it is centred over the left half only.
    void FitPlaceholder(){placeholder.HorizontalAlignment=translationOpen?HorizontalAlignment.Left:HorizontalAlignment.Stretch;placeholder.Width=translationOpen&&transcript.ActualWidth>60?Math.Max(40,transcript.ActualWidth/2-14):double.NaN;}
    internal TextBlock Placeholder=>placeholder;
    // 0.12.9.3: the load display lives in the model chip row (StatusChips), no longer in the footer.
    internal ResourceMeter LoadMeter=>resources;internal Grid BacklogBars=>backlog;internal Border TranslationDivider=>divider;
    internal double[] BacklogFractions=>[((ScaleTransform)backlogFill[0].RenderTransform).ScaleX,((ScaleTransform)backlogFill[1].RenderTransform).ScaleX];
    // Full bar = 30 seconds of audio / 10 blocks; the tooltips give the exact amount.
    internal static double BacklogFraction(double amount,double full)=>Math.Clamp(amount/full,0,1);
    internal const double BacklogShare=1/3d;internal Border[] BacklogTracks=>backlogTrack;
    void UpdateBacklog(){
        double seconds=engine?.PendingSamples/16000d??0;int blocks=TranslationPending;
        ((ScaleTransform)backlogFill[0].RenderTransform).ScaleX=BacklogFraction(seconds,30);((ScaleTransform)backlogFill[1].RenderTransform).ScaleX=translationOpen?BacklogFraction(blocks,10):0;
        string audio=seconds>=1?$"Transcription backlog: {seconds:0} s of audio waiting for recognition":"Transcription backlog: nothing waiting",text=blocks>0?$"Translation backlog: {blocks} block{(blocks==1?"":"s")} waiting for translation"+(TranslationYielding?" · paused while the transcription catches up":""):"Translation backlog: nothing waiting";
        backlog.Visibility=BacklogFractions.Any(x=>x>0)?Visibility.Visible:Visibility.Collapsed;if(!Equals(backlogTrack[0].ToolTip,audio))backlogTrack[0].ToolTip=audio;if(!Equals(backlogTrack[1].ToolTip,text))backlogTrack[1].ToolTip=text;
    }
    // ---- saving and finishing ----
    // The translation is saved beside the transcript (<part name>.translation-<language>.txt), once a second while it changes.
    void SaveTranslation(){
        var archive=files;if(archive==null||tlines.Count==0)return;string language=settings.Translation.Language;
        var entries=new List<RecordedText>();
        foreach(var e in segments.Ordered){
            var key=(e.sessionId,e.streamId,e.segmentId);
            if(savedSessions.Contains(e.sessionId)&&e.kind=="final"&&tlines.TryGetValue(key,out var line)&&line.Done!=null&&line.Language==language&&!string.IsNullOrWhiteSpace(line.Text))entries.Add(new RecordedText(Stamp(e),SourceLabel(e),line.Text));
        }
        // The additional information goes in as it is (user decision 2026-12-10).
        if(entries.Count>0)archive.TranslationLater(language,[..entries,..ArchiveText().Where(e=>e.Added)]);
    }
    bool translationDraining,skipTranslationDrain;
    // Stop translates everything that is still waiting, so the saved translation is complete; Clear all skips this.
    async Task FinishTranslation(){
        if(!translationOpen||skipTranslationDrain)return;
        translationDraining=true;
        try{
            tFailure=null;RequestAllTranslations();var stall=System.Diagnostics.Stopwatch.StartNew();int seen=tProgress;
            while((tQueue.Count>0||tWorker!=null||tLoad!=null)&&tFailure==null&&!skipTranslationDrain){
                string text=tQueue.Count>0?$"Finishing translation · {tQueue.Count} block{(tQueue.Count==1?"":"s")} left …":"Finishing translation …";finishStage=text;SetStatus(text);UpdateFinishing();await Task.Delay(150);
                // Stop must never wait for ever: when no block has been finished for a while, the rest is given up (and marked) and the recording is saved.
                if(tProgress!=seen){seen=tProgress;stall.Restart();}
                else if(stall.Elapsed.TotalSeconds>=TranslationStallSeconds){GiveUpTranslation();break;}
            }
        }finally{translationDraining=false;}
        SaveTranslation();
    }
    void GiveUpTranslation(){
        int left=tQueue.Count;tGeneration++;tCancel.Cancel();tCancel=new();tQueue.Clear();
        foreach(var line in tlines.Values)if(line.Done==null){line.Queued=false;line.Text="⚠ not translated";line.Body.Text=line.Text;}
        LogTranslation($"gave up at Stop: {left} blocks waiting, no progress for {TranslationStallSeconds} s");SetStatus($"Translation incomplete · {left} block{(left==1?"":"s")} could not be translated and are marked");
    }
    bool TranslationBlocked=>closeRequested&&!translationDraining;
    // ---- window ----
    static readonly DependencyProperty TranslationProgressProperty=DependencyProperty.Register("TranslationProgress",typeof(double),typeof(MainWindow),new PropertyMetadata(0d,(d,e)=>((MainWindow)d).ApplyTranslationProgress((double)e.NewValue)));
    DrawerMotion? translationMotion;double translationFrom,translationTo;
    void ApplyTranslationProgress(double progress){if(!translationAnimating||translationMotion==null)return;translationMotion.Apply(translationFrom+(translationTo-translationFrom)*progress);}
    // Opening widens the transcript by half of its opening width, to the left like the summary column; closing gives the width back.
    internal void ToggleTranslation(bool? open=null,bool animate=true){
        bool show=open??!translationOpen;if(show==translationOpen||translationAnimating||drawerAnimating)return;
        translationMotion=new(this);translationFrom=translationMotion.Width;double extra=TranscriptColumnWidth/2*TextSize.Of(this),height=Height,top=Top;
        double growth=show?Math.Max(0,Math.Min(translationMotion.AvailableWidth,translationFrom+extra)-translationFrom):-Math.Min(translationGrowth,Math.Max(0,translationFrom-Math.Min(460,translationFrom)));
        translationGrowth=show?growth:0;translationTo=translationFrom+growth;
        // Do not let MinWidth enlarge the window before the first animation frame.
        MinWidth=Math.Min(460,Math.Min(translationFrom,translationTo));
        translationOpen=show;translationAnimating=true;ApplyTranslationLayout();UpdateTransport();
        // 0.12.8.2: the summary column keeps its width (before: it gave way to the wider transcript, so its options wrapped).
        if(show){tFailure=null;RequestAllTranslations();ReconcileTranslation();}
        else{tGeneration++;tCancel.Cancel();tCancel=new();tQueue.Clear();foreach(var line in tlines.Values)line.Queued=false;}
        SetValue(TranslationProgressProperty,0d);ApplyTranslationProgress(0);
        void Complete(){SetValue(TranslationProgressProperty,1d);BeginAnimation(TranslationProgressProperty,null);ApplyTranslationProgress(1);translationAnimating=false;Height=height;Top=top;Dispatcher.BeginInvoke(new Action(TrackPlacement),DispatcherPriority.ApplicationIdle);Dispatcher.BeginInvoke(new Action(UpdateMinWidth),DispatcherPriority.Loaded);}
        if(!animate){Complete();return;}
        var slide=new DoubleAnimation(0,1,new Duration(TimeSpan.FromMilliseconds(220))){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};slide.Completed+=(_,_)=>Complete();BeginAnimation(TranslationProgressProperty,slide);
    }
}
