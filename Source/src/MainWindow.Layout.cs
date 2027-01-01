using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace TkaScribe;
// Main window layout 0.12 (user decision 2026-12-02): the header holds only the logo, the name, the view switch and the global actions; the
// models are chips in a status bar at the bottom (transcription, summary in the extended view, translation), each opening the same model
// list; the button "Clear All" is in the transcript tools (0.12.3).
internal sealed partial class MainWindow
{
    // 0.12.2 (user decision 2026-12-02): the summary model appears once, as the chip at the foot of the summary column, level with the
    // transcription chip (SummaryPane); the translation chip only while the translation is on.
    TranslationModelChip statusTranslation=null!;
    internal WrapPanel ModelChips {get;private set;}=null!;
    internal SummaryModelPicker StatusSummaryPicker=>summaryPane.ModelPicker;internal TranslationModelChip StatusTranslationChip=>statusTranslation;
    // The status line starts where the dot of the model chip above it starts (chip padding 10, user request 2026-12-09); checked in V14Tests.
    internal const double StatusIndent=10;
    FrameworkElement StatusChips(){
        // 0.12.9.7: the row runs to the right edge of the column (the helper stands lower, beside the status line, so no room is kept for it).
        var row=new DockPanel{Name="StatusChipRow",Margin=new Thickness(0,0,0,6),LastChildFill=true};
        var chips=new WrapPanel{Name="ModelChips"};ModelChips=chips;
        chips.Children.Add(RecognitionMenu);
        statusTranslation=new TranslationModelChip(SetStatus,()=>settings.Translation.Model,ChooseTranslationModel){Margin=new Thickness(0,0,6,4),Visibility=translationOpen?Visibility.Visible:Visibility.Collapsed};chips.Children.Add(statusTranslation);
        RecognitionMenu.ToolTip=null;
        // 0.12.6–0.12.8.1 the Scribe Helper stood at the right end of this row; since 0.12.8.2 it sits in the footer grid (HelperInFooter).
        // 0.12.9.3 (user decision 2026-12-06, variant A): the load display left the footer; it is a tinted tool group at the right end of this row,
        // as high as the chips. With too little room beside the chips it drops the curves, then moves to its own line below them (right-aligned).
        var group=loadGroup=new Border{Name="LoadTools",Child=resources,CornerRadius=new CornerRadius(ModelCards.ChipRadius),Padding=new Thickness(8,0,8,0),Height=ModelCards.ChipHeight,Margin=new Thickness(LoadGap,0,0,4),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right};
        AppTheme.Bind(group,Border.BackgroundProperty,"ToolGroup");resources.VerticalAlignment=VerticalAlignment.Center;
        // 0.12.9.9 (user request 2026-12-07): only in the Extended view; a click (or Enter/Space) opens the Windows Task Manager.
        group.Cursor=System.Windows.Input.Cursors.Hand;group.Focusable=true;group.FocusVisualStyle=null;System.Windows.Automation.AutomationProperties.SetName(group,"Load of this PC · open Task Manager");
        group.MouseEnter+=(_,_)=>AppTheme.Bind(group,Border.BackgroundProperty,"ToolHover");group.MouseLeave+=(_,_)=>AppTheme.Bind(group,Border.BackgroundProperty,"ToolGroup");
        group.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;OpenTaskManager();};
        group.KeyDown+=(_,e)=>{if(e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space){e.Handled=true;OpenTaskManager();}};
        group.GotKeyboardFocus+=(_,_)=>{group.BorderThickness=new Thickness(2);AppTheme.Bind(group,Border.BorderBrushProperty,"Accent");};group.LostKeyboardFocus+=(_,_)=>group.BorderThickness=new Thickness(0);
        extendedOnly.Add(group);group.IsVisibleChanged+=(_,_)=>fitMeters?.Invoke();
        DockPanel.SetDock(group,Dock.Right);row.Children.Add(group);row.Children.Add(chips);
        // 0.12.9.7 (user request 2026-12-06): chips and load display share one line. The window's minimum width keeps room for them (names up to
        // NameCap); with less room the state words go first, then the names are shortened in the middle, then the curves, and only then does
        // the load display move to its own line.
        void Fit(){
            var items=chips.Children.OfType<FrameworkElement>().Where(c=>c.Visibility==Visibility.Visible).Select(c=>(Control:c,Chip:ChipOf(c))).ToList();
            bool shown=group.Visibility==Visibility.Visible;
            double frame=group.Padding.Left+group.Padding.Right,full=shown?ResourceMeter.WidthFor(false)+frame+LoadGap:0,compact=shown?ResourceMeter.WidthFor(true)+frame+LoadGap:0;
            double fixedWidth=0,extras=0;var names=new List<double>();
            foreach(var (control,chip) in items){
                chip?.Limit(null,true);control.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));double natural=control.DesiredSize.Width;
                if(chip==null){fixedWidth+=natural;continue;}
                double name=chip.NameNatural,extra=chip.ExtraNatural;fixedWidth+=Math.Max(0,natural-name-extra);extras+=extra;names.Add(name);
            }
            // 0.15.0.1 (user report 2026-12-12): the minimum counts the load display in both views, so switching Simple to Extended does not widen the window.
            double need=Math.Ceiling(fixedWidth+names.Sum(n=>Math.Min(n,NameCap))+ResourceMeter.WidthFor(false)+frame+LoadGap);
            if(Math.Abs(need-ChipRowNeed)>.5){ChipRowNeed=need;Dispatcher.BeginInvoke(new Action(UpdateMinWidth),System.Windows.Threading.DispatcherPriority.Loaded);}
            if(row.ActualWidth<=0)return;
            double width=row.ActualWidth;
            // (state words, curves, smallest name) in the order they are given up
            (bool Extra,bool Curves,double Least)[] steps=[(true,true,NameMin),(false,true,NameMin),(false,true,NameLeast),(false,false,NameLeast)];
            foreach(var (extra,curves,least) in steps){
                double room=width-fixedWidth-(extra?extras:0)-(curves?full:compact);
                if(Shares(names,room,least) is not {} cap)continue;
                Place(true,!curves,extra,cap);return;
            }
            Place(false,width<full-LoadGap,true,Shares(names,width-fixedWidth-extras,NameLeast)??NameLeast);
            void Place(bool beside,bool small,bool extra,double cap){
                foreach(var (_,chip) in items)chip?.Limit(chip.NameNatural>cap?cap:null,extra);
                if(resources.Compact!=small)resources.Compact=small;
                var dock=beside?Dock.Right:Dock.Bottom;if(DockPanel.GetDock(group)!=dock){DockPanel.SetDock(group,dock);group.Margin=beside?new Thickness(LoadGap,0,0,4):new Thickness(0,0,0,4);}
            }
        }
        row.SizeChanged+=(_,_)=>Fit();chips.SizeChanged+=(_,_)=>Fit();fitMeters=()=>Dispatcher.BeginInvoke(new Action(Fit),System.Windows.Threading.DispatcherPriority.Loaded);
        return row;
    }
    internal const double LoadGap=8,NameCap=140,NameMin=72,NameLeast=44;
    // Room the chip row needs on one line (chips without state words, names up to NameCap, load display with curves); part of TranscriptMinimum.
    internal double ChipRowNeed {get;private set;}
    static ModelCards.Chip? ChipOf(FrameworkElement control)=>control switch{RecognitionPicker r=>r.Chip,TranslationModelChip t=>t.Chip,_=>null};
    // The widest name limit that fits all names into the room (each name keeps at least `least`); infinity = no limit needed, null = does not fit.
    internal static double? Shares(IReadOnlyList<double> names,double room,double least){
        if(names.Sum()<=room)return double.PositiveInfinity;
        if(names.Sum(n=>Math.Min(n,least))>room)return null;
        var sorted=names.OrderBy(n=>n).ToList();double left=room;
        for(int i=0;i<sorted.Count;i++){double cap=left/(sorted.Count-i);if(sorted[i]>=cap)return Math.Max(least,Math.Floor(cap));left-=sorted[i];}
        return double.PositiveInfinity;
    }
    Border? loadGroup;
    internal Border? LoadGroup=>loadGroup;
    // Opens the Windows Task Manager (replaceable in tests).
    internal Action OpenTaskManager=()=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskmgr.exe"){UseShellExecute=true});}catch(Exception){}};
    // 0.12.3 (user request 2026-12-02): Clear all is visible again in the transcript tools, since 0.15.6.2 (user request 2026-12-31) with its name instead of "AC"
    // (the ⋯ menu that only held it is gone). Saved recordings are kept; a running recording is stopped and saved first.
    Button ClearButton(){
        clearAll.SetResourceReference(StyleProperty,"IconButton");clearAll.Content=new TextBlock{Text="Clear All",FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        clearAll.Padding=new Thickness(6,2,6,2);clearAll.MinWidth=30;clearAll.Margin=new Thickness(0);clearAll.ToolTip="Clear all · start a new meeting\nStops and saves a running recording, then clears transcript, translation and summary. Saved recordings are kept.";
        AutomationProperties.SetName(clearAll,"Clear all · start a new meeting");return clearAll;
    }
}

