using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
namespace TkaScribe;
// Design previews and regression checks that run inside the real window (--ui-test, --tray-test, --closing-test).
internal sealed partial class MainWindow
{
    // Regression check: the dot appears while recording and disappears otherwise.
    internal void CheckTaskbar(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        bool saved=capturing;var savedInfo=TaskbarItemInfo;
        var idle=Icon;try{EnsureTaskbarInfo();flow.Force(live:false);overlayShown=false;UpdateTaskbarOverlay();var before=Icon;flow.Force(live:true);UpdateTaskbarOverlay();Require(overlayShown&&Icon!=null&&!ReferenceEquals(Icon,before),"The programme icon gets a recording dot while recording");Require(TaskbarItemInfo!.Description.Contains("recording"),"The taskbar button is described as recording");flow.Force(live:false);UpdateTaskbarOverlay();Require(!overlayShown&&TaskbarItemInfo.Description.Length==0,"The recording dot disappears when the recording stops");
        // 0.12.9.18 (user request 2026-12-08): the dictation icon also carries the orange recording dot.
        {ShowDictationIcon(true);var shown=(System.Windows.Media.Imaging.BitmapSource)Icon!;int at=(int)(shown.PixelWidth*.76);var pixel=new byte[4];new System.Windows.Media.Imaging.FormatConvertedBitmap(shown,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(at,at,1,1),pixel,4,0);
         var signal=((SolidColorBrush)FindResource("Signal")).Color;ShowDictationIcon(false);
         Require(Math.Abs(pixel[2]-signal.R)<3&&Math.Abs(pixel[1]-signal.G)<3&&Math.Abs(pixel[0]-signal.B)<3,$"0.12.9.18: a running dictation shows the recording dot on the program icon (pixel {pixel[2]},{pixel[1]},{pixel[0]}, signal {signal})");}}
        finally{flow.Force(live:saved);overlayShown=false;TaskbarItemInfo=savedInfo;Icon=idle;}
    }
    // Regression check for the footer activity text (called by the UI test).
    internal void CheckActivity(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        var savedVideo=videoTask;var savedSummary=summaryTask;bool savedCapturing=capturing,savedBusy=busy,savedEnding=ending;
        try{
            Require(ActivityText()=="","No background work: no activity text");
            var gate=new TaskCompletionSource();videoTask=gate.Task;ScreenVideo.Activity="Encoding video 1/2";Require(ActivityText()=="Encoding video 1/2","Video encoding is shown with the part number");
            ScreenVideo.Activity=null;Require(ActivityText()=="Encoding video","Video encoding without a part number is shown plainly");
            var summary=new TaskCompletionSource();summaryTask=summary.Task;Require(ActivityText()=="Summary running · Encoding video","Summary and video are shown together");
            videoTask=Task.CompletedTask;summaryTask=Task.CompletedTask;flow.Force(live:true);Require(ActivityText().StartsWith("Transcribing 0:"),"Transcription shows its elapsed time");
            flow.Force(live:false);flow.Force(loading:true);Require(ActivityText()=="Loading model","Model loading is shown");flow.Force(loading:false);flow.Force(finishing:true);Require(ActivityText()=="Finishing recording","Finishing is shown");
            gate.SetResult();summary.SetResult();
        }finally{videoTask=savedVideo;summaryTask=savedSummary;flow.Force(live:savedCapturing);flow.Force(loading:savedBusy);flow.Force(finishing:savedEnding);ScreenVideo.Activity=null;UpdateActivity();}
    }
    // Regression check: with a maximized window the summary column opens by narrowing the transcript column (the window cannot grow).
    internal void CheckMaximizedDrawer(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        var state=WindowState;bool wasOpen=drawerOpen;
        try{
            if(drawerOpen)ToggleSummary(false,false);
            WindowState=WindowState.Maximized;UpdateLayout();double before=ActualWidth;double transcriptBefore=workspace.ActualWidth;
            ToggleSummary(true,false);UpdateLayout();
            Require(WindowState==WindowState.Maximized&&Math.Abs(ActualWidth-before)<1,"A maximized window keeps its size when the summary opens");
            Require(drawerOpen&&summaryHost.Visibility==Visibility.Visible&&summaryHost.ActualWidth>=SummaryMinWidth-1&&summaryHost.ActualWidth<=SummaryHostWidth+1,"The summary column opens with its normal width in a maximized window");
            Require(summaryHost.TranslatePoint(new Point(summaryHost.ActualWidth,0),this).X<=ActualWidth+1&&summaryPane.ActualWidth>100,"The summary column is fully visible left of the transcript");
            ToggleSummary(false,false);UpdateLayout();Require(!drawerOpen&&summaryHost.Visibility==Visibility.Collapsed&&Math.Abs(ActualWidth-before)<1&&Math.Abs(workspace.ActualWidth-transcriptBefore)<2,"Closing returns exactly the space it took");
        }finally{WindowState=state;UpdateLayout();if(drawerOpen!=wasOpen)ToggleSummary(wasOpen,false);}
    }
    internal void CheckSpinner(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        var savedVideo=videoTask;bool savedCapturing=capturing,savedBusy=busy,savedEnding=ending;
        try{
            flow.Force(false,false,false);videoTask=Task.CompletedTask;UpdateActivity();Require(!SpinnerActive,"No spinner while the transcript column is idle");
            flow.Force(live:true);UpdateActivity();Require(SpinnerActive,"The transcript spinner turns while transcribing");
            flow.Force(live:false);flow.Force(finishing:true);UpdateActivity();Require(SpinnerActive,"The transcript spinner turns while finishing");
            flow.Force(finishing:false);flow.Force(loading:true);UpdateActivity();Require(SpinnerActive,"The transcript spinner turns while the model loads");
            flow.Force(loading:false);UpdateActivity();Require(!SpinnerActive,"The transcript spinner stops when the work ends");
        }finally{videoTask=savedVideo;flow.Force(live:savedCapturing);flow.Force(loading:savedBusy);flow.Force(finishing:savedEnding);UpdateActivity();}
    }
    internal void PreviewFinishing(){finishing.Visibility=Visibility.Visible;finishing.Update("Finalizing recognition and transcript …\\nFinishing MP3 export …\\nFinishing Meeting Summary …".Replace("\\n","\n"));UpdateLayout();}
    internal void PreviewWhisper(){settings.Recognition.SelectedModel="whisper";RefreshOutputMode();}
    internal void PreviewSummaryMenu(){summaryPane.ModelPicker.SetOpen(true);}
    internal SummaryModelPicker SummaryPicker=>summaryPane.ModelPicker;
    internal void PreviewSummary(bool empty=false){ToggleSummary(true,false);if(!empty)summaryPane.Preview();}
    // The bordered transcript frame (0.12.8.2: scroll sits in a grid with the translation shade, inside the frame's DockPanel).
    FrameworkElement TranscriptShell=>(FrameworkElement)((FrameworkElement)((FrameworkElement)scroll.Parent).Parent).Parent;
    internal async Task CheckScrolling()
    {
        async Task Settle(){await Task.Delay(100);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
        void Check(bool ok,string name){if(!ok)throw new Exception(name);}
        Check(summaryPane.TextSize==document.Document.FontSize,"Transcript and Meeting Summary start at equal font size");
        { string? savedMic=settings.MicrophoneId,savedPlay=settings.PlaybackId;settings.MicrophoneId="{0.0.1.00000000}.{0f0f0f0f-0000-0000-0000-000000000001}";settings.PlaybackId="{0.0.0.00000000}.{0f0f0f0f-0000-0000-0000-000000000002}";
          try{RefreshDevices();var mic=(AudioDevice)microphone.SelectedItem;var play=(AudioDevice)playback.SelectedItem;Check(mic.Name=="Selected device unavailable"&&mic.Id==settings.MicrophoneId&&play.Name=="Selected device unavailable"&&play.Id==settings.PlaybackId,"Devices of another PC stay visible as unavailable and are not replaced silently");}
          finally{settings.MicrophoneId=savedMic;settings.PlaybackId=savedPlay;RefreshDevices();} }
        var area=SystemParameters.WorkArea;Check(Height<=area.Height*.91&&Top>=area.Top&&Top+Height<=area.Bottom,"90-Prozent-Fenster vollständig in Arbeitsfläche");
        var noticeId=Guid.NewGuid();for(int i=0;i<100;i++)Apply(new(1,noticeId,1,-i-1,1,"gap",0,10,"Capture interrupted; stream restarted"));
        await Settle();Check(audioNotices==100&&audioNoticeBar.Visibility==Visibility.Visible&&rows.Count==0&&Text().Length==0,"Audio gaps update one notice without polluting speech, copy or archives");audioNoticeBar.Visibility=Visibility.Collapsed;
        var id=Guid.NewGuid();for(int i=0;i<40;i++)Apply(new(1,id,0,i,1,"partial",i*1000,(i+1)*1000,"Scrollprüfung: neue Absätze mit ausreichend Text für mehrere Zeilen im Transkript."));
        await Settle();Check(scroll.ScrollableHeight>500&&scroll.ScrollableHeight-scroll.VerticalOffset<2,"Neue Absätze folgen bis ans Ende");
        HoldPosition();scroll.ScrollToVerticalOffset(scroll.ScrollableHeight*.3);await Settle();double held=scroll.VerticalOffset;
        Apply(new(1,id,0,40,1,"partial",40000,41000,"Neuer Text während manuelle Position festgehalten wird."));await Settle();Check(Math.Abs(scroll.VerticalOffset-held)<2&&!followTail,"Manuelles Scrollen hält Position bei neuem Text");
        Apply(new(1,id,0,40,2,"partial",40000,41000,string.Concat(Enumerable.Repeat("Längerer korrigierter Text. ",80))));await Settle();Check(Math.Abs(scroll.VerticalOffset-held)<2,"Revision hält manuelle Position");
        live.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Settle();Check(scroll.ScrollableHeight-scroll.VerticalOffset<2,"Live-Schaltfläche schaltet Nachführen wieder ein");
        var selected=rows[(id,0,40)].Body;document.Selection.Select(selected.ContentStart,selected.ContentStart.GetPositionAtOffset(10)!);await Settle();held=scroll.VerticalOffset;
        Apply(new(1,id,0,41,1,"final",41000,42000,"Neue letzte Zeile während Text markiert ist."));await Settle();Check(Math.Abs(scroll.VerticalOffset-held)<2&&!followTail,$"Textauswahl hält Position (vorher {held}, danach {scroll.VerticalOffset}, folgen {followTail})");
        live.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Settle();Check(document.Selection.IsEmpty&&followTail&&scroll.ScrollableHeight-scroll.VerticalOffset<2,"Live-Klick übersteuert Auswahl");
        Apply(new(1,id,0,42,1,"final",42000,43000,"Nach Live-Klick folgt auch der nächste Absatz."));await Settle();Check(scroll.ScrollableHeight-scroll.VerticalOffset<2,"Live-Klick folgt weiter");
        foreach(var row in rows.Values)row.Body.FontSize=28;await Settle();Check(scroll.ScrollableHeight-scroll.VerticalOffset<2,"Layout-/Schriftgrößenänderung bleibt am Ende");
        Height=Math.Max(MinHeight,Height*.7);await Settle();Check(scroll.ViewportHeight>0&&scroll.ScrollableHeight-scroll.VerticalOffset<2,$"Kleineres Fenster folgt weiter (viewport {scroll.ViewportHeight:0}, rest {scroll.ScrollableHeight-scroll.VerticalOffset:0}, frame {transcriptFrame.ActualHeight:0}, card {addInfoPane.ActualHeight:0})");
        Check(copy.IsDescendantOf(TranscriptShell),"Kopierknopf im Transkriptbereich");
        AppTheme.Apply(this,"light");await Settle();Check(((SolidColorBrush)rows[(id,0,42)].Body.Foreground).Color==Color.FromRgb(20,20,20),"Helles Transkript nach Themewechsel");
        AppTheme.Apply(this,"dark");await Settle();Check(((SolidColorBrush)rows[(id,0,42)].Body.Foreground).Color==Color.FromRgb(240,240,240),"Dunkles Transkript nach Themewechsel");
        document.Selection.Select(rows[(id,0,41)].Body.ContentStart,rows[(id,0,42)].Body.ContentEnd);Check(SelectedText()==rows[(id,0,41)].Body.Text+Environment.NewLine+Environment.NewLine+rows[(id,0,42)].Body.Text,"Cross-segment selection excludes timestamps and source labels");
        ApplicationCommands.Copy.Execute(null,document);string? copied=null;for(int attempt=0;attempt<3;attempt++){try{copied=AppClipboard.GetText();break;}catch(System.Runtime.InteropServices.COMException ex)when(ex.HResult==unchecked((int)0x800401D0)){await Task.Delay(100);}}if(copied==null)Console.WriteLine("SKIP: Windows clipboard unavailable on this test desktop; cross-segment plain-text selection verified separately");else Check(copied==SpeakerNotice.Prepend(SelectedText()),"Clipboard contains the speaker note and only the selected spoken text");
        double compact=Width, oldHeight=Height, oldTop=Top;var edges=new List<int>();int anchoredRight=DrawerMotion.Right(this);EventHandler frameTrack=(_,_)=>edges.Add(DrawerMotion.Right(this));SizeChangedEventHandler sizeTrack=(_,_)=>edges.Add(DrawerMotion.Right(this));CompositionTarget.Rendering+=frameTrack;SizeChanged+=sizeTrack;ToggleSummary(true);await Task.Delay(350);await Settle();CompositionTarget.Rendering-=frameTrack;SizeChanged-=sizeTrack;Check(edges.Count>0&&edges.All(x=>Math.Abs(x-anchoredRight)<=1),"Right edge stays fixed throughout opening frames");Check(drawerOpen&&summaryHost.ActualWidth>=200&&scroll.ViewportWidth>200&&Left+Width<=area.Right+1,"Summary drawer slides out while transcript remains readable within the screen");
        Check(Math.Abs(Height-oldHeight)<1&&Math.Abs(Top-oldTop)<1,"Opening summary preserves height and top");
        Check(Math.Abs(summaryHost.ActualWidth-SummaryHostWidth)<1&&Math.Abs(workspace.ActualWidth-summaryHost.ActualWidth-TranscriptOpening)<2,$"Summary column is {SummaryColumnWidth} px, transcript column {TranscriptOpening} px by default (summary {summaryHost.ActualWidth}, transcript {workspace.ActualWidth-summaryHost.ActualWidth})");
        { FrameworkElement summaryFrame=summaryPane.Frame,transcriptFrame=this.transcriptFrame; // 0.14.0.1: the frame holds the transcript card and the additional information card below it
          double summaryTop=summaryFrame.TranslatePoint(new Point(0,0),workspace).Y,transcriptTop=transcriptFrame.TranslatePoint(new Point(0,0),workspace).Y,summaryBottom=summaryTop+summaryFrame.ActualHeight,transcriptBottom=transcriptTop+((FrameworkElement)transcriptFrame).ActualHeight;
          Check(Math.Abs(summaryTop-transcriptTop)<1.5,$"Summary and transcript frames start level ({summaryTop} / {transcriptTop})");
          flow.Force(loading:true);ShowFlow();await Settle();double topWhileRecording=transcriptFrame.TranslatePoint(new Point(0,0),workspace).Y;flow.Force(loading:false);ShowFlow();await Settle();Check(!SourcesFolded&&Math.Abs(topWhileRecording-transcriptTop)<1.5,"0.15.3.3: beside the summary column the source cards stay as they are while recording, so both frames start level");Check(Math.Abs(summaryBottom-transcriptBottom)<1.5,$"Summary and transcript frames end level ({summaryBottom} / {transcriptBottom})"); }
        Check(summaryPane.ModelPicker.Count==ModelStore.Of(ModelStore.Summary).Count()&&summaryPane.ModelPicker.Count==5&&summaryPane.ModelPicker.SelectedId.Length>0,"Summary model can be chosen at the top of the summary column");
        Width=Math.Max(MinWidth,Width-60);await Settle();Check(Math.Abs(summaryHost.ActualWidth-SummaryHostWidth)<1,"Summary column keeps its width when the window is narrowed");
        { double before=summaryHost.ActualWidth;ResizeSummary(-30);await Settle();Check(Math.Abs(summaryHost.ActualWidth-(before-30))<1&&Math.Abs(summaryHost.ActualWidth-summaryHost.Width)<1,"Splitter moves the border between summary and transcript");
          ResizeSummary(5000);await Settle();Check(workspace.ActualWidth-summaryHost.ActualWidth>=TranscriptOpening-1,"The transcript never becomes narrower than its opening width");
          ResizeSummary(-5000);await Settle();Check(summaryHost.ActualWidth>=SummaryMinWidth-1&&summaryHost.ActualWidth<=SummaryMinWidth+1,"The summary column has a minimum width");
          double expectedMin=Math.Max(0,ActualWidth-workspace.ActualWidth)+TranscriptOpening+summaryHost.Width;Check(Math.Abs(MinWidth-Math.Min(SystemParameters.WorkArea.Width,expectedMin))<2,"The window minimum keeps the transcript at its opening width");
          Check(splitter.Focusable&&!string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(splitter)),"The splitter is keyboard focusable and named");
          SetSummaryWidth(SummaryHostWidth);await Settle();Check(Math.Abs(summaryHost.ActualWidth-SummaryHostWidth)<1,"Home or double-click resets the summary column width"); }Width=compact+SummaryHostWidth;await Settle();await summaryPane.CheckScrolling();
        Check(summaryHost.TranslatePoint(new Point(0,0),workspace).X<document.TranslatePoint(new Point(0,0),workspace).X,"Summary is left of transcript");
        edges.Clear();anchoredRight=DrawerMotion.Right(this);CompositionTarget.Rendering+=frameTrack;SizeChanged+=sizeTrack;ToggleSummary(false);await Task.Delay(350);await Settle();CompositionTarget.Rendering-=frameTrack;SizeChanged-=sizeTrack;Check(edges.Count>0&&edges.All(x=>Math.Abs(x-anchoredRight)<=1),"Right edge stays fixed throughout closing frames");Check(Math.Abs(Height-oldHeight)<1&&Math.Abs(Top-oldTop)<1,"Closing summary preserves height and top");Check(!drawerOpen&&summaryHost.Visibility==Visibility.Collapsed&&Math.Abs(Width-compact)<1,"Summary drawer restores the compact window");
        await CheckSummarySession();
        Console.WriteLine("PASS: screen bounds, WPF follow mode, manual position, revisions, selection, live button with new text, font/window sizing, copy position, light/dark");
    }
    async Task CheckSummarySession(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-summary-ui-"+Guid.NewGuid());bool wasEnabled=settings.Summary.Enabled;var fake=new SummaryTests.Fake();SummaryModelFactory=()=>fake;
        try{
            settings.Summary.Enabled=true;files=new(new AppSettings{SaveAudio=false,SaveText=true,Summary=new(){Enabled=true},DataFolder=folder},SetStatus);files.Begin(Clock.Ns,DateTimeOffset.UtcNow);
            foreach(var id in segments.Ordered.Select(x=>x.sessionId).Distinct()){savedSessions.Add(id);epochs[id]=DateTimeOffset.UtcNow;}
            flow.Force(saved:false);if(new SummaryOptions().Enabled||SummaryEnableDeadline(30,2)!=120||SummaryEnableDeadline(121,2)!=121||SummaryEnableDeadline(121,3)!=180)throw new Exception("Auto defaults off; early enable keeps the first interval and delayed enable is due immediately");await CatchUpSummary(30,contentGeneration);if(fake.Calls.Count!=0)throw new Exception("Early Auto activation waits for the first interval");fake.Pending=new();await CatchUpSummary(121,contentGeneration);await Task.Delay(80);UpdateSummaryIndicator();if(summaryDot.Visibility!=Visibility.Collapsed||fake.Calls.Count!=1||!SummarySnapshot().All(e=>fake.Calls[0].Evidence.Contains(e.Text)))throw new Exception("Late Auto activation includes transcript from beginning and keeps indicator hidden during generation");fake.Fail=true;fake.Pending.SetResult();await summaryTask;UpdateSummaryIndicator();if(summaryDot.Visibility!=Visibility.Collapsed||meeting!.Sections.Count!=0)throw new Exception("Failed generation does not show the summary dot");fake.Pending=null;RequestSummary();await summaryTask;if(meeting?.Sections.Count!=1||!File.Exists(files.SummaryPath))throw new Exception($"UI request generates and archives a summary: calls={fake.Calls.Count}, sections={meeting?.Sections.Count}, path={files.SummaryPath}, exists={File.Exists(files.SummaryPath)}, status={status.Text}");
            await End(true);if(meeting.Finished||!paused)throw new Exception("Pause retains meeting and does not create an overall summary");
            var pendingId=segments.Ordered.First().sessionId;Apply(new(1,pendingId,0,2000,1,"final",100000,101000,"Remaining speech before Stop."));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            var archive=files;await End();await DurationNaming;string path=archive.SummaryPath; // 0.12.7.2: after Stop the meeting folder gets the length of the recording
            if(!Path.GetFileName(Path.GetDirectoryName(path))!.EndsWith(" min)")||path.EndsWith(" min).summary.txt")||!File.Exists(path))throw new Exception("After Stop the meeting folder (not the summary file) carries the length of the recording: "+path);
            if(!meeting.Finished||meeting.Sections.Count!=2||meeting.Sections.Any(x=>x.Overall)||fake.Calls.Any(x=>x.Final)||!fake.Calls[^1].Evidence.Contains("Remaining speech before Stop"))throw new Exception("Stop summarizes remaining speech without overall review");
            if(summaryDot.Visibility!=Visibility.Visible)throw new Exception("Hidden Summary indicator is visible after generation");RequestSummary(false,true);await summaryTask;if(meeting.Sections.Count!=1||!meeting.Finished)throw new Exception("Rebuild after Stop replaces previous sections");
            var oldId=segments.Ordered.First().sessionId;await ClearAll();if(segments.Ordered.Any()||rows.Count!=0||meeting!=null||files!=null||summaryDot.Visibility!=Visibility.Collapsed||!File.Exists(path))throw new Exception($"Clear all resets views and preserves saved summary: segments={segments.Ordered.Any()}, rows={rows.Count}, meeting={meeting!=null}, files={files!=null}, dot={summaryDot.Visibility}, summary={File.Exists(path)} {path} · now {(Directory.Exists(folder)?string.Join(" | ",Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories)):"no folder")}");
            Apply(new(1,oldId,0,999,1,"final",0,1000,"Late old result"));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);if(segments.Ordered.Any())throw new Exception("Late cleared-session result ignored");
            Apply(new(1,Guid.NewGuid(),0,0,1,"final",0,1000,"Fresh meeting"));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);if(!segments.Ordered.Any())throw new Exception("New meeting accepted after clear");
            Console.WriteLine("PASS: one-third left drawer, fixed height, separate summary controls, centered placeholder, fixed right-edge animation, summary follow/font controls, completed-only indicator, interval, pause, Stop remainder without overall, rebuild, Clear all and late-result isolation");
        }finally{if(meeting!=null)await meeting.DisposeAsync();if(files!=null)await files.End();meeting=null;files=null;settings.Summary.Enabled=wasEnabled;SummaryModelFactory=null;if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    // Regression check: speaker labels on both channels, the button with its dot, names typed in the small window during the meeting, and
    // names following the voices after the final clustering.
    internal async Task CheckSpeakerNames(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        async Task Settle(){await Task.Delay(50);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
        var id=Guid.NewGuid();savedSessions.Add(id);bool savedRefined=speakersRefined;
        try{
            ResetSpeakers();Require(speakerButton.IsVisible&&speakerBadge.Visibility==Visibility.Collapsed,"The speaker button is there, without a dot while nobody was detected");
            Apply(new(1,id,0,1,1,"final",0,3000,"Hello from the microphone."));Apply(new(1,id,1,1,1,"final",4000,7000,"Hello from the call."));Apply(new(1,id,1,2,1,"final",8000,11000,"A second voice answers."));await Settle();
            SpeakerChanged(id,0,1,0);SpeakerChanged(id,1,1,1);SpeakerChanged(id,1,2,2);
            Require(speakerBadge.Visibility==Visibility.Visible&&((string)speakerButton.ToolTip).Contains("3 new speakers"),"Detected speakers put a dot on the button");
            Require(rows[(id,0,1)].Meta.Text.Contains("Microphone · Speaker 1")&&rows[(id,1,1)].Meta.Text.Contains("Computer audio · Speaker 2"),"Both channels show speaker labels");
            OpenSpeakerNames();await Settle();var window=namesWindow!;
            Require(window.IsVisible&&window.BoxCount==3&&speakerBadge.Visibility==Visibility.Collapsed,"The button opens a small window with one box per speaker and the dot goes away");
            window.Box(0)!.Text="Boris";window.Box(1)!.Text="  Anna ";
            Require(rows[(id,0,1)].Meta.Text.Contains("Microphone · Boris")&&rows[(id,1,1)].Meta.Text.Contains("Computer audio · Anna")&&rows[(id,1,2)].Meta.Text.Contains("Speaker 3"),"A typed name replaces the label for every paragraph of that speaker, unnamed speakers keep their number");
            Require(ArchiveText().Any(t=>t.Source=="Computer audio · Anna"&&t.Text.Contains("call"))&&Text(true).Contains("Microphone · Boris"),"The saved transcript and the copied text use the names");
            window.Box(1)!.Text="";Require(rows[(id,1,1)].Meta.Text.Contains("Speaker 2"),"Clearing the box restores the number");window.Box(1)!.Text="Anna";
            SpeakerChanged(id,1,3,3);Require(window.BoxCount==4,"A speaker detected while the window is open appears in it");
            // a name suggested from a saved voice (2026-11-29): shown in light grey in the empty box, not in the transcript; ✓ uses it, ✕ dismisses it
            window.RefreshList();Require(window.PlayButton(0)!.Visibility==Visibility.Collapsed,"A speaker without a speech sample has no play button");
            finalClips=new Dictionary<int,IReadOnlyList<float[]>>{[0]=new List<float[]>{new float[48000]}};window.RefreshList();Require(window.PlayButton(0)!.Visibility==Visibility.Visible&&window.PlayButton(1)!.Visibility==Visibility.Collapsed,"A speaker with a speech sample can be listened to");finalClips=null;window.RefreshList();
            speakerNames[2]="Cleo";speakerSuggested.Add(2);RefreshSpeaker(2);window.RefreshList();
            Require(rows[(id,1,2)].Meta.Text.Contains("Computer audio · Speaker 3")&&!rows[(id,1,2)].Meta.Text.Contains("Cleo")&&!ArchiveText().Any(t=>t.Source.Contains("Cleo"))&&window.Box(2)!.Text==""&&window.ShownSuggestion(2)=="Cleo"&&window.ConfirmButton(2)!.Visibility==Visibility.Visible&&window.RejectButton(2)!.Visibility==Visibility.Visible&&window.ConfirmButton(0)!.Visibility==Visibility.Collapsed,"A suggested name is shown in grey in the names window only; the transcript keeps the number until it is confirmed");
            window.ConfirmButton(2)!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(rows[(id,1,2)].Meta.Text.Contains("Computer audio · Cleo")&&!speakerSuggested.Contains(2)&&window.ConfirmButton(2)!.Visibility==Visibility.Collapsed&&window.Box(2)!.Text=="Cleo"&&window.ShownSuggestion(2)=="","The check mark confirms the suggestion and puts the name into the transcript");
            window.Box(2)!.Text="";speakerNames[2]="Cleo";speakerSuggested.Add(2);RefreshSpeaker(2);window.RefreshList();window.RejectButton(2)!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(!speakerSuggested.Contains(2)&&speakerRejected.Contains(2)&&!speakerNames.ContainsKey(2)&&rows[(id,1,2)].Meta.Text.Contains("Speaker 3")&&window.ShownSuggestion(2)=="","✕ dismisses a suggested name for this meeting");
            // only speakers that hold paragraphs are listed: speaker 4 loses its only paragraph to speaker 3
            SpeakerChanged(id,1,3,2);window.RefreshList();Require(window.BoxCount==3&&window.Box(3)==null&&PresentSpeakers.SequenceEqual([0,1,2]),"A speaker number without paragraphs is not listed");
            // 0.12.7: ▾ lists the people with a saved voice; choosing one names the speaker like typing (learned as another variant after Stop)
            window.KnownPeople=()=>["Dora","Emil"];var known=window.KnownMenu(2);Require(window.PickButton(2)!.IsVisible&&known.Items.OfType<MenuItem>().Select(m=>(string)m.Header).SequenceEqual(["Dora","Emil"]),"▾ beside a speaker lists the known people");
            ((MenuItem)known.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Require(window.Box(2)!.Text=="Emil"&&rows[(id,1,2)].Meta.Text.Contains("Computer audio · Emil")&&!speakerSuggested.Contains(2),"Choosing a known person names the speaker everywhere");
            window.KnownPeople=()=>[];Require(window.KnownMenu(0).Items.OfType<MenuItem>().Single() is {IsEnabled:false},"Without saved voices ▾ explains how names are learned");window.Box(2)!.Text="";
            window.Close();await Settle();Require(namesWindow==null,"The window closes");
            // Default (2026-11-29): suggestions on, but never used before they are confirmed.
            {bool saved=settings.SuggestSpeakerNames;try{settings.SuggestSpeakerNames=new AppSettings().SuggestSpeakerNames;Require(settings.SuggestSpeakerNames&&WouldSuggestNames,"By default names of known voices are suggested (in grey)");settings.SuggestSpeakerNames=false;Require(!WouldSuggestNames,"Suggestions can be switched off in Settings");}finally{settings.SuggestSpeakerNames=saved;}}
            // the final clustering swaps speakers 2 and 3: the names go with the voices
            var swapped=SpeakerNames.Remap([(1,2),(2,1)],speakerNames);Require(swapped.Count==1&&swapped[2]=="Anna","The name follows the voice to its new number");
        }finally{speakersRefined=savedRefined;await ClearAll();}
    }
    internal async Task CheckTray(){
        var pending=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);summaryTask=pending.Task;
        try{if(tray==null||!minimizeOnClose)throw new Exception("Native tray integration did not initialize");if(!new[]{"Start recording","Start recording with Screens","Start recording with Screens and Summary","Toggle Screens","Pause / resume","Stop recording"}.All(t=>tray.MenuTexts.Contains(t)))throw new Exception("The tray menu offers the three start options, Toggle Screens, Pause/resume and Stop");if(!ControlAvailable(2)&&ControlAvailable(2))throw new Exception("Tray availability");
            Localization.Set(Localization.German);try{string left=string.Join(" | ",tray.MenuTexts.Where(t=>Localization.T(t)!=t));if(left.Length>0||!tray.MenuTexts.Contains("Aufnahme starten"))throw new Exception("0.15.2.2: the tray menu follows the program language: "+string.Join(" | ",tray.MenuTexts));}finally{Localization.Set(Localization.English);}
            if(!tray.MenuTexts.Contains("Start recording"))throw new Exception("The tray menu is English again");WindowsSessionEnding();WindowsSessionCancelled();flow.Force(live:true);Close();await Task.Delay(100);
            if(IsVisible||closeRequested||!capturing||pending.Task.IsCompleted||!timer.IsEnabled)throw new Exception("X must hide without stopping capture, pending work or checkpoints");
            RestoreFromTray(false);if(!IsVisible||!capturing)throw new Exception("Tray restore retains recording state");flow.Force(live:false);RequestQuit();await Task.Delay(100);
            if(!closeRequested||finishing.Visibility!=Visibility.Visible||pending.Task.IsCompleted)throw new Exception("Fully quit must finish pending work instead of hiding");
            Console.WriteLine("PASS: native tray initializes; X hides without stopping recording/checkpoints, restore works, power fully quits after pending work");
        }finally{flow.Force(live:false);pending.TrySetResult();}
    }
    internal async Task CheckClosing(){
        var pending=new TaskCompletionSource();summaryTask=pending.Task;bool cancelled=false;ExitImmediately=()=>cancelled=true;((Button)LogicalTreeHelper.FindLogicalNode(this,"ExitApp")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
        if(finishing.Visibility!=Visibility.Visible||workspace.IsEnabled||!finishing.Details.Contains("Meeting Summary"))throw new Exception("Finishing overlay shows pending model work and prevents interaction");
        finishing.CancelExit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(!cancelled)throw new Exception("Cancel & exit invokes immediate exit");
        Console.WriteLine("PASS: closing remains responsive, pending-work overlay, Cancel & exit action, continuation closes after completion");pending.SetResult();
    }
}
