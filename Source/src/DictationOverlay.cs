using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
namespace TkaScribe;

// The small pill at the bottom of the screen during a dictation: the audio visualizer of the main window (with a red dot while the
// microphone records) and the running text, then the state (transcribing, rewriting)
// and, after the prompt shortcut, the menu of saved prompts and the countdown before pasting, in the same place. The ✕ cancels the
// dictation in every phase. It never takes the focus, so the text goes into the program that is in front.
// 2026-12-01: no drop shadow (it was cut off at the window edge and looked like a rectangular frame around the pill).
internal sealed class DictationOverlay : Window
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    // Windows 11 draws its own thin border, rounded corners and shadow around every top-level window, also a transparent one: that was the
    // rectangular frame around the pill (2026-12-02). They are switched off for this window.
    internal static bool KeepWindowFrameForTest;
    internal static void NoWindowFrame(IntPtr handle){
        if(KeepWindowFrameForTest)return;
        int none=unchecked((int)0xFFFFFFFE),square=1,disabled=1;
        try{DwmSetWindowAttribute(handle,34,ref none,4);DwmSetWindowAttribute(handle,33,ref square,4);DwmSetWindowAttribute(handle,2,ref disabled,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
    }
    [DllImport("user32.dll")] internal static extern bool EnableWindow(IntPtr window,bool on);
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr window);
    const int WmEnable=0x000A;
    const int ExStyle=-20,NoActivate=0x08000000,ToolWindow=0x80,TopmostStyle=0x8;
    // 0.12.7.3 (user request 2026-12-03): the same audio visualizer as in the main window (LevelMeter: seven frequency bands) instead of the
    // scrolling bars of 0.12.2–0.12.7; while the microphone really records, a small red dot on the left replaces the word "Recording".
    // 0.12.8.2 (user request 2026-12-04): only the bars, no grey background behind them.
    readonly LevelMeter meter=new(plain:true){Name="DictationMeter",Margin=new Thickness(0,0,10,0)};
    readonly Ellipse dot=new(){Name="DictationRecordingDot",Width=10,Height=10,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
    readonly System.Windows.Threading.DispatcherTimer meterTimer;
    internal LevelMeter Meter=>meter;internal bool RecordingDotShown=>dot.Visibility==Visibility.Visible;internal Brush RecordingDotFill=>dot.Fill;
    readonly TextBlock text=new(){Name="DictationText",FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,MaxWidth=320};
    readonly TextBlock state=new(){Name="DictationState",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,6,0)};
    readonly StackPanel menu=new(){Name="DictationMenu",Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
    readonly TextBlock result=new(){Name="DictationResult",FontSize=14,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0),MaxHeight=180,Visibility=Visibility.Collapsed};
    readonly DockPanel countdown=new(){Name="DictationCountdown",Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
    readonly TextBlock countdownNumber=new(){Name="DictationCountdownNumber",FontSize=20,FontWeight=FontWeights.SemiBold,Width=34,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,10,0)};
    internal string ShownCountdownNumber=>countdown.Visibility==Visibility.Visible?countdownNumber.Text:"";
    readonly TextBlock countdownText=new(){FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap},countdownHint=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
    readonly Button close=new(){Name="DictationCancel",Content=Iconography.Create("",ButtonIcon),Width=ButtonSize,Height=ButtonSize,Padding=new Thickness(0),Margin=new Thickness(ButtonGap,0,0,0),Focusable=false,VerticalAlignment=VerticalAlignment.Center,ToolTip="Cancel this dictation (Esc) · nothing is pasted"};
    // ⏎ (2026-12-02): finishes instead of cancelling, like the send button of a chat input: ends the recording, pastes the text without a prompt in the menu, pastes at once in the countdown.
    readonly Button finish=new(){Name="DictationFinish",Content=Iconography.Create("",ButtonIcon),Width=ButtonSize,Height=ButtonSize,Padding=new Thickness(0),Margin=new Thickness(ButtonGap,0,0,0),Focusable=false,VerticalAlignment=VerticalAlignment.Center,ToolTip="Finish: stop and use the text (the shortcut does the same)"};
    // 0.12.9.17 (user request 2026-12-08): the three round buttons are the same size, side by side with a small gap (✕ overlapped ✎ before),
    // without a ring, with the line icons of the app (18 px instead of 13 pt text symbols).
    internal const double ButtonSize=30,ButtonIcon=18,ButtonGap=6;
    internal event Action? Finished;
    internal Button FinishButton=>finish;
    // 0.12.3: a third button in a plain dictation: stop and choose a prompt from the menu instead of pasting the text as it is.
    readonly Button prompts=new(){Name="DictationPrompts",Content=Iconography.Create("",ButtonIcon),Width=ButtonSize,Height=ButtonSize,Padding=new Thickness(0),Margin=new Thickness(ButtonGap,0,0,0),Focusable=false,VerticalAlignment=VerticalAlignment.Center,ToolTip="Stop and choose a prompt (rewrite as an e-mail, bullet points, …)",Visibility=Visibility.Collapsed};
    internal event Action? PromptsChosen;
    internal Button PromptsButton=>prompts;
    // 0.12.3: progress while the summary model writes: the share of the expected length and the estimated time left.
    readonly System.Windows.Controls.ProgressBar progress=new(){Name="DictationProgress",Height=4,Minimum=0,Maximum=1,Margin=new Thickness(0,6,0,0),Visibility=Visibility.Collapsed};
    internal System.Windows.Controls.ProgressBar ProgressBar=>progress;
    Action<int>? chosen;
    // ✕ or Esc: the controller cancels the dictation.
    internal event Action? Cancelled;
    internal IReadOnlyList<Button> MenuButtons=>menu.Children.OfType<Button>().ToArray();
    internal Button CancelButton=>close;
    internal string ShownText=>text.Text;internal string ShownState=>state.Text;internal string ShownResult=>result.Text;internal bool MenuVisible=>menu.Visibility==Visibility.Visible;
    internal string ShownCountdown=>countdown.Visibility==Visibility.Visible?countdownText.Text:"";internal string ShownTarget=>countdown.Visibility==Visibility.Visible?countdownHint.Text:"";
    internal DictationOverlay(string theme){
        Title="tka-Scribe dictation";WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;
        SizeToContent=SizeToContent.WidthAndHeight;ResizeMode=ResizeMode.NoResize;FontFamily=AppTheme.UiFont;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);Background=Brushes.Transparent;
        var pill=new Border{Name="DictationPill",CornerRadius=new CornerRadius(22),BorderThickness=new Thickness(1),Padding=new Thickness(16,8,10,8),MinWidth=260,MaxWidth=460};
        AppTheme.Bind(pill,Border.BackgroundProperty,"Card");AppTheme.Bind(pill,Border.BorderBrushProperty,"Line");
        AppTheme.Bind(dot,Shape.FillProperty,"Signal");System.Windows.Automation.AutomationProperties.SetName(dot,"Recording");dot.ToolTip="Recording";
        meterTimer=new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(100),System.Windows.Threading.DispatcherPriority.Render,(_,_)=>meter.Tick(),Dispatcher);
        AppTheme.Bind(text,TextBlock.ForegroundProperty,"Ink");AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");AppTheme.Bind(result,TextBlock.ForegroundProperty,"Ink");
        AppTheme.Bind(countdownText,TextBlock.ForegroundProperty,"AttentionText");AppTheme.Bind(countdownHint,TextBlock.ForegroundProperty,"Muted");AppTheme.Bind(countdownNumber,TextBlock.ForegroundProperty,"AttentionText");DockPanel.SetDock(countdownNumber,Dock.Left);countdown.Children.Add(countdownNumber);var countdownLines=new StackPanel{VerticalAlignment=VerticalAlignment.Center};countdownLines.Children.Add(countdownText);countdownLines.Children.Add(countdownHint);countdown.Children.Add(countdownLines);
        close.SetResourceReference(StyleProperty,"IconButton");close.BorderThickness=new Thickness(0);close.Background=Brushes.Transparent;AppTheme.Bind(close,Control.ForegroundProperty,"Muted");AppTheme.Bind(prompts,Control.ForegroundProperty,"Muted");AppTheme.Bind(finish,Control.ForegroundProperty,"AccentText");System.Windows.Automation.AutomationProperties.SetName(close,"Cancel dictation");close.Click+=(_,_)=>Cancelled?.Invoke();
        close.Width=ButtonSize;close.Height=ButtonSize;close.Template=Round(false);finish.Template=Round(true);prompts.Template=Round(false);System.Windows.Automation.AutomationProperties.SetName(prompts,"Stop and choose a prompt");prompts.Click+=(_,_)=>PromptsChosen?.Invoke();
        progress.BorderThickness=new Thickness(0);AppTheme.Bind(progress,Control.ForegroundProperty,"Accent");AppTheme.Bind(progress,Control.BackgroundProperty,"Line");System.Windows.Automation.AutomationProperties.SetName(progress,"Progress of the prompt");System.Windows.Automation.AutomationProperties.SetName(finish,"Finish dictation");finish.Click+=(_,_)=>Finished?.Invoke();
        var line=new DockPanel();DockPanel.SetDock(dot,Dock.Left);line.Children.Add(dot);DockPanel.SetDock(meter,Dock.Left);line.Children.Add(meter);DockPanel.SetDock(finish,Dock.Right);line.Children.Add(finish);DockPanel.SetDock(prompts,Dock.Right);line.Children.Add(prompts);DockPanel.SetDock(close,Dock.Right);line.Children.Add(close);DockPanel.SetDock(state,Dock.Right);line.Children.Add(state);line.Children.Add(text);
        var stack=new StackPanel();stack.Children.Add(line);stack.Children.Add(progress);stack.Children.Add(result);stack.Children.Add(menu);stack.Children.Add(countdown);pill.Child=stack;Content=pill;
        SourceInitialized+=(_,_)=>{var handle=new WindowInteropHelper(this).Handle;SetWindowLong(handle,ExStyle,GetWindowLong(handle,ExStyle)|NoActivate|ToolWindow|TopmostStyle);NoWindowFrame(handle);
            // A modal dialog (Settings) disables every other window of the program; this one stays usable, so its buttons work meanwhile.
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr w,int message,IntPtr on,IntPtr l,ref bool handled)=>{if(message==WmEnable&&on==IntPtr.Zero)EnableWindow(handle,true);return IntPtr.Zero;});};
        SizeChanged+=(_,_)=>Place();IsVisibleChanged+=(_,_)=>{if(IsVisible)meterTimer.Start();else meterTimer.Stop();Follow(IsVisible);};
    }
    // Round buttons for ✕, ✎ and ⏎: ⏎ filled in the action colour (the main step), the others on the field grey; no ring (0.12.9.17).
    static ControlTemplate Round(bool primary){
        var t=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border),"Circle");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(ButtonSize/2));border.SetValue(Border.BorderThicknessProperty,new Thickness(0));
        border.SetResourceReference(Border.BackgroundProperty,primary?"Navy":"Control");
        var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(content);t.VisualTree=border;
        if(!primary){var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("ToolHover"),"Circle"));t.Triggers.Add(hover);}
        return t;
    }
    // 0.12.2: while it is shown, the window checks five times a second whether the mouse pointer is on another screen and moves there at once
    // (before, it only moved when its size changed, often many seconds later).
    System.Windows.Threading.DispatcherTimer? follow;System.Windows.Forms.Screen? placedOn;
    void Follow(bool on){
        if(PreviewOnly||FixedPosition){return;}
        if(!on){follow?.Stop();return;}
        follow??=new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(200),System.Windows.Threading.DispatcherPriority.Background,(_,_)=>{if(IsVisible&&ScreenChanged())Place();},Dispatcher);follow.Start();
    }
    internal bool ScreenChanged(){try{var now=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);return placedOn==null||now.DeviceName!=placedOn.DeviceName;}catch(Exception){return false;}}
    // Bottom centre of the screen with the mouse pointer, above the taskbar.
    // Tests that need a fixed spot (the frame check) place the window themselves.
    internal bool FixedPosition;
    internal void Place(){
        if(FixedPosition||warming||revealing)return;
        try{
            var point=System.Windows.Forms.Cursor.Position;var screen=System.Windows.Forms.Screen.FromPoint(point);var area=screen.WorkingArea;placedOn=screen;
            var source=PresentationSource.FromVisual(this);double sx=source?.CompositionTarget?.TransformFromDevice.M11??1,sy=source?.CompositionTarget?.TransformFromDevice.M22??1;
            double width=ActualWidth>0?ActualWidth:300,height=ActualHeight>0?ActualHeight:60;
            Left=area.Left*sx+(area.Width*sx-width)/2;Top=area.Bottom*sy-height-24;
        }catch(Exception fault){Faults.Note("dictation window position",fault);}
    }
    // Design previews fill the window without showing it.
    internal bool PreviewOnly;
    // 0.12.8.4: placed before it is shown, so it appears in its place at once.
    // 0.12.9.17 (user report 2026-12-08: the window sometimes appeared half, cut off on the right, with text of the last time): a transparent
    // window that sizes to its content showed its last picture in the old size and place first; only then was the new content measured. It is
    // now shown invisible, measured and placed, and faded in on the next frame.
    // 0.12.9.20 (user report 2026-12-08: after Ctrl+Space the window flashed up, vanished and came only a moment later): a layered window
    // shows the picture it had when it was hidden as soon as it is shown again, before WPF draws the new one. It is now shown off-screen,
    // drawn there invisibly, and only moved into place and made visible after that first frame.
    internal int Reveals {get;private set;}internal bool Revealing=>revealing;internal Point ShownFirstAt {get;private set;}
    bool revealing;
    internal void ShowAt(){
        if(PreviewOnly)return;
        if(!IsVisible){
            revealing=true;Opacity=0;if(!FixedPosition){Left=-32000;Top=-32000;}Show();ShownFirstAt=new Point(Left,Top);UpdateLayout();Reveals++;
            Dispatcher.BeginInvoke(new Action(()=>{revealing=false;if(!IsVisible)return;Place();Opacity=1;}),System.Windows.Threading.DispatcherPriority.Loaded);return;
        }
        UpdateLayout();Place();
    }
    // 0.12.8.4 (user request 2026-12-04, no felt delay): shown once far off-screen and hidden again before anything is drawn, so the first
    // dictation does not wait for the first layout and the first showing of the window.
    bool warming;internal int WarmUps {get;private set;}
    internal void WarmUp(){
        if(PreviewOnly||IsVisible)return;double left=Left,top=Top;warming=true;
        try{Left=-32000;Top=-32000;Show();UpdateLayout();Hide();WarmUps++;}catch(Exception fault){Faults.Note("dictation window preparation",fault);}
        finally{warming=false;if(!double.IsNaN(left))Left=left;if(!double.IsNaN(top))Top=top;}
    }
    internal void Progress(double? share){progress.Visibility=Visibility.Visible;progress.IsIndeterminate=share==null;if(share is double s)progress.Value=Math.Clamp(s,0,1);}
    internal void HideProgress(){progress.Visibility=Visibility.Collapsed;progress.IsIndeterminate=false;}
    // Start of a dictation: the visualizer and the start label ("Starting microphone …") in place of the text.
    // 0.12.9.20 (user report 2026-12-08: "Listening …" stood next to "Starting microphone …", although nothing was recorded yet): until the
    // microphone delivers audio the window says only that it starts; "Listening …" and the recording dot follow together (Live).
    internal const string ListeningText="Listening …";string? starting;
    internal void Recording(string label){HideProgress();menu.Visibility=Visibility.Collapsed;result.Visibility=Visibility.Collapsed;countdown.Visibility=Visibility.Collapsed;meter.Visibility=Visibility.Visible;dot.Visibility=Visibility.Collapsed;close.Visibility=Visibility.Visible;finish.Visibility=Visibility.Visible;state.Text="";starting=label.Length>0?label:null;if(text.Text.Length==0)text.Text=starting??ListeningText;ShowAt();}
    // The microphone records: the recording dot on the left and "Listening …" (until text is recognized); other states ("Loading model …", notices) stay words.
    internal void Live(){dot.Visibility=Visibility.Visible;meter.Visibility=Visibility.Visible;state.Text="";if(starting!=null&&text.Text==starting)text.Text=ListeningText;starting=null;}
    internal bool Starting=>starting!=null;
    // New frequency bands of the microphone (Spectrum.Measure, as in the main window).
    internal void Level(IReadOnlyList<float> bands)=>meter.Set(bands);
    internal void Text(string value){value=value.Trim();text.Text=value.Length==0?starting??ListeningText:value.Length>70?"… "+value[^68..]:value;}
    internal void State(string value,bool showBars=false){state.Text=value;dot.Visibility=Visibility.Collapsed;meter.Visibility=showBars?Visibility.Visible:Visibility.Collapsed;if(!showBars)meter.Clear();}
    // Message in place of the text, e.g. why a dictation cannot start; no ✕ (nothing to cancel).
    internal void Message(string value){HideProgress();prompts.Visibility=Visibility.Collapsed;menu.Visibility=Visibility.Collapsed;result.Visibility=Visibility.Collapsed;countdown.Visibility=Visibility.Collapsed;close.Visibility=Visibility.Collapsed;finish.Visibility=Visibility.Collapsed;State("");starting=null;text.Text=value;ShowAt();}
    // The prompt menu: "1 …" to "6 …" and "0 Paste text without a prompt"; ✕ or Esc cancels. The choice is reported once.
    internal void Menu(string dictation,IReadOnlyList<DictationPrompt> prompts,Action<int> choose){
        chosen=choose;HideProgress();this.prompts.Visibility=Visibility.Collapsed;menu.Children.Clear();State("Choose a prompt");text.Text=dictation.Length>70?dictation[..67]+" …":dictation;close.Visibility=Visibility.Visible;finish.Visibility=Visibility.Visible;
        Button Entry(string key,string label,int index){
            var button=new Button{Name="DictationPrompt"+key,HorizontalContentAlignment=HorizontalAlignment.Left,Height=30,Margin=new Thickness(0,0,0,4),Padding=new Thickness(10,0,10,0),Focusable=false,ToolTip=index>=0?prompts[index].Text:"Paste the recognized text as it is"};
            var row=new DockPanel{Width=360,LastChildFill=true};var k=new TextBlock{Text=key,FontFamily=AppTheme.UiFont,FontSize=12,Width=18,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(k,TextBlock.ForegroundProperty,"Accent");row.Children.Add(k);row.Children.Add(new TextBlock{Text=label,FontSize=14,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});button.Content=row;button.FontWeight=FontWeights.Normal;
            System.Windows.Automation.AutomationProperties.SetName(button,label);button.Click+=(_,_)=>Choose(index);menu.Children.Add(button);return button;
        }
        for(int i=0;i<prompts.Count;i++)Entry((i+1).ToString(),prompts[i].Name,i);
        Entry("0","Paste text without a prompt",-1);
        var hint=new TextBlock{Text="Click or press 1–"+prompts.Count+" · 0 pastes the text · ✕ or Esc cancels",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");menu.Children.Add(hint);
        menu.Visibility=Visibility.Visible;result.Visibility=Visibility.Collapsed;countdown.Visibility=Visibility.Collapsed;ShowAt();
    }
    internal void Choose(int index){var action=chosen;chosen=null;if(action==null)return;menu.Visibility=Visibility.Collapsed;action(index);}
    internal bool Choosing=>chosen!=null;
    internal void Result(string value){result.Text=value;result.Visibility=value.Length>0?Visibility.Visible:Visibility.Collapsed;ShowAt();}
    // Countdown before pasting: seconds left and where the text will go (the window in front when it ends).
    internal void Countdown(int seconds,string destination){
        countdown.Visibility=Visibility.Visible;close.Visibility=Visibility.Visible;finish.Visibility=Visibility.Visible;HideProgress();State("");
        countdownNumber.Text=seconds.ToString();countdownText.Text=$"Pastes in {seconds} s → {destination}";countdownHint.Text="Click into the place where the text belongs · Enter pastes now · ✕ or Esc keeps it in the clipboard";ShowAt();
    }
    internal void Reset(bool hide){chosen=null;HideProgress();prompts.Visibility=Visibility.Collapsed;menu.Children.Clear();menu.Visibility=Visibility.Collapsed;result.Text="";result.Visibility=Visibility.Collapsed;countdown.Visibility=Visibility.Collapsed;text.Text="";starting=null;dot.Visibility=Visibility.Collapsed;meter.Clear();if(hide)Hide();}
    protected override void OnPreviewKeyDown(KeyEventArgs e){if(e.Key==Key.Escape){Cancelled?.Invoke();e.Handled=true;}base.OnPreviewKeyDown(e);}
}