// The translation model as a chip like the others. 0.12.8: one card per model (TranslateGemma 4B bundled, 12B optional); an installed
// model is chosen with a click, a missing one starts (or pauses) its download.
internal sealed class TranslationModelChip : UserControl
{
    readonly ModelCards.Chip chip=new(ModelStore.Translation);internal ModelCards.Chip Chip=>chip;readonly Dictionary<string,ModelCards.Card> cards=new();readonly Action<string> status;readonly Func<string> current;readonly Action<string> choose;
    internal Button OpenButton {get;}=new(){Name="TranslationModelChip"};
    internal Popup Menu {get;}=new(){Placement=PlacementMode.Top,StaysOpen=false,VerticalOffset=-6};
    readonly Dictionary<string,Button> rows=new();readonly StackPanel list=new();string orderKey="";
    internal IReadOnlyDictionary<string,Button> Rows=>rows;
    internal IReadOnlyList<string> VisualOrder=>list.Children.OfType<FrameworkElement>().Select(c=>rows.FirstOrDefault(p=>p.Value==c).Key??"|").ToArray();
    internal Button Row=>rows[ModelStore.TranslationPackage];
    internal TranslationModelChip(Action<string> status,Func<string>? current=null,Action<string>? choose=null){
        this.status=status;this.current=current??(()=>ModelStore.TranslationPackage);this.choose=choose??(_=>{});
        ModelCards.StyleChip(OpenButton);OpenButton.Content=chip.Content;AutomationProperties.SetName(OpenButton,"Translation model");
        var layout=new Grid();layout.Children.Add(OpenButton);Content=layout;
        var surface=new Border{BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(4),Width=380};AppTheme.Bind(surface,Border.BackgroundProperty,"Card");AppTheme.Bind(surface,Border.BorderBrushProperty,"Line");
        var body=new StackPanel();surface.Child=body;body.Children.Add(list);
        foreach(var package in ModelStore.Of(ModelStore.Translation)){
            string id=package.Id;var card=new ModelCards.Card(ModelCards.Of(id),false);cards[id]=card;
            var row=new Button{Name=id==ModelStore.TranslationPackage?"ChooseTranslation":"ChooseTranslation_"+id.Replace('-','_').Replace('.','_'),Content=card.Root,Padding=new Thickness(8),Margin=new Thickness(0,0,0,3),HorizontalContentAlignment=HorizontalAlignment.Stretch};row.SetResourceReference(StyleProperty,"ModelMenuButton");
            AutomationProperties.SetName(row,package.Title+" · "+package.Size);row.Click+=(_,_)=>Pick(id);rows[id]=row;
        }
        var note=new TextBlock{Text="The translation runs in the column beside the transcript; the language is chosen there.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,4,6,4)};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");body.Children.Add(note);
        Menu.PlacementTarget=this;Menu.Child=surface;layout.Children.Add(Menu);
        OpenButton.Click+=(_,_)=>{Refresh();Menu.IsOpen=!Menu.IsOpen;};Menu.Opened+=(_,_)=>chip.SetOpen(true);Menu.Closed+=(_,_)=>chip.SetOpen(false);
        Action changed=()=>Dispatcher.BeginInvoke(new Action(Refresh));Loaded+=(_,_)=>{ModelStore.Changed-=changed;ModelStore.Changed+=changed;Refresh();};Unloaded+=(_,_)=>{ModelStore.Changed-=changed;Menu.IsOpen=false;};
        Refresh();
    }
    internal void Pick(string id){
        if(ModelStore.Installed(id)){choose(id);Menu.IsOpen=false;Refresh();return;}
        if(ModelStore.Downloading(id))ModelStore.Cancel(id);else{status("Downloading "+ModelStore.Get(id).Title+" ("+ModelStore.Get(id).Size+") · verified with SHA-256 before use");_=ModelStore.Download(id);}
        Refresh();
    }
    internal void Refresh(){
        string selected=ModelStore.TranslationOf(current()).Id;bool ready=ModelStore.Installed(selected);
        chip.Show(ModelCards.Of(selected).Name,ready?"ready":ModelStore.Downloading(selected)?"downloading":"missing",selected);
        var (have,missing)=ModelCards.MenuOrder(rows.Keys.ToArray(),ModelStore.Installed,selected);string key=string.Join(",",have)+"|"+string.Join(",",missing);
        if(key!=orderKey){orderKey=key;list.Children.Clear();foreach(var id in have)list.Children.Add(rows[id]);if(have.Length>0&&missing.Length>0)list.Children.Add(ModelCards.MenuLine());foreach(var id in missing)list.Children.Add(rows[id]);}
        foreach(var (id,row) in rows){
            bool present=ModelStore.Installed(id),chosen=id==selected;cards[id].Mark(chosen,present);cards[id].ShowState(present);
            AppTheme.Bind(row,Control.BackgroundProperty,ModelCards.RowBackground(chosen,present));AppTheme.Bind(row,Control.BorderBrushProperty,"Clear");AutomationProperties.SetItemStatus(row,chosen?"Selected":"Not selected");
        }
    }
}
internal sealed partial class MainWindow
{
    readonly TextBlock startLabel=new(){Name="StartLabel",Text="Start recording",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0)};
    string startShown="Start recording";
    void UpdateTransport(){
        bool active=stop.IsEnabled||pause.IsEnabled||paused;string text=paused?"Resume":"Start recording";if(startShown!=text)startLabel.Text=startShown=text; /* compared in English: the label itself may show German */
        var playShown=play.IsEnabled||!active?Visibility.Visible:Visibility.Collapsed;var others=active?Visibility.Visible:Visibility.Collapsed;
        // the translation chip only while the translation is on (the summary chip lives in the summary column)
        if(statusTranslation!=null){var translationShown=translationOpen?Visibility.Visible:Visibility.Collapsed;if(statusTranslation.Visibility!=translationShown)statusTranslation.Visibility=translationShown;}
        if(play.Visibility!=playShown)play.Visibility=playShown;if(pause.Visibility!=others)pause.Visibility=others;if(stop.Visibility!=others)stop.Visibility=others;
        if(transportGroup!=null&&transportGroup.Visibility!=others)transportGroup.Visibility=others;
    }
    Border? transportGroup;
}
