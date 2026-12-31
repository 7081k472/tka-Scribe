using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
namespace TkaScribe;
internal sealed class SummaryPane : Border
{
    readonly ComboBox language=new(){MinWidth=90,Height=30};readonly TextBox interval=new(){Width=40,Height=30,VerticalContentAlignment=VerticalAlignment.Center};
    readonly TextBlock state=new(){Text="Local summaries · Ready",TextWrapping=TextWrapping.Wrap,FontSize=12},countdown=new(){FontFamily=AppTheme.UiFont,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
    readonly Button now=new(){Content="Rebuild all",Padding=new Thickness(8,4,8,4),ToolTip="Replaces earlier summaries · uses the full transcript.\nSummarizes the complete transcript so far; after success all earlier displayed and saved summary sections are replaced."},cancel=new(){Content="Cancel",Padding=new Thickness(8,4,8,4),Visibility=Visibility.Collapsed};
    readonly RichTextBox text=new(){IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Button latest=new(){Content="Jump to latest",Padding=new Thickness(8,4,8,4)};
    readonly TextBlock empty=new(){Text="Your meeting summaries will appear here.\n\nChoose the language and interval above.",FontSize=14,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16)};
    readonly Border summaryField=new();readonly Grid body=new();
    readonly System.Windows.Controls.Primitives.ToggleButton auto=new(){Name="SummaryAuto",Content="Off",Margin=new Thickness(0,0,8,0),ToolTip="Automatic meeting summaries: On = a summary is written after every interval, Off = only Rebuild all (default). Switch on at any time to include the transcript from the beginning; after the first interval the summary catches up immediately."};
    readonly Spinner spinner=new();readonly TextBlock modelWarning=new(){Text="No model selected · Summary is not possible. Download a model and choose it in the chip below.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6),Visibility=Visibility.Collapsed};
    SummaryModelPicker picker=null!;readonly SummaryOptions options;bool busyNow;Border optionsCard=null!,stateHost=null!;bool initializing=true,following=true,internalScroll;Border? latestTools;
    // 0.15.3.3: the button shows only while the summary does not follow its newest section (its room stays, so nothing moves).
    bool follow{get=>following;set{following=value;if(latestTools==null)return;if(value&&latest.IsKeyboardFocused)text.Focus();latestTools.Visibility=value||displayed.Length==0?Visibility.Hidden:Visibility.Visible;}}
    SummarySection[] displayed=[];
    // Lets the window make the option card as tall as the transcript controls above its text frame,
    // and the status line as tall as the transcript footer, so both frames start and end level.
    internal void Align(double top,double bottom,double gap){
        if(top>0)optionsCard.Height=Math.Max(0,top-optionsCard.Margin.Bottom);
        if(bottom>0){stateHost.Height=bottom;stateHost.Padding=new Thickness(0,gap,0,0);columnLine.Margin=new Thickness(0,0,-12,bottom);}
    }
    internal double StateBottom(Visual to)=>state.IsVisible?state.TranslatePoint(new Point(0,state.ActualHeight),(UIElement)to).Y:double.NaN;
    internal SummaryModelPicker ModelPicker=>picker;internal FrameworkElement Frame=>summaryField;internal System.Windows.Controls.Primitives.ToggleButton AutoSwitch=>auto;
    // Called after a download/delete or a change in Settings; leaves an open drop-down alone.
    internal void RefreshModels(){if(!picker.Menu.IsOpen)picker.Refresh();}
    internal void SetAuto(bool on){initializing=true;try{auto.IsChecked=on;auto.Content=on?"On":"Off";}finally{initializing=false;}}
    internal double TextSize=>text.Document.FontSize;
    // 0.14.0.0: the compact layout of the main window (MainWindow.Density) also narrows the spacing of this column.
    StackPanel summaryHeader;
    // flat: in the window layout "Sheet" both parts lie on the page without cards; a line sets the column apart. It ends above the model and status
    // lines, which stand below the page (0.15.6.0).
    readonly Border columnLine=new(){Name="ColumnLine",Width=1,HorizontalAlignment=HorizontalAlignment.Right,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    internal void Density(bool compact,bool flat=false){
        Margin=new Thickness(0,0,compact?6:12,0);optionsCard.Padding=compact?new Thickness(8,4,8,4):new Thickness(12,8,12,8);optionsCard.Margin=new Thickness(0,0,0,compact?4:8);
        summaryField.Padding=new Thickness(compact?MainWindow.CompactShell:MainWindow.NormalShell);summaryHeader.Margin=new Thickness(0,0,0,compact?4:8);
        optionsCard.BorderThickness=summaryField.BorderThickness=new Thickness(flat?0:1);columnLine.Visibility=flat?Visibility.Visible:Visibility.Collapsed;Padding=new Thickness(0,0,flat?12:0,0);
        if(flat){optionsCard.Padding=new Thickness(0);summaryField.Padding=new Thickness(0,Spacing.Map(8),0,0);}
    }
    public event Action? PreferencesChanged;public event Action? ModelChanged;public event Action<bool>? AutoChanged;public event Action? Summarize;public event Action? Cancel;
    public SummaryPane(SummaryOptions options,double fontSize=16,Action<string>? download=null){
        this.options=options;options.Normalize();summaryHeader=null!;Background=Brushes.Transparent;Margin=new Thickness(0,0,12,0);ClipToBounds=true;
        var root=new DockPanel();var layers=new Grid();layers.Children.Add(root);columnLine.Background=MainWindow.Line;layers.Children.Add(columnLine);Child=layers;
        var settingsBody=new StackPanel();optionsCard=new Border{Child=settingsBody,Background=MainWindow.Card,BorderBrush=MainWindow.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,8),ClipToBounds=true};var settingsCard=optionsCard;DockPanel.SetDock(settingsCard,Dock.Top);root.Children.Add(settingsCard);
        // The pane is toggled with the Summary button next to it, so there is no separate hide button here.
        var settingsTitle=new DockPanel{Margin=new Thickness(0,0,0,2)};auto.MinHeight=22;auto.SetResourceReference(StyleProperty,"SwitchToggle");auto.Margin=new Thickness(0);auto.IsChecked=options.Enabled;System.Windows.Automation.AutomationProperties.SetName(auto,"Automatic meeting summaries");DockPanel.SetDock(auto,Dock.Right);settingsTitle.Children.Add(auto);auto.Checked+=(_,_)=>{auto.Content="On";if(!initializing)AutoChanged?.Invoke(true);};auto.Unchecked+=(_,_)=>{auto.Content="Off";if(!initializing)AutoChanged?.Invoke(false);};auto.Content=options.Enabled?"On":"Off";settingsTitle.Children.Add(AppTheme.Section(new TextBlock{Text="Summary options",VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,8,0)}));/* 0.15.1.3: never under the switch (German is longer) */settingsBody.Children.Add(settingsTitle);
        var controls=new WrapPanel{Margin=new Thickness(0,0,0,4)};
        language.ItemsSource=new object[]{SummaryLanguages.Recording,new Separator()}.Concat(SummaryLanguages.All.Skip(1)).ToArray();language.SelectedItem=options.Language;DefaultMark.Apply(language,x=>Equals(x,SummaryLanguages.Recording));language.Margin=new Thickness(0,0,8,2);language.ToolTip="Summary language · Auto = the language in which most of the meeting is spoken · Applies to the next summary or Rebuild all";controls.Children.Add(language);
        controls.Children.Add(new TextBlock{Text="Every",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Foreground=MainWindow.Muted,Margin=new Thickness(0,0,4,4)});
        interval.Text=options.IntervalMinutes.ToString("0.##",CultureInfo.InvariantCulture);interval.ToolTip="Interval in minutes (0.5–30). Press Enter or leave the field to apply. Processing adds delay.";interval.Margin=new Thickness(0,0,4,4);controls.Children.Add(interval);
        controls.Children.Add(new TextBlock{Text="min",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Foreground=MainWindow.Muted,Margin=new Thickness(0,0,8,4)});settingsBody.Children.Add(controls);
        picker=new SummaryModelPicker(()=>options.Model,package=>{options.Model=package.Files[0].Name;ModelChanged?.Invoke();Status("Summary model: "+package.Title);return true;},download,Status){Margin=new Thickness(0,0,6,10),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};picker.OpenButton.Name="StatusSummaryModel";picker.Menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Top;settingsBody.Children.Add(modelWarning);AppTheme.Bind(modelWarning,TextBlock.ForegroundProperty,"AttentionText");modelWarning.Name="SummaryModelWarning";picker.AvailabilityChanged+=ApplyModelAvailability;ApplyModelAvailability();
        var actions=new DockPanel();DockPanel.SetDock(countdown,Dock.Right);actions.Children.Add(countdown);var buttons=new WrapPanel();buttons.Children.Add(now);cancel.Margin=new Thickness(8,0,0,0);buttons.Children.Add(cancel);actions.Children.Add(buttons);settingsBody.Children.Add(actions);
        state.Foreground=countdown.Foreground=MainWindow.Muted;state.TextWrapping=TextWrapping.NoWrap;state.TextTrimming=TextTrimming.CharacterEllipsis;state.ToolTip="Local AI summary · Check important details against the transcript";
        // Same height as the transcript footer so both text frames end on one line; the model chip sits level with the transcription chip
        // and the status line level with the transcript status (0.12.2: the only place of the summary model in the main window).
        var stateLine=new DockPanel{VerticalAlignment=VerticalAlignment.Top};DockPanel.SetDock(spinner,Dock.Left);stateLine.Children.Add(spinner);stateLine.Children.Add(state);var foot=new StackPanel{VerticalAlignment=VerticalAlignment.Top};foot.Children.Add(picker);foot.Children.Add(stateLine);stateHost=new Border{Padding=new Thickness(0,8,0,0),Child=foot};DockPanel.SetDock(stateHost,Dock.Bottom);root.Children.Add(stateHost);
        summaryField.Background=MainWindow.Card;summaryField.BorderBrush=MainWindow.Line;summaryField.BorderThickness=new Thickness(1);summaryField.CornerRadius=new CornerRadius(6);summaryField.Padding=new Thickness(16);root.Children.Add(summaryField);
        var field=new DockPanel();summaryField.Child=field;now.SetResourceReference(StyleProperty,"PrimaryButton");
        var header=summaryHeader=new StackPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(header,Dock.Top);field.Children.Add(header);
        header.Children.Add(AppTheme.Section(new TextBlock{Text="Meeting Summary",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,ToolTip="Local processing · AI-generated, check important details",Margin=new Thickness(0,0,0,8)}));
        var tools=new WrapPanel();var smaller=MainWindow.IconButton("\uE8E7","Decrease summary text size");var larger=MainWindow.IconButton("\uE8E8","Increase summary text size");var copy=MainWindow.IconButton("\uE8C8","Copy Meeting Summary");tools.Children.Add(MainWindow.ToolGroup("SummaryTools",false,smaller,larger,copy));latest.Name="SummaryJumpToLatest";latestTools=MainWindow.LatestGroup("SummaryLatestTools",latest,"To latest");latestTools.Visibility=Visibility.Hidden;tools.Children.Add(latestTools);header.Children.Add(tools);
        smaller.Click+=(_,_)=>ResizeText(-2);larger.Click+=(_,_)=>ResizeText(2);latest.Click+=(_,_)=>JumpToLatest();
        copy.Click+=(_,_)=>{try{string value=new TextRange(text.Document.ContentStart,text.Document.ContentEnd).Text;if(displayed.Length>0&&!string.IsNullOrWhiteSpace(value))AppClipboard.SetText(SpeakerNotice.Prepend(value.Trim()));}catch(Exception ex){Status("Copy failed: "+ex.Message);}};
        // A selection copied with Ctrl+C carries the same note on speaker recognition (2026-12-02).
        DataObject.AddCopyingHandler(text,(_,e)=>{string value=text.Selection.Text;if(string.IsNullOrWhiteSpace(value))return;e.CancelCommand();try{AppClipboard.SetText(SpeakerNotice.Prepend(value.Trim()));}catch(Exception ex){Status("Copy failed: "+ex.Message);}});
        text.Document=new FlowDocument{PagePadding=new Thickness(0),FontFamily=AppTheme.UiFont,FontSize=fontSize,Foreground=MainWindow.Ink};empty.Foreground=MainWindow.Muted;body.Children.Add(text);empty.MaxWidth=280;body.Children.Add(new Viewbox{Child=empty,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});field.Children.Add(body);Reset();
        language.SelectionChanged+=(_,_)=>{if(!initializing){if(language.SelectedItem is not string chosenLanguage)return;options.Language=chosenLanguage;PreferencesChanged?.Invoke();}};
        void ApplyInterval(){if(initializing)return;if(double.TryParse(interval.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double value)&&double.IsFinite(value)&&value>=.5&&value<=30){options.IntervalMinutes=value;interval.BorderBrush=MainWindow.Line;PreferencesChanged?.Invoke();}else{interval.Text=options.IntervalMinutes.ToString("0.##",CultureInfo.InvariantCulture);Status("Enter an interval between 0.5 and 30 minutes.");}}
        interval.LostKeyboardFocus+=(_,_)=>ApplyInterval();interval.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){ApplyInterval();e.Handled=true;}};
        now.Click+=(_,_)=>Summarize?.Invoke();cancel.Click+=(_,_)=>Cancel?.Invoke();
        text.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,e)=>{if(internalScroll||e.OriginalSource is not ScrollViewer s)return;if(e.ExtentHeightChange!=0||e.ViewportHeightChange!=0){if(follow)QueueTail();}else if(e.VerticalChange!=0)follow=s.ScrollableHeight-s.VerticalOffset<3&&text.Selection.IsEmpty;}));text.SelectionChanged+=(_,_)=>{if(!internalScroll&&!text.Selection.IsEmpty)follow=false;};text.PreviewMouseWheel+=(_,e)=>{if(e.Delta>0)follow=false;};text.PreviewKeyDown+=(_,e)=>{if(e.Key is System.Windows.Input.Key.Up or System.Windows.Input.Key.PageUp or System.Windows.Input.Key.Home)follow=false;if(e.Key==System.Windows.Input.Key.End){JumpToLatest();e.Handled=true;}};initializing=false;
    }
    void ResizeText(int delta){text.Document.FontSize=Math.Clamp(text.Document.FontSize+delta,12,32);if(follow)QueueTail();}
    void QueueTail()=>text.Dispatcher.InvokeAsync(()=>{if(!follow)return;internalScroll=true;try{text.ScrollToEnd();}finally{internalScroll=false;}},System.Windows.Threading.DispatcherPriority.ContextIdle);
    internal void JumpToLatest(){internalScroll=true;try{text.Selection.Select(text.Document.ContentEnd,text.Document.ContentEnd);follow=true;}finally{internalScroll=false;}QueueTail();}
    public void Reset(){state.Text="Local summaries · Ready";displayed=[];text.Document.Blocks.Clear();text.Visibility=Visibility.Collapsed;empty.Visibility=Visibility.Visible;follow=true;if(picker!=null)ApplyModelAvailability();}
    public void ShowSections(IReadOnlyList<SummarySection> sections){
        if(sections.Count==0){Reset();return;}empty.Visibility=Visibility.Collapsed;text.Visibility=Visibility.Visible;
        double offset=text.VerticalOffset;bool replace=displayed.Length==0||sections.Count<displayed.Length||!sections.Take(displayed.Length).SequenceEqual(displayed);bool tail=follow||replace;int skip=displayed.Length;if(replace){text.Document.Blocks.Clear();skip=0;}
        foreach(var s in sections.Skip(skip)){text.Document.Blocks.Add(new Paragraph(new Run($"{Localization.T(s.Heading)} · {s.Start.ToLocalTime():HH:mm:ss}–{s.End.ToLocalTime():HH:mm:ss} · {Localization.T(s.Language)}")){FontFamily=AppTheme.UiFont,FontSize=12,Foreground=MainWindow.Muted,Margin=new Thickness(0,4,0,4)});text.Document.Blocks.Add(SummaryFormatting.Paragraph(s.Text));}
        displayed=sections.ToArray();if(tail){follow=true;QueueTail();}else text.Dispatcher.InvokeAsync(()=>text.ScrollToVerticalOffset(offset));
    }
    public void Status(string value)=>state.Text=value;
    // With no (installed) summary model nothing can be summarized: warn and disable Rebuild all.
    void ApplyModelAvailability(){bool ok=picker.HasModel;modelWarning.Visibility=ok?Visibility.Collapsed:Visibility.Visible;now.IsEnabled=ok&&!busyNow;if(!ok)state.Text="No model selected · Summary is not possible";else if(state.Text.StartsWith("No model selected",StringComparison.Ordinal))state.Text="Local summaries · Ready";}
    internal bool ModelAvailable=>picker.HasModel;internal bool Working=>spinner.Active;internal FrameworkElement ModelWarning=>modelWarning;internal Button RebuildButton=>now;
    public void Tick(bool recording,bool busy,bool complete,TimeSpan remaining){busyNow=busy;spinner.Active=busy;now.IsEnabled=!busy&&picker.HasModel;picker.IsEnabled=!busy;cancel.Visibility=busy?Visibility.Visible:Visibility.Collapsed;countdown.Text=busy?"Processing …":complete?"Complete":options.Enabled&&recording?"Next in "+$"{Math.Max(0,(int)remaining.TotalMinutes):00}:{Math.Max(0,remaining.Seconds):00}":"";}
    internal async Task CheckScrolling(){
        async Task Settle(){await Task.Delay(100);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Reset();await Settle();Check(!summaryField.IsAncestorOf(language)&&summaryField.IsAncestorOf(latest),"Summary options are outside the text frame, text tools inside");var center=empty.TranslatePoint(new Point(empty.ActualWidth/2,empty.ActualHeight/2),body);Check(empty.Visibility==Visibility.Visible&&Math.Abs(center.X-body.ActualWidth/2)<2&&Math.Abs(center.Y-body.ActualHeight/2)<2,"Empty summary placeholder is centered");
        var start=DateTimeOffset.Now;var sections=Enumerable.Range(0,40).Select(i=>new SummarySection(start.AddMinutes(i),start.AddMinutes(i+1),"English","Summary paragraph "+i+". "+new string('x',160))).ToList();ShowSections(sections);await Settle();
        var viewer=(ScrollViewer)text.Template.FindName("PART_ContentHost",text);Check(viewer.ScrollableHeight>100&&viewer.ScrollableHeight-viewer.VerticalOffset<3,"Summary follows new sections");
        text.ScrollToVerticalOffset(viewer.ScrollableHeight*.2);await Settle();double held=viewer.VerticalOffset;sections.Add(new(start,start,"English","A newly appended section."));ShowSections(sections);await Settle();Check(!follow&&Math.Abs(held-viewer.VerticalOffset)<3,"Summary preserves manual reading position");
        text.Selection.Select(text.Document.ContentStart,text.Document.ContentStart.GetPositionAtOffset(10)!);latest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Settle();Check(text.Selection.IsEmpty&&follow&&viewer.ScrollableHeight-viewer.VerticalOffset<3,"Summary Jump to latest clears selection and resumes following");
        sections.Add(new(start,start,"English","Another newest section."));ShowSections(sections);await Settle();Check(viewer.ScrollableHeight-viewer.VerticalOffset<3,"Summary continues following after Jump");
        double size=TextSize;ResizeText(2);await Settle();Check(TextSize==size+2,"Summary text-size control");ResizeText(-2);Reset();
    }
    internal void Preview(){ShowSections([new(DateTimeOffset.Now.AddMinutes(-2),DateTimeOffset.Now,"German","Das Team hat den Projektstand und die nächsten Schritte besprochen. Vor der Freigabe müssen die Ergebnisse der Qualitätsprüfung vorliegen. Im nächsten Termin wird der aktualisierte Zeitplan vorgestellt.")]);}
}
