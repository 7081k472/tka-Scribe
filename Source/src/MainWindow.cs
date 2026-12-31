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
internal sealed partial class MainWindow : Window
{
    internal static readonly Brush Bg=B("#121212"),Card=B("#1A1A1A"),Line=B("#333333"),Ink=B("#F0F0F0"),Muted=B("#8E8E8E"),Accent=B("#0284C7");
    static Brush B(string color)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    readonly AppSettings settings=AppSettings.Load();
    readonly Button play=IconButton("\uE768","Start"),pause=IconButton("\uE769","Pause / Resume"),stop=IconButton("\uE71A","Stop"),copy=IconButton("\uE8C8","Copy entire transcript"),folder=IconButton("\uE8F1","Open transcript folder"),searchMeetings=IconButton("\uE721","Search all meetings (Ctrl+F)"); // 0.15.3.3: the folder with all recordings has a symbol of its own; the open folder is the current transcript
    readonly CheckBox mic=new(){Content="Microphone",IsChecked=true},loop=new(){Content="Computer audio",IsChecked=true};
    readonly ComboBox microphone=new(),playback=new();
    internal RecognitionPicker RecognitionMenu {get;private set;}=null!;
    readonly Spinner working=new();string? summaryLanguage;
    readonly TextBlock status=new(){Text="Ready · Start begins recording",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12};
    readonly TextBlock state=new(){Text="Ready",Foreground=Muted};
    int audioNotices;readonly TextBlock audioNotice=new(){TextWrapping=TextWrapping.Wrap,FontSize=12};readonly Border audioNoticeBar=new(){Visibility=Visibility.Collapsed,Padding=new Thickness(8),Margin=new Thickness(0,0,0,8),CornerRadius=new CornerRadius(6)};
    readonly TextBlock outputMode=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
    readonly StackPanel transcript=new();readonly ScrollViewer scroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
    readonly Button live=new(){Content="Jump to latest",Padding=new Thickness(8,0,8,0),Height=30};
    readonly TextBlock placeholder=new(){Text="Ready when you are.\n\nChoose your audio sources and start\ntranscribing.",Foreground=Muted,FontSize=14,TextAlignment=TextAlignment.Center,Margin=new Thickness(16,100,16,0)};
    readonly RichTextBox document=new(){IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Dictionary<(Guid,int,long),(Run Body,Run Meta)> rows=new();readonly Segments segments=new();
    readonly HashSet<Guid> savedSessions=new();readonly Dictionary<Guid,DateTimeOffset> epochs=new();
    readonly float[][] levels=[new float[7],new float[7]];readonly LevelMeter[] meters=new LevelMeter[2];internal IReadOnlyList<LevelMeter> SourceMeters=>meters;
    readonly long[] meterTime=new long[2];
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)};
    Engine? engine;SessionFiles? files;bool closing,following=true,internalScroll,followQueued,updatingBodies;double heldOffset;DateTimeOffset currentStart;int ticks;
    readonly SummaryPane summaryPane;readonly Grid workspace=new();readonly Border summaryHost=new(){Width=0,Visibility=Visibility.Collapsed,ClipToBounds=true};
    readonly TextBlock summaryToggleLabel=new(){Text="Summary",FontSize=14,FontWeight=FontWeights.SemiBold};readonly Border summaryDot=new(){Width=8,Height=8,CornerRadius=new CornerRadius(4),Margin=new Thickness(4,0,0,0),Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Center};
    FinishingOverlay finishing=null!;bool closeRequested;string finishStage="Waiting for pending work …";internal Action ExitImmediately=()=>Process.GetCurrentProcess().Kill(); // Kill(true) is not allowed for the own process (crash 2026-11-19); child processes end with their ProcessJob
    readonly FrameworkElement summaryIcon=Iconography.Create("\uE8A5");
    readonly Button summaryToggle=IconButton("\uE8A5","Show / hide Meeting Summary");
    readonly Button transcribeFiles=IconButton("\uE8AA","Transcribe files …\nTranscribe audio or video files with the chosen transcription model.");bool fileDialogOpen;bool fileJob=>fileDialogOpen||filesWindow?.Running==true;
    readonly Button currentFolder=IconButton("\uE8B7","Open the folder of the current transcript");
    readonly Button clearAll=new(){Name="ClearTranscript",Content="AC",Padding=new Thickness(8,4,8,4),Margin=new Thickness(0,0,4,0),ToolTip="AC · Clear all · start a new meeting"};
    readonly TextBox topic=new(){Name="MeetingTopic",FontSize=14,Height=30,MinWidth=60,MaxLength=60,Padding=new Thickness(6,4,6,4),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="Topic for this meeting, appended to the transcript, MP3, summary and screen image folder names (for example: Project Alpha). Applies when recording starts."};
    ScreenRecorder? screens;
    readonly HashSet<Guid> discardedSessions=new();int contentGeneration;bool clearing,settingsOpen;
    readonly Stopwatch meetingTime=new();MeetingSummary? meeting;Task summaryTask=Task.CompletedTask;double nextSummary=120,compactWidth=600;bool drawerOpen,drawerAnimating,skipAutomaticFinal;
    internal Func<ISummaryModel>? SummaryModelFactory;
    TrayController? tray;bool minimizeOnClose,fullyQuit,sessionEnding;Task recoveryTask=Task.CompletedTask;
    string RecordingMode=>settings.SaveAudio?(settings.SaveText?"Audio + text":"Save audio"):(settings.SaveText?"Save text":"No files saved");
    // Design previews show the additional information unfolded (manual screenshots).
    readonly bool previewWindow;
    public MainWindow(bool preview=false,string? theme=null,bool desktopIntegration=false)
    {previewWindow=preview;ProgramLanguage.Set(settings.UiLanguage);
        try{settings.GlossaryTerms=Glossary.Load(settings.GlossaryTerms);}catch(Exception ex){status.Text="Glossary: "+ex.Message;}
        // A settings file that existed but could not be read was kept as a copy (AppSettings.PreserveUnreadable); say so once.
        Loaded+=(_,_)=>{if(AppSettings.LoadWarning is {} loadWarning){SetStatus(loadWarning);AppSettings.LoadWarning=null;}};
        Title="tka-Scribe";var area=SystemParameters.WorkArea;Width=Math.Min(600,area.Width*.9);Height=area.Height*.9;MinWidth=Math.Min(460,area.Width*.9);MinHeight=Math.Min(360,area.Height*.9);Left=area.Left+(area.Width-Width)/2;Top=area.Top+(area.Height-Height)/2;WindowStartupLocation=WindowStartupLocation.Manual;Background=Bg;Foreground=Ink;FontFamily=AppTheme.UiFont;UseLayoutRounding=true;
        AppTheme.Scheme=SchemeOverride??settings.ColorScheme;ApplySchemeVisuals();Microsoft.Win32.SystemEvents.UserPreferenceChanged+=SystemPreferenceChanged;Closed+=(_,_)=>Microsoft.Win32.SystemEvents.UserPreferenceChanged-=SystemPreferenceChanged;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));
        AppTheme.Apply(this,theme??settings.Theme);
        summaryPane=new(settings.Summary,settings.FontSize,id=>{SetStatus("Downloading "+ModelStore.Get(id).Title+" ("+ModelStore.Get(id).Size+") · verified with SHA-256 before use");_=ModelStore.Download(id);});summaryPane.Density(CompactLayout);var hostLayout=new Grid();hostLayout.Children.Add(summaryPane);summaryHost.Child=hostLayout;splitter=new System.Windows.Controls.Primitives.Thumb{Name="ColumnSplitter",Width=12,HorizontalAlignment=HorizontalAlignment.Right,Cursor=System.Windows.Input.Cursors.SizeWE,Focusable=true,IsTabStop=true,ToolTip="Drag to resize the summary column · arrow keys resize · double-click resets"};splitter.SetResourceReference(StyleProperty,"ColumnSplitter");System.Windows.Automation.AutomationProperties.SetName(splitter,"Resize summary column");splitter.DragDelta+=(_,e)=>ResizeSummary(e.HorizontalChange);splitter.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)SetSummaryWidth(SummaryHostWidth);};splitter.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Left){ResizeSummary(-16);e.Handled=true;}else if(e.Key==System.Windows.Input.Key.Right){ResizeSummary(16);e.Handled=true;}else if(e.Key==System.Windows.Input.Key.Home){SetSummaryWidth(SummaryHostWidth);e.Handled=true;}};hostLayout.Children.Add(splitter);summaryPane.AutoChanged+=async on=>await SetAutomaticSummary(on);
        summaryPane.ModelChanged+=SaveSummaryPreferences;ModelStore.Changed+=()=>Dispatcher.BeginInvoke(new Action(()=>summaryPane.RefreshModels()));summaryPane.PreferencesChanged+=()=>{nextSummary=meetingTime.Elapsed.TotalSeconds+settings.Summary.IntervalMinutes*60;SaveSummaryPreferences();};
        summaryPane.Summarize+=()=>{skipAutomaticFinal=false;RequestSummary(false,true);};summaryPane.Cancel+=()=>{if(ending)skipAutomaticFinal=true;meeting?.Cancel();};
        var root=new DockPanel{Background=Bg};var frame=helpLayer=new Grid();Content=frame;frame.Children.Add(root);finishing=new(()=>ExitImmediately());frame.Children.Add(finishing);
        Dense(workspace,false,new Thickness(12),new Thickness(6));workspace.ColumnDefinitions.Add(new(){Width=GridLength.Auto});workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});root.Children.Add(workspace);
        workspace.Children.Add(summaryHost);var main=new DockPanel();Grid.SetColumn(main,1);workspace.Children.Add(main);
        var head=new StackPanel();DockPanel.SetDock(head,Dock.Top);main.Children.Add(head);
        var headerActions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom};DockPanel.SetDock(headerActions,Dock.Right);
        var appHeader=new Border{Name="AppHeader",Height=HeaderHeight,Padding=new Thickness(12,6,12,6)};AppTheme.Bind(appHeader,Border.BackgroundProperty,"HeaderBg");var headerDivider=new Border{Name="HeaderDivider",Height=1};AppTheme.Bind(headerDivider,Border.BackgroundProperty,"HeaderLine");DockPanel.SetDock(headerDivider,Dock.Top);var headerLayout=new DockPanel();appHeader.Child=headerLayout;headerLayout.Children.Add(headerActions);DockPanel.SetDock(appHeader,Dock.Top);root.Children.Insert(0,headerDivider);root.Children.Insert(0,appHeader);
        var brand=new DockPanel{VerticalAlignment=VerticalAlignment.Bottom};var logo=appLogo=new Image{Name="AppLogo",Source=WaveSymbol(),Width=LogoSize,Height=LogoSize,Stretch=Stretch.Uniform,Margin=new Thickness(0),SnapsToDevicePixels=true};System.Windows.Automation.AutomationProperties.SetName(logo,"tka-Scribe logo");var logoButton=new Button{Name="LogoManual",Width=LogoSize,Height=LogoSize,Padding=new Thickness(0),BorderThickness=new Thickness(0),Content=logo,ToolTip="Open manual (F1)"};logoButton.SetResourceReference(StyleProperty,"LogoButton");System.Windows.Automation.AutomationProperties.SetName(logoButton,"Open manual");logoButton.Click+=(_,_)=>ManualWindow.ShowFor(this,logoButton);DockPanel.SetDock(logoButton,Dock.Left);brand.Children.Add(logoButton);headerTrail=headerActions;RecognitionMenu=new(()=>settings.Recognition,SelectRecognitionModel,download:id=>{SetStatus("Downloading "+ModelStore.Get(id).Title+" ("+ModelStore.Get(id).Size+") · verified with SHA-256 before use");_=ModelStore.Download(id);},report:SetStatus){Margin=new Thickness(12,0,12,0),Width=300,HorizontalAlignment=HorizontalAlignment.Left};RecognitionMenu.ChooseLanguages=()=>{if(!RecognitionSelectionLocked&&TinyLanguageWindow.Choose(this,settings,SetStatus)){RefreshOutputMode();}};brand.LastChildFill=false; // the logo stays at the left; no app name beside it: the window title already shows it (design rule, PrecisionUiTests)
