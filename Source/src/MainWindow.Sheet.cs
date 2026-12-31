using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// The two window layouts (user decision 2026-12-31, design spec 1.10.0, 6.6; Settings › General › Window layout):
//   "mosaic" (default): header, cards and tinted tool bars; settings, manual, search and files open as windows of their own.
//   "sheet": a sidebar with the areas and one sheet without cards; settings, manual, search, files and dictations open inside the sheet.
// Switching re-hangs the same controls and applies at once: inputs, the selection and a running recording are not touched.
internal sealed partial class MainWindow
{
    internal const string Mosaic="mosaic",Sheet="sheet";
    internal static readonly string[] WindowLayouts=[Mosaic,Sheet];
    internal static string WindowLayoutName(string layout)=>layout==Sheet?"Sheet · one page":"Mosaic · cards";
    internal static string? WindowLayoutOverride; // tests and previews
    internal const double SidebarWidth=208,SheetLogoSize=28,AreaHeight=36,PageRoom=720;
    internal bool SheetLayout {get;private set;}

    sealed record FrameParts(DockPanel Root,Border Header,Border Divider,StackPanel Actions,DockPanel Brand,Button Logo,Border Tools,Button Gear,Button Exit,StackPanel Version,Grid Foot,Border Shell,StackPanel Footer);
    FrameParts parts=null!;
    DockPanel? sidebar;Border? sheet,surface,sheetBody,sidebarLine,pageHost;Action? alignSummary;TextBlock? sheetTitle;Grid? titleRow;Button? pageBack;StackPanel? sidebarFoot;
    sealed record AreaRow(string Name,Button Button,FrameworkElement Icon);
    readonly List<AreaRow> areaRows=new();
    // A page shown in the sheet instead of the meeting. Leave runs once when it is left; Wide pages may widen the window as far as the screen allows.
    sealed record SheetPage(string Name,string Title,FrameworkElement Root,Action? Leave=null,bool Wide=false,bool Back=false);
    SheetPage? page;double pageGrowth;
    internal string OpenArea=>page?.Name??"Meeting";
    internal Border? SheetFrame=>sheet;internal Border? SheetSurface=>surface;internal FrameworkElement FooterPart=>parts.Footer;internal DockPanel? Sidebar=>sidebar;internal FrameworkElement? SidebarLine=>sidebarLine;
    internal Button AreaButton(string name)=>areaRows.First(r=>r.Name==name).Button;
    // Kept while the sheet is in use, so what was typed there is still there when the area is opened again.
    FileTranscriptionWindow? filesWindow;MeetingSearchWindow? searchWindow;string? searchFolder;ManualWindow? manualWindow;string? manualFile;SettingsWindow? settingsWindow;