headerLayout.Children.Add(brand);RecognitionMenu.Width=double.NaN;RecognitionMenu.Margin=new Thickness(0,0,6,4);
        Button gear=IconButton("\uE713","Settings"),exit=IconButton("\uE7E8","Fully quit application.\nClosing through X only minimizes to tray.");exit.Name="ExitApp";gear.Click+=(_,_)=>Settings(gear);exit.Click+=(_,_)=>RequestQuit();
        transcribeFiles.Name="TranscribeFiles";transcribeFiles.Click+=(_,_)=>TranscribeFilesDialog();folder.Name="OpenTranscripts";searchMeetings.Name="SearchMeetings";searchMeetings.Click+=(_,_)=>OpenSearch();foreach(var button in new[]{folder,searchMeetings,transcribeFiles,gear,exit})button.SetResourceReference(StyleProperty,"HeaderIconButton");var headerTools=ToolGroup("HeaderTools",true,folder,searchMeetings,transcribeFiles,gear,exit);headerTools.VerticalAlignment=VerticalAlignment.Bottom;headerActions.Children.Add(headerTools); // 0.12.7 (user request 2026-12-03): the transcript folder is back in the header, beside the view switch, in both views; the transcript tools keep the folder of the current transcript=new Thickness(0);
        var controls=new DockPanel();Dense(controls,false,new Thickness(0,0,0,8),new Thickness(0,0,0,4));
        head.Children.Add(outputMode);RefreshOutputMode();
        Button smaller=IconButton("\uE8E7","Decrease text size"),larger=IconButton("\uE8E8","Increase text size");
        summaryToggle.MinWidth=112;summaryToggle.Width=double.NaN;summaryToggle.Padding=new Thickness(10,0,10,0);var summaryButtonContent=new Grid{VerticalAlignment=VerticalAlignment.Center};var summaryButtonBody=new StackPanel{Orientation=Orientation.Horizontal};summaryButtonBody.Children.Add(summaryIcon);summaryToggleLabel.Margin=new Thickness(8,0,0,0);summaryToggleLabel.VerticalAlignment=VerticalAlignment.Center;summaryButtonBody.Children.Add(summaryToggleLabel);summaryButtonContent.Children.Add(summaryButtonBody);summaryDot.HorizontalAlignment=HorizontalAlignment.Right;summaryDot.VerticalAlignment=VerticalAlignment.Top;summaryDot.Margin=new Thickness(0);summaryButtonContent.Children.Add(summaryDot);AppTheme.Bind(summaryDot,Border.BackgroundProperty,"Orange");summaryToggle.Content=summaryButtonContent;summaryToggle.Click+=(_,_)=>ToggleSummary();
        var record=new StackPanel{Orientation=Orientation.Horizontal};record.Children.Add(summaryToggle);BuildScreenPicker();record.Children.Add(screenPicker);clearAll.Click+=async(_,_)=>await ClearAll();state.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(record);var stateChip=StateChip();DockPanel.SetDock(stateChip,Dock.Right);controls.Children.Add(stateChip);
        // Order: Summary, Screens, topic field (fills the gap), then Start/Pause/Stop and the status at the right edge.
        var transport=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(4,0,0,0)};transport.Children.Add(play);transportGroup=ToolGroup("TransportTools",false,pause,stop);transportGroup.VerticalAlignment=VerticalAlignment.Center;transport.Children.Add(transportGroup);DockPanel.SetDock(transport,Dock.Right);controls.Children.Add(transport);
        var topicHint=new TextBlock{Text="Topic suffix",FontSize=14,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,4,0),TextTrimming=TextTrimming.CharacterEllipsis};AppTheme.Bind(topicHint,TextBlock.ForegroundProperty,"Muted");var topicField=new Grid{Margin=new Thickness(0,0,4,0)};topic.Padding=new Thickness(6,4,28,4);topicField.Children.Add(topic);topicField.Children.Add(topicHint);
        var clearTopic=new Button{Name="ClearTopic",Content=Iconography.Create("\uE711"),Width=24,Height=24,MinHeight=0,Padding=new Thickness(4),Margin=new Thickness(0,0,2,0),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0),Background=Brushes.Transparent,ToolTip="Clear topic",Visibility=Visibility.Collapsed};clearTopic.SetResourceReference(StyleProperty,"IconButton");clearTopic.Background=Brushes.Transparent;clearTopic.BorderThickness=new Thickness(0);System.Windows.Automation.AutomationProperties.SetName(clearTopic,"Clear topic");
        void TopicClearVisibility()=>clearTopic.Visibility=topic.Text.Length>0&&topic.IsEnabled?Visibility.Visible:Visibility.Collapsed;topic.TextChanged+=(_,_)=>TopicClearVisibility();topic.IsEnabledChanged+=(_,_)=>TopicClearVisibility();clearTopic.Click+=(_,_)=>{topic.Clear();topic.Focus();};topicField.Children.Add(clearTopic);System.Windows.Automation.AutomationProperties.SetName(topic,"Meeting topic, appended to file names");topic.TextChanged+=(_,_)=>topicHint.Visibility=topic.Text.Length==0?Visibility.Visible:Visibility.Collapsed;controls.Children.Add(topicField);head.Children.Add(controls);
        play.SetResourceReference(StyleProperty,"PrimaryButton");play.Width=double.NaN;play.Height=ControlHeight;play.Padding=new Thickness(8,0,12,0);if(play.Content is UIElement playIcon){play.Content=null;var playBody=new StackPanel{Orientation=Orientation.Horizontal};playBody.Children.Add(playIcon);startLabel.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=play});playBody.Children.Add(startLabel);play.Content=playBody;}
        // 0.12: Pause and Stop only while a recording runs or is paused; Start then disappears (paused: it reads "Resume").
        foreach(var b in new[]{play,pause,stop})b.IsEnabledChanged+=(_,_)=>UpdateTransport();UpdateTransport();summaryToggle.Padding=new Thickness(8,0,8,0);/* 0.15.5.2: no padding above and below, else the g of "Zusammenfassung" is cut off */SummaryToggleTint();flow.Changed+=ShowFlow;ShowFlow();
        var sources=new Grid();Dense(sources,false,new Thickness(0,0,0,8),new Thickness(0,0,0,4));sources.ColumnDefinitions.Add(new());sources.ColumnDefinitions.Add(new());
        sources.Children.Add(SourceCard(mic,microphone,0));var other=SourceCard(loop,playback,1);Grid.SetColumn(other,1);sources.Children.Add(other);head.Children.Add(sources);
        var notices=new DockPanel();audioNoticeBar.Child=notices;AppTheme.Bind(audioNoticeBar,Border.BackgroundProperty,"OrangeMuted");AppTheme.Bind(audioNoticeBar,Border.BorderBrushProperty,"Orange");audioNoticeBar.BorderThickness=new Thickness(1);AppTheme.Bind(audioNotice,TextBlock.ForegroundProperty,"AttentionText");var dismiss=IconButton("\uE711","Dismiss audio notice");DockPanel.SetDock(dismiss,Dock.Right);notices.Children.Add(dismiss);notices.Children.Add(audioNotice);dismiss.Click+=(_,_)=>audioNoticeBar.Visibility=Visibility.Collapsed;head.Children.Add(audioNoticeBar);
        var footer=new StackPanel{Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
        // Summary options and transcript controls share one height, and both footers end level, so the two text frames line up.
        void AlignSummary()=>summaryPane.Align(head.ActualHeight,footer.ActualHeight+footer.Margin.Top,footer.Margin.Top);head.SizeChanged+=(_,_)=>AlignSummary();footer.SizeChanged+=(_,_)=>{AlignSummary();PlaceSurface();};alignSummary=AlignSummary;
        // Default layout: transcript column 560 px wide; the summary column adds 270 px when opened.
        Loaded+=(_,_)=>{double wanted=(TranscriptOpening-workspace.ActualWidth)*TextSize.Of(this);Dispatcher.BeginInvoke(new Action(TrackPlacement),DispatcherPriority.ApplicationIdle);if(!drawerOpen&&!placementRestored&&Math.Abs(wanted)>1){Width=Math.Max(MinWidth,Math.Min(area.Width*.96,Width+wanted));Left=area.Left+(area.Width-Width)/2;}Dispatcher.BeginInvoke(new Action(UpdateMinWidth),DispatcherPriority.Loaded);};// Three fields: status top left, background activity (with spinner) bottom left, version bottom right (0.12.8: no clock any more, user request 2026-12-04).
        footer.Children.Add(StatusChips());
        var foot=new Grid();foot.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});foot.ColumnDefinitions.Add(new(){Width=GridLength.Auto});foot.ColumnDefinitions.Add(new(){Width=GridLength.Auto});foot.RowDefinitions.Add(new(){Height=GridLength.Auto});foot.RowDefinitions.Add(new(){Height=GridLength.Auto});
        // 0.14.0.1 (user request 2026-12-09): indented to the model chip above it instead of flush with the window edge (0.14.0.3: to its dot).
        status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;status.VerticalAlignment=VerticalAlignment.Bottom;status.Name="StatusLine";status.Margin=new Thickness(StatusIndent,0,0,0);foot.Children.Add(StatusRow());
        activity.Margin=new Thickness(0,4,0,0);var activityLine=new DockPanel{Margin=new Thickness(StatusIndent,4,0,0)};working.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(working,Dock.Left);activityLine.Children.Add(working);activity.Margin=new Thickness(0);activity.TextTrimming=TextTrimming.CharacterEllipsis;activity.TextWrapping=TextWrapping.NoWrap;activityLine.Children.Add(activity);Grid.SetRow(activityLine,1);foot.Children.Add(activityLine);footer.Children.Add(foot);
        var releaseStamp=new TextBlock{Name="ReleaseStamp",Text=BuildInfo.Display,FontSize=12,FontWeight=FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};var versionLink=versionButton=new Button{Name="VersionChangelog",Content=releaseStamp,BorderThickness=new Thickness(0),Padding=new Thickness(8,0,8,0),Height=24,MinHeight=0,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,ToolTip="View changelog"};versionLink.SetResourceReference(StyleProperty,"IconButton");releaseStamp.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=versionLink});/* tka 1.6.20: grey area on hover, no underline */System.Windows.Automation.AutomationProperties.SetName(versionLink,"Version and build date - view changelog");versionLink.Click+=(_,_)=>{var log=new ChangelogWindow(AppTheme.Mode(this)){Owner=this};WindowPlacement.PlaceNear(log,this,versionLink);log.ShowDialog();};var versionRow=BuildVersionRow(versionLink);Grid.SetRow(versionRow,1);Grid.SetColumn(versionRow,2);foot.Children.Add(versionRow);versionLink.SizeChanged+=(_,_)=>AlignHelper();HelperInFooter(foot);
        var shell=new Border{Name="TranscriptShell",Background=Card,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};Dense(shell,true,new Thickness(NormalShell),new Thickness(CompactShell));transcriptFrame.Children.Add(shell);main.Children.Add(transcriptFrame);
        var field=new DockPanel();shell.Child=field;var label=new DockPanel();Dense(label,false,new Thickness(0,0,0,8),new Thickness(0,0,0,4));DockPanel.SetDock(label,Dock.Top);field.Children.Add(label);
        var textTools=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(textTools,Dock.Right);label.Children.Add(textTools);SetUpSpeakerButton();SetUpTranslation(textTools);SetUpPauses();textTools.Children.Remove(translateToggle);textTools.Children.Add(ToolGroup("TranscriptTools",false,translateToggle,smaller,larger,copy,currentFolder,speakerButton,ClearButton()));// 0.15.3.3 (user request 2026-12-25): shown only while the view does not follow the newest entry, before the tools and with its room kept, so no tool moves.
        live.Name="JumpToLatest";latestTools=LatestGroup("LatestTools",live);latestTools.Margin=new Thickness(0,0,8,0);latestTools.Visibility=Visibility.Hidden;textTools.Children.Insert(0,latestTools);live.Click+=(_,_)=>EnableFollowing();label.Children.Add(AppTheme.Section(new TextBlock{Text="Transcript",VerticalAlignment=VerticalAlignment.Center}));
        BuildTranscriptHost(field);transcript.Children.Add(placeholder);SetUpAdditionalInfo();
        document.Document=new FlowDocument{PagePadding=new Thickness(0),FontFamily=FontFamily,FontSize=settings.FontSize};ResetTranslationTable();
        document.SelectionChanged+=(_,_)=>{if(!document.Selection.IsEmpty)HoldPosition();else RefreshBodies();};
        DataObject.AddCopyingHandler(document,(_,e)=>{e.CancelCommand();string text=SelectedText();if(text.Length>0)try{AppClipboard.SetText(SpeakerNotice.Prepend(text));}catch(Exception ex){SetStatus("Copy failed: "+ex.Message);}});
        AppTheme.Bind(document,RichTextBox.SelectionBrushProperty,"Selection");
        scroll.ScrollChanged+=(_,e)=>{
            if(!ReferenceEquals(e.OriginalSource,scroll)||internalScroll)return;
            if(e.ExtentHeightChange!=0||e.ViewportHeightChange!=0){
                if(followTail)FollowLatest();else RestorePosition();return;
            }
            if(!followTail&&e.VerticalChange!=0){heldOffset=scroll.VerticalOffset;if(scroll.ScrollableHeight-scroll.VerticalOffset<=1&&document.Selection.IsEmpty){followTail=true;FollowLatest();}}
        };
        scroll.PreviewMouseWheel+=(_,e)=>{if(e.Delta>0)ScrollAway();};
        scroll.AddHandler(FrameworkElement.RequestBringIntoViewEvent,new RequestBringIntoViewEventHandler((_,e)=>{if(!followTail)e.Handled=true;}),true);
        scroll.PreviewKeyDown+=(_,e)=>{if(e.Key is System.Windows.Input.Key.Up or System.Windows.Input.Key.PageUp or System.Windows.Input.Key.Home)ScrollAway();if(e.Key==System.Windows.Input.Key.End){EnableFollowing();e.Handled=true;}};
        scroll.PreviewMouseLeftButtonDown+=(_,e)=>{DependencyObject? source=e.OriginalSource as DependencyObject;while(source!=null){if(source is System.Windows.Controls.Primitives.ScrollBar){HoldPosition();break;}source=source is Visual?VisualTreeHelper.GetParent(source):LogicalTreeHelper.GetParent(source);}};
        RefreshDevices();
        play.Click+=async(_,_)=>{if(DictationActive){SetStatus("Finish the dictation first");return;}if(fileJob){SetStatus("Files are being transcribed · wait until they are done or cancel them first");return;}await Begin(paused);};stop.Click+=async(_,_)=>{userStop=true;try{await End();}finally{userStop=false;}};pause.Click+=async(_,_)=>{if(paused)await Begin(true);else await End(true);};
        copy.Click+=(_,_)=>{try{string text=Text();if(text.Length>0){AppClipboard.SetText(SpeakerNotice.Prepend(text));SetStatus("Transcript copied · with the note on speaker recognition at the top");}else SetStatus("No transcript yet.");}catch(Exception ex){SetStatus("Copy failed: "+ex.Message);}};
        currentFolder.Click+=(_,_)=>OpenCurrentFolder();folder.Click+=(_,_)=>{try{string path=files?.Folder.Length>0?files.Folder:settings.ArchiveFolder;Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}catch(Exception ex){SetStatus(ex.Message);}};
        smaller.Click+=(_,_)=>ResizeText(-2);larger.Click+=(_,_)=>ResizeText(2);
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.F&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control){e.Handled=true;OpenSearch();}else if(e.Key==System.Windows.Input.Key.F1){e.Handled=true;ManualWindow.ShowFor(this,logoButton);}else if(e.Key==System.Windows.Input.Key.OemComma&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control){e.Handled=true;Settings(gear);}else if(e.Key==System.Windows.Input.Key.Z&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control&&System.Windows.Input.Keyboard.FocusedElement is not TextBox)e.Handled=UndoOffered();};
        timer.Tick+=(_,_)=>{UpdateTransport();RecognitionMenu.SetLocked(RecognitionSelectionLocked);if(engine?.Failed==true){if(engine.AudioOnly&&capturing){if(state.Text!="● Audio only"){state.Text="● Audio only";state.ToolTip="Recognition stopped; the audio recording goes on without transcript";AppTheme.Bind(state,TextBlock.ForegroundProperty,"AttentionText");}}else{flow.Lost();meetingTime.Stop();state.Text="Error";AppTheme.Bind(state,TextBlock.ForegroundProperty,"ErrorText");}}for(int s=0;s<2;s++){if(!preview&&Clock.Ns-Interlocked.Read(ref meterTime[s])>250_000_000)for(int i=0;i<7;i++)levels[s][i]*=.75f;meters[s].Set(levels[s]);}if(++ticks%10==0){FlushPauses(false);files?.TranscriptLater(ArchiveText());UpdateActivity();ReconcileTranslation();SaveTranslation();UpdateBacklog();WatchSafety();if(capturing)files?.Pulse(Clock.Ns);tray?.Status(capturing?"Recording":paused?"Paused":ending||closeRequested?"Finishing":!recoveryTask.IsCompleted?"Recovering audio":"Ready");if(capturing&&!settingsOpen&&!clearing&&!closeRequested&&settings.Summary.Enabled&&meetingTime.Elapsed.TotalSeconds>=nextSummary&&summaryTask.IsCompleted)RequestSummary();}UpdateSummaryIndicator();summaryPane.Tick(capturing,!summaryTask.IsCompleted,meeting?.Finished==true,TimeSpan.FromSeconds(Math.Max(0,nextSummary-meetingTime.Elapsed.TotalSeconds)));if(followTail)FollowLatest();};timer.Start();
        Closing+=async(_,e)=>{if(closing)return;SavePlacement();if(sessionEnding){timer.Stop();tray?.Dispose();return;}e.Cancel=true;if(minimizeOnClose&&!fullyQuit){HideToTray();return;}if(closeRequested)return;closeRequested=true;ClosePage();drawerAnimating=false;BeginAnimation(DrawerProgressProperty,null);translationAnimating=false;BeginAnimation(TranslationProgressProperty,null);finishing.Visibility=Visibility.Visible;workspace.IsEnabled=false;UpdateFinishing();try{while(busy||ending||clearing){UpdateFinishing();await Task.Delay(50);}if(engine!=null||paused)await End();if(files!=null)await files.End();UpdateFinishing();await summaryTask;await recoveryTask;finishStage="Encoding screen video …";UpdateFinishing();await videoTask;await DurationNaming;if(files!=null)await files.TextsWritten();finishStage="Releasing local models …";UpdateFinishing();await DisposeTranslation();if(meeting!=null)await meeting.DisposeAsync();}catch(Exception ex){finishing.Update("Could not finish: "+ex.Message);}finally{closing=true;timer.Stop();screens?.Dispose();tray?.Dispose();_ = Dispatcher.BeginInvoke(new Action(Close));}};
        if(desktopIntegration){SetUpSafety();StartUpdateChecks();minimizeOnClose=true;rememberPlacement=true;AddThumbButtons();WatchGraphics();SourceInitialized+=(_,_)=>{placementRestored=WindowPlacement.Restore(new System.Windows.Interop.WindowInteropHelper(this).Handle,settings.Window);if(placementRestored&&settings.Window!.Maximized&&!KeepMaximizedForLater())WindowState=WindowState.Maximized;};LocationChanged+=(_,_)=>TrackPlacement();SizeChanged+=(_,_)=>TrackPlacement();Loaded+=(_,_)=>{SetUpTaskbar();Localization.Changed+=TranslateTaskbar;Closed+=(_,_)=>Localization.Changed-=TranslateTaskbar;try{tray=new TrayController(this,()=>RestoreFromTray(),RequestQuit,RemoteControl,ControlAvailable,()=>ScreensOn);}catch(Exception ex){minimizeOnClose=false;SetStatus("Tray is unavailable; X will fully quit: "+ex.Message);}recoveryTask=RecoverPrevious();SetUpDictation();};}
        // 0.12.8.2 (user request 2026-12-04): opening the translation never narrows the summary column (its options would wrap and cut off Rebuild all);
        // the window grows instead, and only the transcript at its opening width limits the summary column here.
        workspace.SizeChanged+=(_,_)=>{if(drawerOpen&&!drawerAnimating&&!translationAnimating){double high=Math.Max(SummaryMinWidth,workspace.ActualWidth-TranscriptOpening);summaryHost.Width=Math.Clamp(double.IsNaN(summaryHost.Width)?SummaryHostWidth:summaryHost.Width,SummaryMinWidth,high);}};
        Spacing.Set(CompactLayout);SetUpModes(head,brand,headerActions,record,topicField,versionLink,foot,sources,appHeader,preview);SetUpWindowLayout(new(root,appHeader,headerDivider,headerActions,brand,logoButton,headerTools,gear,exit,(StackPanel)versionRow,foot,shell,footer));
        if(preview){currentStart=DateTimeOffset.UtcNow;state.Text="Design preview";Apply(new(1,Guid.Empty,0,0,1,"final",0,4000,"Today we are discussing the next steps for the project."));Apply(new(1,Guid.Empty,1,1,1,"partial",5000,9000,"The next milestone is the release. Let's review the remaining questions."));levels[0]=[.2f,.6f,.8f,.5f,.7f,.4f,.2f];levels[1]=[.5f,.8f,.6f,.9f,.7f,.3f,.2f];}
    }
    Border SourceCard(CheckBox check,ComboBox selection,int source)
    {
        var panel=new StackPanel();var header=new DockPanel{Margin=new Thickness(0,0,0,4)};int side=source;var meter=meters[source]=new LevelMeter{Live=()=>levels[side],Margin=new Thickness(0,-3,0,-3)}; /* 24 high in a row of 18: the row keeps its height */ DockPanel.SetDock(meter,Dock.Right);header.Children.Add(meter);
        check.FontSize=14;check.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(check);panel.Children.Add(header);
        var device=new TextBlock{FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(8,0,8,0),Visibility=Visibility.Collapsed};AppTheme.Bind(device,TextBlock.ForegroundProperty,"Muted");header.Children.Add(device);selection.FontSize=14;selection.Height=30;panel.Children.Add(selection);
        System.Windows.Automation.AutomationProperties.SetName(selection,source==0?"Microphone selection":"Computer audio selection");
        var card=new Border{Name=source==0?"MicrophoneCard":"ComputerAudioCard",Background=Card,CornerRadius=new CornerRadius(6),BorderBrush=Line,BorderThickness=new Thickness(1),Child=panel};Dense(card,true,new Thickness(16),new Thickness(12,8,12,8));Dense(card,false,new Thickness(source==0?0:8,0,source==0?8:0,0),new Thickness(source==0?0:4,0,source==0?4:0,0));sourceCards[source]=new(card,header,check,selection,device);return card;
    }
    internal void RefreshDevices(){
        AudioDevice[] m,p;try{m=AudioDevice.List(false);p=AudioDevice.List(true);}catch{m=p=[new("Windows default device",null)];}
        if(settings.MicrophoneId!=null&&!m.Any(d=>d.Id==settings.MicrophoneId))m=m.Append(new("Selected device unavailable",settings.MicrophoneId)).ToArray();
        if(settings.PlaybackId!=null&&!p.Any(d=>d.Id==settings.PlaybackId))p=p.Append(new("Selected device unavailable",settings.PlaybackId)).ToArray();
        microphone.ItemsSource=m;playback.ItemsSource=p;microphone.SelectedItem=m.First(d=>d.Id==settings.MicrophoneId);playback.SelectedItem=p.First(d=>d.Id==settings.PlaybackId);
    }
    Transcript? transcriptContent;Transcript TranscriptContent=>transcriptContent??=new(segments,id=>epochs.GetValueOrDefault(id,currentStart),SourceLabel);
    IReadOnlyList<RecordedText> ArchiveText()=>TranscriptContent.Entries(savedSessions,TranscriptInfo(true));
    internal void HideToTray(){if(!minimizeOnClose)return;RecognitionMenu.SetOpen(false);Hide();}
    // Commands from the taskbar jump list (right click on the taskbar button): 1 start, 2 pause/resume, 3 stop. They use the buttons, so every rule of the buttons applies.
    // Transcribes audio and video files in a window of its own. Not while a recording runs: both would compete for the recognizer.
    void TranscribeFilesDialog(){
        if(SheetLayout){OpenFilesPage();return;}
        if(fileJob)return;if(engine!=null||paused||busy||ending||capturing){SetStatus("Stop the recording first · files are transcribed with the same transcription model");return;}
        if(!ModelStore.Installed(settings.Recognition.SelectedModel)){SetStatus(Models.Name(settings.Recognition.SelectedModel)+" is not installed · download it from the Transcription chip in the status bar");return;}
        var dialog=new FileTranscriptionWindow(settings,AppTheme.Mode(this)){Owner=this};WindowPlacement.PlaceNear(dialog,this,transcribeFiles);fileDialogOpen=true;
        try{dialog.Loaded+=(_,_)=>{if(dialog.Files.Count==0){var pick=new Microsoft.Win32.OpenFileDialog{Title=Localization.T("Choose audio or video files"),Multiselect=true,Filter=FileTranscriber.DialogFilter};if(pick.ShowDialog(dialog)==true)dialog.Add(pick.FileNames);}};dialog.ShowDialog();}
        finally{fileDialogOpen=false;}
    }
    // Opens the folder of the transcript part being recorded (or the last one); before any recording the transcript folder itself.
    internal void OpenSearch(){if(!workspace.IsEnabled)return;if(SheetLayout)OpenSearchPage();else MeetingSearchWindow.ShowFor(this,settings,searchMeetings.IsVisible?searchMeetings:null);}
    void OpenCurrentFolder(){
        try{
            string root=files?.Folder.Length>0?files.Folder:settings.ArchiveFolder;string path=files?.CurrentPartFolder??"";
            if(path.Length==0||!Directory.Exists(path)){path=root;SetStatus("No recording in this view yet · opened the transcript folder");}
            Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }catch(Exception ex){SetStatus(ex.Message);}
    }
    internal void RestoreFromTray(bool activate=true){if(closing)return;Show();if(WindowState==WindowState.Minimized)WindowState=Restored();RefreshRendering();if(activate)Activate();}
    internal void RequestQuit(){fullyQuit=true;if(!IsVisible||WindowState==WindowState.Minimized)RestoreFromTray();ClosePage();foreach(Window child in OwnedWindows.Cast<Window>().ToArray())child.Close();Close();}
    internal void WindowsSessionEnding(){sessionEnding=true;try{files?.EmergencyFlush();}catch(Exception fault){Faults.Note("recording headers at Windows shutdown",fault);}}
    internal void WindowsSessionCancelled(){sessionEnding=false;}
    // Also where recordings go when the transcript folder cannot be written (0.15.3.1).
    async Task RecoverPrevious(){foreach(string place in new[]{settings.ArchiveFolder,SessionFiles.FallbackFolder}.Distinct(StringComparer.OrdinalIgnoreCase))try{await SessionFiles.Recover(place,SetStatus);}catch(Exception ex){SetStatus("Previous recording recovery: "+ex.Message);}}
    void ResizeText(int delta){settings.FontSize=Math.Clamp(settings.FontSize+delta,12,32);foreach(var r in rows.Values)r.Body.FontSize=settings.FontSize;ResizeTranslation();try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}}
    void SetStatus(string text)=>Dispatcher.InvokeAsync(()=>{status.Text=text;status.ToolTip=text;});
    public string Text(bool onlyCurrent=false)=>TranscriptContent.Copy(onlyCurrent?savedSessions:null,TranscriptInfo(onlyCurrent));
    DateTimeOffset Stamp(TranscriptEvent e)=>TranscriptContent.At(e.sessionId,e.startMs);
    void Apply(TranscriptEvent e)=>Dispatcher.InvokeAsync(()=>{
        if(discardedSessions.Contains(e.sessionId))return;if(e.kind=="status"){SetStatus(e.text);return;}
        if(e.kind=="gap"){NotePauseGap(e);audioNotices++;audioNotice.Text=$"Audio notices ({audioNotices}) · {(e.streamId==0?"Microphone":"Computer audio")}: {e.text}";audioNoticeBar.Visibility=Visibility.Visible;return;}
        if(e.kind is not ("partial" or "final"))return;if(string.IsNullOrWhiteSpace(e.text)&&!rows.ContainsKey((e.sessionId,e.streamId,e.segmentId)))return;
        if(!segments.Apply(e))return;speakerTracker?.Submit(e);if(!epochs.ContainsKey(e.sessionId))epochs[e.sessionId]=currentStart;
        transcript.Children.Remove(placeholder);if(!transcript.Children.Contains(document))transcript.Children.Add(document);
        var key=(e.sessionId,e.streamId,e.segmentId);
        if(!rows.TryGetValue(key,out var row)){
            var meta=new Run{FontFamily=AppTheme.UiFont,FontSize=12,Foreground=Muted};Typography.SetNumeralAlignment(meta,FontNumeralAlignment.Tabular);var body=new Run{Foreground=Ink,FontSize=settings.FontSize};
            var item=new Paragraph{Margin=new Thickness(0,4,0,8)};item.Inlines.Add(meta);item.Inlines.Add(new LineBreak());item.Inlines.Add(body);row=(body,meta);rows[key]=row;
            var next=segments.Ordered.SkipWhile(x=>(x.sessionId,x.streamId,x.segmentId)!=key).Skip(1).FirstOrDefault(x=>rows.ContainsKey((x.sessionId,x.streamId,x.segmentId)));
            var line=NewTranslationLine(key,item);if(next!=null)InsertTranslationLine(line,(next.sessionId,next.streamId,next.segmentId));else AddTranslationLine(line);OrderAddInfoMarks();
        }
        row.Meta.Text=Localization.T(MetaText(e));
        if(document.Selection.IsEmpty&&row.Body.Text!=e.text)row.Body.Text=e.text;row.Body.Foreground=e.kind=="partial"||e.streamId==NoteStream?Muted:Ink;if(e.streamId==NoteStream)row.Body.FontStyle=FontStyles.Italic;TranslationEvent(key,e);FollowLatest();
    });
    void RefreshBodies(){if(updatingBodies)return;updatingBodies=true;try{foreach(var e in segments.Ordered)if(rows.TryGetValue((e.sessionId,e.streamId,e.segmentId),out var row)&&row.Body.Text!=e.text)row.Body.Text=e.text;RefreshTranslationBodies();}finally{updatingBodies=false;}}
    string SelectedText(){var parts=new List<string>();foreach(var e in segments.Ordered){var body=rows[(e.sessionId,e.streamId,e.segmentId)].Body;var start=document.Selection.Start.CompareTo(body.ContentStart)>0?document.Selection.Start:body.ContentStart;var end=document.Selection.End.CompareTo(body.ContentEnd)<0?document.Selection.End:body.ContentEnd;if(start.CompareTo(end)<0)parts.Add(new TextRange(start,end).Text);}return string.Join(Environment.NewLine+Environment.NewLine,parts);}
    static DrawingImage WaveSymbol()=>Iconography.Logo();
    Image? appLogo;internal static string? SchemeOverride;
    // Background work in the footer: transcription, summary, video encoding and screen text reading, with the elapsed or queued amount.
    readonly TextBlock activity=new(){Name="ActivityText",FontSize=12,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0),TextTrimming=TextTrimming.CharacterEllipsis,Visibility=Visibility.Collapsed};
    internal string ActivityText(){
        var parts=new List<string>();
        if(ending)parts.Add("Finishing recording");else if(busy)parts.Add("Loading model");
        else if(capturing)parts.Add("Transcribing "+meetingTime.Elapsed.ToString(meetingTime.Elapsed.TotalHours>=1?@"h\:mm\:ss":@"m\:ss"));else if(paused)parts.Add("Paused "+meetingTime.Elapsed.ToString(meetingTime.Elapsed.TotalHours>=1?@"h\:mm\:ss":@"m\:ss"));
        if(!summaryTask.IsCompleted)parts.Add("Summary running");
        if(translationOpen&&tLoad!=null)parts.Add("Loading translation model");else if(translationOpen&&(tQueue.Count>0||tWorker!=null))parts.Add("Translating"+(translator!=null?" · "+translator.Device:"")+(tQueue.Count>0?$" ({tQueue.Count} left)":""));
        if(!videoTask.IsCompleted)parts.Add(ScreenVideo.Activity??"Encoding video");
        if(ocr is {Pending:>0} reading)parts.Add($"Reading screen text ({reading.Pending} left)");
        return string.Join(" · ",parts);
    }
    // The spinner in the transcript footer turns while this column is busy (loading, transcribing, finishing, video, screen text).
    internal bool TranscriptWorking()=>ending||busy||capturing||!videoTask.IsCompleted||ocr is {Pending:>0};
    internal bool SpinnerActive=>working.Active;
    internal void UpdateActivity(){working.Active=TranscriptWorking();UpdateTaskbarOverlay();UpdateExtrasNote();accuracyChoice.IsEnabled=!RecognitionSelectionLocked;string text=ActivityText();if(activity.Text!=text&&activity.Text!=Localization.T(text)){activity.Text=text;activity.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;activity.ToolTip=text.Length==0?null:text;}}System.Windows.Controls.Primitives.Thumb splitter=null!;
    // The screenshots of the finished recording are encoded into H.265 videos in the background (one per transcript part).
    Task videoTask=Task.CompletedTask;
    void StartScreenVideo(ScreenShot[]? shots,SessionFiles archive,DateTimeOffset endUtc){
        if(!settings.Screenshots.Video||shots==null||shots.Length==0||archive.Folder.Length==0)return;
        var previous=videoTask;var parts=archive.PartStarts();string folder=archive.MeetingFolder;int crf=settings.Screenshots.VideoQuality;
        bool deleteAfter=settings.Screenshots.DeleteAfterVideo;var reading=ocr;
        videoTask=Task.Run(async()=>{try{
            await previous;var made=await ScreenVideo.Export(shots,parts,folder,endUtc,crf,SetStatus,CancellationToken.None);
            // Optional clean-up: only after the video exists and the text of these images has been read (the summary uses that text).
            if(deleteAfter&&made.Length>0){
                bool textDone=reading==null||reading.Complete(TimeSpan.FromMinutes(10));
                if(!textDone)SetStatus("Screen images kept · text recognition was still running");
                else if(made.Length<Enumerable.Range(0,parts.Length).Count(i=>ScreenVideo.PartShots(shots,parts,i).Count>0))SetStatus("Screen images kept · not every part got its video"); // 0.12.7.2: one folder per meeting, so the images go only when every video exists
                else ScreenVideo.DeleteScreenshots(shots,folder,made[0],SetStatus);
            }
        }catch(Exception ex){SetStatus("Screen video skipped · "+ex.Message+" · screen images are kept");}finally{ScreenVideo.Activity=null;}});
    }
    // Programme icon and in-app logo follow the colour scheme (A blue/orange, B petrol/amber). The EXE icon is static (B).
    void ApplySchemeVisuals(){
        try{Icon=overlayShown?RecordingIcon():SchemeIcon();}catch(Exception fault){Faults.Note("program icon",fault);}
        if(appLogo!=null)appLogo.Source=WaveSymbol();
    }
    internal void SchemeChanged()=>ApplySchemeVisuals();
    // In "Windows setting" mode a change of the system light/dark preference applies at once, without recreating the window or touching a running recording.
    void SystemPreferenceChanged(object? sender,Microsoft.Win32.UserPreferenceChangedEventArgs e){if(e.Category is Microsoft.Win32.UserPreferenceCategory.Accessibility or Microsoft.Win32.UserPreferenceCategory.General)Dispatcher.BeginInvoke(new Action(()=>{if(closing||Math.Abs(TextSize.Scale-TextSize.Of(this))<.001)return;TextSize.RefreshAll();Dispatcher.BeginInvoke(new Action(UpdateMinWidth),DispatcherPriority.Loaded);}));if(e.Category is not (Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color or Microsoft.Win32.UserPreferenceCategory.VisualStyle))return;Dispatcher.BeginInvoke(new Action(()=>{if(settings.Theme=="system"&&!settingsOpen&&!closing){AppTheme.Apply(this,"system");RecognitionMenu.Refresh();}}));}
    void EnableFollowing(){document.Selection.Select(document.Document.ContentEnd,document.Document.ContentEnd);RefreshBodies();followTail=true;FollowLatest();}
    void FollowLatest(){if(!followTail||followQueued)return;followQueued=true;Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>{followQueued=false;if(!followTail)return;internalScroll=true;try{scroll.UpdateLayout();scroll.ScrollToVerticalOffset(scroll.ExtentHeight);scroll.UpdateLayout();heldOffset=scroll.VerticalOffset;}finally{internalScroll=false;}}));}
    void RestorePosition(){Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>{if(followTail)return;internalScroll=true;try{scroll.ScrollToVerticalOffset(heldOffset);scroll.UpdateLayout();}finally{internalScroll=false;}}));}
    void HoldPosition(){followTail=false;heldOffset=scroll.VerticalOffset;}
    // The wheel or the keys upwards; a transcript that fits the frame completely goes on following.
    void ScrollAway(){if(scroll.ScrollableHeight>0)HoldPosition();}
    Border? latestTools;
    bool followTail{get=>following;set{
        if(following==value)return;following=value;if(latestTools==null)return;
        if(value&&live.IsKeyboardFocused)document.Focus();latestTools.Visibility=value?Visibility.Hidden:Visibility.Visible;
    }}
    bool RecognitionSelectionLocked=>engine!=null||paused||busy||ending||clearing||closeRequested||settingsOpen;
    bool SelectRecognitionModel(string id){
        if(RecognitionSelectionLocked)return false;string previous=settings.Recognition.SelectedModel;
        try{settings.Recognition.Select(id);settings.Save();RefreshOutputMode();SetStatus("Next recording · "+ModelCatalog.Get(id).ExactName+" · Saved parameters retained");return true;}
        catch(Exception ex){settings.Recognition.SelectedModel=previous;SetStatus("Could not select model: "+ex.Message);return false;}
    }
    void RefreshOutputMode(){outputMode.Text=Models.Translates(settings.Recognition.SelectedModel)?"Automatic English translation · "+(settings.Recognition.SelectedModel=="whisper-base"?"Whisper Base":"Whisper Medium")+" · Source language: automatic":"Original-language transcript · Automatic language detection";if(engine!=null)outputMode.Text+=" · "+engine.PerformanceDescription;outputMode.Foreground=Muted;RecognitionMenu.Refresh();RefreshAccuracy();}
    internal string TopicText{get=>topic.Text;set=>topic.Text=value;}
    internal async Task ClearAll(){
        if(clearing||busy||ending)return;clearing=true;clearAll.IsEnabled=false;
        try{
            skipAutomaticFinal=true;skipTranslationDrain=true;meeting?.Cancel();try{if(engine!=null||paused)await End();}finally{skipTranslationDrain=false;}await summaryTask;
            if(meeting!=null)await meeting.DisposeAsync();meeting=null;if(files!=null)await files.End();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);contentGeneration++;
            foreach(var id in savedSessions.Concat(segments.Ordered.Select(e=>e.sessionId)))discardedSessions.Add(id);
            audioNotices=0;audioNoticeBar.Visibility=Visibility.Collapsed;savedSessions.Clear();epochs.Clear();segments.Clear();rows.Clear();document.Selection.Select(document.Document.ContentStart,document.Document.ContentStart);document.Document.Blocks.Clear();ResetTranslationTable();transcript.Children.Clear();transcript.Children.Add(placeholder);summaryLanguage=null;summaryPane.Reset();
            files=null;ForgetUndo();ClearAddInfo();ResetSpeakers();screens?.Dispose();screens=null;ocr?.Dispose();ocr=null;usedScreenText.Clear();topic.Text="";UpdateSummaryIndicator();meetingTime.Reset();nextSummary=settings.Summary.IntervalMinutes*60;summaryTask=Task.CompletedTask;flow.Reset();skipAutomaticFinal=false;followTail=true;state.Text="Ready";state.Foreground=Muted;SetStatus("Ready for a new meeting · Saved recordings kept");
        }finally{clearing=false;clearAll.IsEnabled=true;}
    }
    void UpdateFinishing(){if(finishing==null||!closeRequested)return;finishing.Update((busy?"Loading transcription model …":finishStage)+(!summaryTask.IsCompleted?"\nFinishing Meeting Summary …":"")+(!recoveryTask.IsCompleted?"\nRecovering unfinished audio …":"")+(!videoTask.IsCompleted?"\nEncoding screen video (H.265) …":""));}
    // page: a page of the settings to show first (Scribe Helper's "Go to setting", 0.12.8.3); otherwise General.
    internal void Settings(FrameworkElement? anchor=null,int? page=null){
        if(settingsWindow!=null){if(page is int other)settingsWindow.SelectTab(other);return;}
        try{settings.GlossaryTerms=Glossary.Load(settings.GlossaryTerms);}catch(Exception ex){SetStatus("Glossary: "+ex.Message);return;}
        var dialog=new SettingsWindow(settings,engine!=null||paused||busy||ending||!summaryTask.IsCompleted,summaryBusy:!summaryTask.IsCompleted,simpleView:simple){Owner=this};settingsOpen=true;shortcutBoxes=DictationController.WhileSettingsOpen(dictation);
        if(SheetLayout){OpenSettingsPage(dialog);if(page is int first)dialog.SelectTab(first);return;}
        WindowPlacement.PlaceNear(dialog,this,anchor);if(page is int shown)dialog.Loaded+=(_,_)=>dialog.SelectTab(shown);bool applied=false;
        try{applied=dialog.ShowDialog()==true;}finally{SettingsClosed(applied);}
    }
    IDisposable? shortcutBoxes;
    // After the settings, applied or not: what they showed at once (scheme, spacing, window layout) goes back to what is saved.
    void SettingsClosed(bool applied){
        try{if(applied){try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}RefreshDevices();RefreshOutputMode();}}
        finally{settingsOpen=false;DictationSettingsChanged();shortcutBoxes?.Dispose();shortcutBoxes=null;}
        AppTheme.Scheme=settings.ColorScheme;AppTheme.Apply(this,settings.Theme);SchemeChanged();ApplyDensity();RecognitionMenu.Refresh();summaryPane.RefreshModels();UpdateSpeakerButton();SetWindowLayout(WindowLayoutOverride??settings.WindowLayout);
    }
    internal static Button IconButton(string glyph,string tooltip){var b=new Button{Content=Iconography.Create(glyph),Width=30,Height=30,Padding=new Thickness(6),BorderThickness=new Thickness(2),Margin=new Thickness(0,0,4,0),ToolTip=tooltip};ToolTipService.SetShowOnDisabled(b,true);b.SetResourceReference(StyleProperty,"IconButton");System.Windows.Automation.AutomationProperties.SetName(b,tooltip);return b;}
    // 0.12.9.8 (user decision 2026-12-07): every control is 30 high; icon buttons inside a tool bar are 26 so the bar (padding 2) is 30 too.
    internal const double ControlHeight=30,GroupButtonHeight=26;
    // 0.12.9.17 (user request 2026-12-08): the logo is a quarter smaller (48 → 36), still at the left and bottom edge; the header is 12 lower.
    internal const double LogoSize=36,HeaderHeight=48;
    // 0.12.9.17 (user request 2026-12-08): "Jump to latest" as high as the tool bar before it, in its own bar set apart by 8, with the text
    // size, weight and colour of the "AC" button (12 SemiBold, the icon button colour) instead of the accent label colour.
    internal static Border LatestGroup(string name,Button button,string label="Jump to latest"){
        button.SetResourceReference(StyleProperty,"IconButton");button.Content=new TextBlock{Text=label,FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        button.Padding=new Thickness(8,0,8,0);button.ClearValue(HeightProperty);button.ClearValue(WidthProperty);System.Windows.Automation.AutomationProperties.SetName(button,"Jump to latest");
        var group=ToolGroup(name,false,button);group.Margin=new Thickness(8,0,0,0);group.VerticalAlignment=VerticalAlignment.Center;return group;
    }
    // 0.12.9 (user choice 2026-12-06, design variants A+C+D): related icon tools share one tinted bar instead of a frame each.
    internal static Border ToolGroup(string name,bool header,params Button[] buttons){
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<buttons.Length;i++){buttons[i].Margin=new Thickness(0,0,i==buttons.Length-1?0:4,0);if(buttons[i].Height==30){buttons[i].Width=28;buttons[i].Padding=new Thickness(5,4,5,4);}else buttons[i].Padding=new Thickness(buttons[i].Padding.Left,0,buttons[i].Padding.Right,0);buttons[i].Height=GroupButtonHeight;buttons[i].MinHeight=0;row.Children.Add(buttons[i]);}
        var group=new Border{Name=name,CornerRadius=new CornerRadius(8),Padding=new Thickness(2),Child=row};AppTheme.Bind(group,Border.BackgroundProperty,header?"HeaderGroup":"ToolGroup");return group;
    }
    // 0.12.9 (design variant D): a live state ("● Live", "● Audio only") is a tinted attention chip; Ready, Paused and the rest stay plain text.
    internal Border StateChipForTest=>(Border)state.Parent;
    internal static bool Live(string state)=>state.StartsWith('●')||state=="Recording";
    Border StateChip(){
        var chip=new Border{Name="StateChip",Child=state,CornerRadius=new CornerRadius(12),Padding=new Thickness(8,2,8,2),Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        void Tint(){if(Live(state.Text))AppTheme.Bind(chip,Border.BackgroundProperty,"OrangeMuted");else chip.Background=Brushes.Transparent;}
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock)).AddValueChanged(state,(_,_)=>Tint());Tint();return chip;
    }
    // 0.12.9: the Summary button is a soft tinted button; while the summary column is open it carries the accent tint like other tools that are on.
    void SummaryToggleTint(){Iconography.Fill(summaryIcon,drawerOpen);AppTheme.Bind(summaryToggle,BackgroundProperty,drawerOpen?"Selection":"ToolGroup");if(drawerOpen)AppTheme.Bind(summaryToggle,ForegroundProperty,"AccentLabel");else summaryToggle.ClearValue(ForegroundProperty);}
    internal const string Styles=PrecisionStyles.Xaml;
}