    void SetUpWindowLayout(FrameParts frame){
        parts=frame;Closed+=(_,_)=>CloseKeptPages();
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape&&page!=null&&settingsWindow==null){e.Handled=true;ClosePage();AreaButton("Meeting").Focus();}};
        if((WindowLayoutOverride??settings.WindowLayout)==Sheet)SetWindowLayout(Sheet);
    }

    internal void SaveWindowLayout(string layout){settings.WindowLayout=layout;settings.Save();} // tests
    internal void SetWindowLayout(string layout){
        bool on=layout==Sheet;if(on==SheetLayout||drawerAnimating||translationAnimating)return;
        double before=workspace.ActualWidth;bool shown=IsLoaded&&workspace.ActualWidth>0;CloseHelp();
        if(on){SheetLayout=true;ToSheet();}else{var open=page;var openSettings=settingsWindow;if(openSettings==null)ClosePage();else DetachPage();SheetLayout=false;ToMosaic();if(openSettings!=null)Dispatcher.BeginInvoke(new Action(()=>SettingsAsWindow(openSettings)),DispatcherPriority.ContextIdle);}
        AppTheme.Apply(this,AppTheme.Mode(this));ApplyDensity(CompactLayout);
        if(!shown)return;
        // The transcript keeps its width: the window grows by the sidebar and gives it back again.
        UpdateLayout();Localization.ApplyTree(this); /* parts of the other layout were not in the window when the language changed */MinWidth=Math.Min(MinWidth,460);WindowPlacement.Grow(this,(before-workspace.ActualWidth)*TextSize.Of(this),left:true);
        Dispatcher.BeginInvoke(new Action(UpdateMinWidth),DispatcherPriority.Loaded);
    }

    // ---- building ----
    Button NavRow(string name,string glyph,string text,Action open){
        var icon=Iconography.Create(glyph);icon.Margin=new Thickness(0,0,10,0);
        var label=new TextBlock{Text=text,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        var body=new DockPanel();DockPanel.SetDock(icon,Dock.Left);body.Children.Add(icon);body.Children.Add(label);
        var button=new Button{Name="Area"+name,Content=body,Height=AreaHeight,MinHeight=0,Padding=new Thickness(9,0,9,0),Margin=new Thickness(0,0,0,2),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=text};
        button.SetResourceReference(StyleProperty,"NavButton");button.SetResourceReference(TemplateProperty,"ModelPickerButtonTemplate");
        label.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=button});
        AutomationProperties.SetName(button,text);button.Click+=(_,_)=>open();areaRows.Add(new(name,button,icon));return button;
    }
    void BuildSheet(){
        if(sidebar!=null)return;
        sidebar=new DockPanel{Name="Sidebar",Width=SidebarWidth-20,Margin=new Thickness(10,14,10,10)};
        sidebarFoot=new StackPanel{Name="SidebarFoot"};DockPanel.SetDock(sidebarFoot,Dock.Bottom);
        sidebarLine=new Border{Name="SidebarLine",Height=1,Margin=new Thickness(0,0,0,8)};AppTheme.Bind(sidebarLine,Border.BackgroundProperty,"Line");
        sidebarFoot.Children.Add(sidebarLine);
        sidebarFoot.Children.Add(NavRow("Settings","\uE713","Settings",()=>Settings()));
        sidebarFoot.Children.Add(NavRow("Manual","\uE897","Manual",OpenManual));
        var areas=new StackPanel();
        areas.Children.Add(NavRow("Meeting","\uE720","Meeting",ClosePage));
        Button files=NavRow("Files","\uE8AA","Files",TranscribeFilesDialog),dictations=NavRow("Dictations","\uE765","Dictations",OpenDictationHistory),search=NavRow("Search","\uE721","Search",OpenSearch);
        // What only the extended view offers in the header is also only there in the sidebar.
        foreach(var row in new[]{files,dictations,search}){areas.Children.Add(row);extendedOnly.Add(row);row.Visibility=simple?Visibility.Collapsed:Visibility.Visible;}
        areaScroll=new ScrollViewer{Content=areas,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        sheetTitle=new TextBlock{Name="SheetTitle",FontSize=20,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        pageBack=IconButton("\uE711","Back (Esc)");pageBack.Name="PageBack";pageBack.HorizontalAlignment=HorizontalAlignment.Right;pageBack.Margin=new Thickness(0);pageBack.Click+=(_,_)=>ClosePage();
        titleRow=new Grid{Name="SheetTitleRow",MinHeight=ControlHeight};titleRow.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});titleRow.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        titleRow.Children.Add(sheetTitle);Grid.SetColumn(pageBack,1);titleRow.Children.Add(pageBack);DockPanel.SetDock(titleRow,Dock.Top);
        pageHost=new Border{Name="SheetPage",Visibility=Visibility.Collapsed};
        pageHost.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,_)=>{if(Spacing.Compact)Dispatcher.BeginInvoke(new Action(()=>Spacing.Refresh(pageHost)),DispatcherPriority.Loaded);}),true);
        // 0.15.6.0 (user request 2026-12-31): the page ends above the model, load and status lines; they stand on the window background like the sidebar.
        surface=new Border{Name="SheetSurface",CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1)};AppTheme.Bind(surface,Border.BackgroundProperty,"Card");AppTheme.Bind(surface,Border.BorderBrushProperty,"Line");
        sheetBody=new Border{Name="SheetBody"};var layers=new Grid();layers.Children.Add(surface);layers.Children.Add(sheetBody);sheet=new Border{Name="Sheet",Margin=new Thickness(0,8,8,8),Child=layers};
    }
    ScrollViewer? areaScroll;
    void ToSheet(){
        BuildSheet();var (root,_,_,actions,brand,logo,tools,gear,_,version,foot,_,_)=parts;
        root.Children.Clear();
        // header tools: what has a row in the sidebar leaves the title line; the rest are ghost icons without a bar
        ((Panel)actions.Parent).Children.Remove(actions);actions.Children.Remove(helperButton);var bar=(StackPanel)tools.Child;foreach(var button in new[]{searchMeetings,transcribeFiles,gear})bar.Children.Remove(button);AppTheme.Bind(tools,Border.BackgroundProperty,"Clear");
        actions.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(actions,1);titleRow!.Children.Add(actions);
        brand.Children.Remove(logo);ResizeLogo(logo,SheetLogoSize);logo.HorizontalAlignment=HorizontalAlignment.Left;logo.Margin=new Thickness(9,0,0,16);DockPanel.SetDock(logo,Dock.Top);
        // the version line: only the version, the date stays in its tool tip
        foot.Children.Remove(version);version.Orientation=Orientation.Vertical;version.HorizontalAlignment=HorizontalAlignment.Left;version.Margin=new Thickness(1,4,0,0);
        foreach(var item in version.Children.OfType<Button>())item.HorizontalAlignment=HorizontalAlignment.Left;ShowVersion(BuildInfo.Display.Split(' ')[0],"View changelog · "+BuildInfo.Display);sidebarFoot!.Children.Add(version);
        helperButton.HorizontalAlignment=HorizontalAlignment.Center;helperButton.Margin=new Thickness(0,0,0,6-HeaderLineGap);DockPanel.SetDock(helperButton,Dock.Bottom);
        sidebar!.Children.Clear();sidebar.Children.Add(logo);sidebar.Children.Add(sidebarFoot);sidebar.Children.Add(helperButton);sidebar.Children.Add(areaScroll);
        var inner=new DockPanel();inner.Children.Add(titleRow);var body=new Grid();body.Children.Add(workspace);body.Children.Add(pageHost);inner.Children.Add(body);sheetBody!.Child=inner;
        DockPanel.SetDock(sidebar,Dock.Left);root.Children.Add(sidebar);root.Children.Add(sheet);ShowArea();
    }
    void ToMosaic(){
        var (root,header,divider,actions,brand,logo,tools,gear,exit,version,foot,_,_)=parts;
        root.Children.Clear();sidebar!.Children.Clear();sidebarFoot!.Children.Remove(version);titleRow!.Children.Remove(actions);((Panel)workspace.Parent).Children.Remove(workspace);((Panel)pageHost!.Parent).Children.Remove(pageHost);((Panel)titleRow.Parent).Children.Remove(titleRow);
        var bar=(StackPanel)tools.Child;bar.Children.Clear();foreach(var button in new[]{folder,searchMeetings,transcribeFiles,gear,exit})bar.Children.Add(button);AppTheme.Bind(tools,Border.BackgroundProperty,"HeaderGroup");
        actions.VerticalAlignment=VerticalAlignment.Bottom;actions.Visibility=Visibility.Visible;helperButton.HorizontalAlignment=HorizontalAlignment.Left;helperButton.Margin=new Thickness(0,0,HelperSwitchGap,-HeaderLineGap);actions.Children.Insert(0,helperButton);((DockPanel)header.Child).Children.Insert(0,actions);
        ResizeLogo(logo,LogoSize);logo.Margin=new Thickness(0);DockPanel.SetDock(logo,Dock.Left);brand.Children.Insert(0,logo);
        version.Orientation=Orientation.Horizontal;version.HorizontalAlignment=HorizontalAlignment.Right;version.Margin=new Thickness(0);foreach(var item in version.Children.OfType<Button>())item.HorizontalAlignment=HorizontalAlignment.Right;ShowVersion(BuildInfo.Display,"View changelog");foot.Children.Add(version);
        root.Children.Add(header);root.Children.Add(divider);root.Children.Add(workspace);workspace.Visibility=Visibility.Visible;
        // A file job that is still running goes on in its own window; the other pages start afresh as windows.
        if(filesWindow is {Running:true} busy){filesWindow=null;busy.Embed(false);fileDialogOpen=true;busy.Closed+=(_,_)=>fileDialogOpen=false;busy.Owner=this;WindowPlacement.PlaceNear(busy,this);busy.Show();}
        CloseKeptPages();
    }
    static void ResizeLogo(Button logo,double size){logo.Width=logo.Height=size;if(logo.Content is Image image)image.Width=image.Height=size;}
    void ShowVersion(string text,string tip){if(versionButton is not {Content:TextBlock stamp})return;stamp.Text=text;versionButton.ToolTip=tip;}

    // ---- one surface: no cards, frames or tinted bars inside the sheet ----
    // Called after every change of the spacing, which sets the paddings of the cards again.
    void Flatten(){
        if(parts==null)return;bool flat=SheetLayout;var one=new Thickness(flat?0:1);
        if(flat)workspace.Margin=new Thickness(0,Spacing.Map(12),0,0);
        foreach(var card in sourceCards)if(card!=null){card.Card.BorderThickness=one;if(flat)card.Card.Padding=new Thickness(0,SourcesFolded?2:6,0,SourcesFolded?2:6);}
        parts.Shell.BorderThickness=one;if(flat)parts.Shell.Padding=new Thickness(0,Spacing.Map(8),0,0);
        audioNoticeBar.BorderThickness=one;audioNoticeBar.Padding=new Thickness(flat?0:8);AppTheme.Bind(audioNoticeBar,Border.BackgroundProperty,flat?"Clear":"OrangeMuted");
        addInfoPane.CornerRadius=new CornerRadius(flat?0:6);addInfoPane.BorderThickness=flat?new Thickness(0,1,0,0):one;
        parts.Footer.Margin=new Thickness(0,flat?Spacing.Map(12)+SurfaceGap:8,0,0);alignSummary?.Invoke();
        if(sheet!=null){pageHost!.Margin=new Thickness(0,Spacing.Map(12),0,Spacing.Map(12)-FooterInset);sheetBody!.Padding=new Thickness(Spacing.Map(20),Spacing.Map(16),Spacing.Map(20),FooterInset);PlaceSurface();if(page!=null)Spacing.Refresh(pageHost);}
    }
    // The last footer line is level with the version in the sidebar; SurfaceGap lies between the page and the footer.
    const double FooterInset=2,SurfaceGap=8; // 8 in both spacings: with Map(12)=8 the footer starts on whole pixels at 125, 150 and 175 %
    // The page ends above the footer; settings, manual and the other areas have no footer and use the whole height.
    void PlaceSurface(){
        if(surface==null||parts==null)return;var margin=new Thickness(0,0,0,page==null?parts.Footer.ActualHeight+SurfaceGap+FooterInset:0);if(surface.Margin!=margin)surface.Margin=margin;
    }
    // Inside the sheet buttons have no surface, fields no frame and labels of side actions the muted colour (keys of PrecisionStyles).
    internal void ThemeApplied(){
        if(sheet==null)return;var keys=sheet.Resources;
        keys["ToolGroup"]=keys["ChipSurface"]=Brushes.Transparent;keys["ButtonInk"]=Resources["Muted"];
        if(SystemParameters.HighContrast)keys.Remove("FieldLine");else keys["FieldLine"]=Brushes.Transparent;
    }

    // ---- pages ----
    void ShowArea(){
        sheetTitle!.Text=page?.Title??"Meeting";parts.Actions.Visibility=page==null?Visibility.Visible:Visibility.Collapsed;pageBack!.Visibility=page?.Back==true?Visibility.Visible:Visibility.Collapsed;pageBack.ToolTip=page?.Name=="Settings"?"Back · only Apply keeps the changes":"Back (Esc)";
        // Hidden, not collapsed: the transcript keeps its size and place while another area is open.
        PlaceSurface();workspace.Visibility=page==null?Visibility.Visible:Visibility.Hidden;pageHost!.Visibility=page==null?Visibility.Collapsed:Visibility.Visible;
        foreach(var row in areaRows){
            bool on=row.Name==OpenArea;Iconography.Fill(row.Icon,on);
            if(on){AppTheme.Bind(row.Button,BackgroundProperty,"Selection");AppTheme.Bind(row.Button,ForegroundProperty,"AccentLabel");row.Button.FontWeight=FontWeights.SemiBold;}
            else{row.Button.ClearValue(BackgroundProperty);row.Button.ClearValue(ForegroundProperty);row.Button.ClearValue(FontWeightProperty);}
            AutomationProperties.SetItemStatus(row.Button,on?"Selected":"Not selected");
        }
    }
    void OpenPage(SheetPage next){
        if(page?.Name==next.Name)return;ClosePage();if(!SheetLayout)return;
        page=next;pageHost!.Child=next.Root;ShowArea();if(Spacing.Compact)Spacing.Refresh(pageHost);
        if(next.Wide&&IsLoaded){UpdateLayout();double missing=(PageRoom-pageHost.ActualWidth)*TextSize.Of(this);if(missing>1)pageGrowth=WindowPlacement.Grow(this,missing);}
    }
    // Takes the page out of the sheet without ending it.
    SheetPage? DetachPage(){
        var old=page;if(old==null)return null;page=null;pageHost!.Child=null;ShowArea();
        if(pageGrowth>0){double back=pageGrowth;pageGrowth=0;WindowPlacement.Grow(this,-back);}return old;
    }
    internal void ClosePage()=>DetachPage()?.Leave?.Invoke();
    void CloseKeptPages(){
        foreach(var window in new Window?[]{filesWindow,searchWindow,manualWindow})window?.Close();filesWindow=null;searchWindow=null;manualWindow=null;
    }
    internal void OpenManual(){
        if(manualWindow==null||manualFile!=ProgramLanguage.ManualFile){manualWindow?.Close();manualFile=ProgramLanguage.ManualFile;manualWindow=new ManualWindow(AppTheme.Mode(this));manualWindow.Embed();}
        OpenPage(new("Manual","Introduction & Manual",manualWindow.Page,Back:true));
    }
    void OpenSearchPage(){
        if(searchWindow==null||searchFolder!=settings.ArchiveFolder){searchWindow?.Close();searchFolder=settings.ArchiveFolder;searchWindow=new MeetingSearchWindow(searchFolder,AppTheme.Mode(this));searchWindow.Embed();}
        var search=searchWindow;OpenPage(new("Search","Search All Meetings",search.Page));Dispatcher.BeginInvoke(new Action(()=>{search.Query.Focus();search.Query.SelectAll();}),DispatcherPriority.Input);
    }
    void OpenFilesPage(){
        if(page?.Name=="Files")return;
        // Without files in the list the page is made again, so newly downloaded models are offered.
        if(filesWindow is {Running:false,Files.Count:0}){filesWindow.Close();filesWindow=null;}
        if(filesWindow==null){filesWindow=new FileTranscriptionWindow(settings,AppTheme.Mode(this)){Blocked=FilesBlocked};filesWindow.Embed(true);}
        OpenPage(new("Files","Transcribe Files",filesWindow.Page));
    }
    // Both would compete for the recognizer.
    string? FilesBlocked()=>engine!=null||paused||busy||ending||capturing?"Stop the recording first · files are transcribed with the same transcription model"
        :DictationActive?"Finish the dictation first":ModelStore.Of(ModelStore.Recognition).Any(p=>ModelStore.Installed(p.Id))?null:"No transcription model is installed · download one in Settings › Models";
    void OpenDictationPage(){
        if(page?.Name=="Dictations")return;var d=dictation;var panel=new DictationHistoryPanel(settings,d==null?null:(p,t,partial)=>d.RewriteText(p,t,partial),true);
        OpenPage(new("Dictations","Dictation History",panel,panel.StopPlaying));
    }
    void OpenSettingsPage(SettingsWindow dialog){
        settingsWindow=dialog;dialog.Embed(true);
        dialog.Finish=applied=>{dialog.Finish=null;settingsApplied=applied;ClosePage();};
        OpenPage(new("Settings","Settings",dialog.Page,()=>{bool applied=settingsApplied;settingsApplied=false;settingsWindow=null;dialog.Finish=null;SettingsClosed(applied);dialog.Close();},Wide:true,Back:true));
    }
    bool settingsApplied;
    // "Mosaic" was chosen on the settings page: the same page, with everything typed into it, goes on as a window.
    void SettingsAsWindow(SettingsWindow dialog){
        settingsWindow=null;dialog.Finish=null;dialog.Embed(false);WindowPlacement.PlaceNear(dialog,this);bool applied=false;
        try{applied=dialog.ShowDialog()==true;}finally{SettingsClosed(applied);}
    }
}
