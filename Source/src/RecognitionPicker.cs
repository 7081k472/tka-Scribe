using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

internal sealed class RecognitionPicker : UserControl
{
    readonly Func<ModelOptions> configuration;
    readonly Func<string,bool> select;
    readonly TextBlock facts=new(){FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis};
    readonly Border menuSurface=new(){BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(4)};
    readonly StackPanel headerMeters=new(){VerticalAlignment=VerticalAlignment.Center};
    readonly Dictionary<string,Button> choices=new();readonly Dictionary<string,ModelCards.Card> cards=new();
    // The closed control is a chip (0.12): status dot, "Transcription", model name, arrow.
    readonly ModelCards.Chip chip=new(ModelStore.Recognition);internal ModelCards.Chip Chip=>chip;
    readonly Func<string,bool> installed;readonly Action<string> download;
    internal Button OpenButton {get;}=new(){Name="RecognitionModelPicker",HorizontalContentAlignment=HorizontalAlignment.Stretch};
    internal Popup Menu {get;}=new(){Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=false};
    internal IReadOnlyDictionary<string,Button> Choices=>choices;
    readonly Dictionary<string,ModelTrash> trash=new();readonly Action<string> report;
    // Installed models first, a thin line, then the models that still have to be downloaded.
    readonly StackPanel rowsPanel=new();readonly Dictionary<string,Grid> holders=new();string orderKey="";
    internal IReadOnlyList<string> VisualOrder=>rowsPanel.Children.OfType<FrameworkElement>().Select(c=>c is Grid g?holders.FirstOrDefault(p=>p.Value==g).Key??"":"|").ToArray();
    internal Button TrashOf(string id)=>trash[id].Button;
    // 0.15.6.0: opens the language window of TinyASR (the owner saves the choice and starts the download); null = no language choice here.
    Action? chooseLanguages;internal Action? ChooseLanguages{get=>chooseLanguages;set{chooseLanguages=value;RefreshLanguages();}}
    internal Button LanguageButton {get;}=new(){Name="TinyAsrLanguages",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(8,0,8,8),Visibility=Visibility.Collapsed};
    void RefreshLanguages(){LanguageButton.Visibility=chooseLanguages==null?Visibility.Collapsed:Visibility.Visible;LanguageButton.IsEnabled=!Locked;LanguageButton.Content=TinyLanguageWindow.ButtonText();LanguageButton.ToolTip=Tip("Choose the languages spoken in your meetings. Only their packages are downloaded, and a package is loaded into memory when its language is heard for the first time.");}
    internal bool Locked {get;private set;}
    internal string SelectedId=>configuration().SelectedModel;
    internal string HeaderFacts=>facts.Text;

    internal RecognitionPicker(Func<ModelOptions> configuration,Func<string,bool> select,Func<string,bool>? installed=null,Action<string>? download=null,Action<string>? report=null){this.report=report??(_=>{});
        this.configuration=configuration;this.select=select;this.installed=installed??ModelStore.Installed;this.download=download??(id=>_=ModelStore.Download(id));
        Action changed=()=>Dispatcher.BeginInvoke(new Action(RefreshAvailability));Loaded+=(_,_)=>{ModelStore.Changed-=changed;ModelStore.Changed+=changed;RefreshAvailability();};Unloaded+=(_,_)=>ModelStore.Changed-=changed;VerticalAlignment=VerticalAlignment.Center;
        var layout=new Grid();Content=layout;
        ModelCards.StyleChip(OpenButton);OpenButton.Content=chip.Content;layout.Children.Add(OpenButton);
        Menu.PlacementTarget=this;Menu.VerticalOffset=6;Menu.Placement=PlacementMode.Top;Menu.Child=menuSurface;layout.Children.Add(Menu);
        AppTheme.Bind(menuSurface,Border.BackgroundProperty,"Card");AppTheme.Bind(menuSurface,Border.BorderBrushProperty,"Line");
        var body=new DockPanel();menuSurface.Child=body;KeyboardNavigation.SetTabNavigation(body,KeyboardNavigationMode.Cycle);
        var footer=new StackPanel{Margin=new Thickness(8,6,8,4)};DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
        var note=new TextBlock{Text="Quality and speed are relative guidance · speed = processing, not first-text delay",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6),ToolTip=Tip(ModelCatalog.RatingNote)};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");footer.Children.Add(note);
        var about=new Button{Content="About ratings & exact model files",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(8,4,8,4),ToolTip="Read the offline research, sources, limitations and exact model variants"};AutomationProperties.SetName(about,"Model comparison evidence and exact versions");footer.Children.Add(about);
        about.Click+=(_,_)=>{Menu.IsOpen=false;var owner=Window.GetWindow(this);if(owner!=null)NoticeWindow.Show(owner,ModelCatalog.Evidence(),"Model comparison & evidence");};
        var rows=rowsPanel;body.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(180,SystemParameters.WorkArea.Height*.55)});
        foreach(var profile in ModelCatalog.All){
            var card=new ModelCards.Card(ModelCards.Of(profile.Id));cards[profile.Id]=card;var content=card.Root;
            var row=new Button{Name="Choose_"+profile.Id.Replace('-','_'),Content=content,Padding=new Thickness(8),Margin=new Thickness(0,0,0,3),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=Tip(profile.Identity+"\n\n"+ModelCatalog.RatingNote)};
            AutomationProperties.SetName(row,profile.ExactName+(ModelCatalog.Recommended(profile.Id)?" (recommended)":"")+" · "+profile.Facts+" · Quality "+profile.Accuracy+" of 5 · Speed "+profile.Speed+" of 5");
            row.SetResourceReference(StyleProperty,"ModelMenuButton");row.Click+=(_,_)=>Choose(profile.Id);choices.Add(profile.Id,row);
            var profileId=profile.Id;var remove=new ModelTrash(profileId,()=>profileId==SelectedId?"In use: choose another model first to delete this one":Locked?"Not available while a recording or another action is running":null,this.report,()=>{Refresh();ModelStore.NotifyChanged();},ModelStore.Get(profileId).Bundled);trash[profileId]=remove;
            var holder=new Grid();holder.Children.Add(row);holder.Children.Add(remove.Button);holders[profileId]=holder;
            if(profileId==TinyAsr.Id){holder.RowDefinitions.Add(new(){Height=GridLength.Auto});holder.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetRow(LanguageButton,1);holder.Children.Add(LanguageButton);LanguageButton.Click+=(_,_)=>{if(Locked)return;SetOpen(false);chooseLanguages?.Invoke();};}
        }
        Arrange();
        ToolTipService.SetShowOnDisabled(OpenButton,true);OpenButton.Click+=(_,_)=>SetOpen(!Menu.IsOpen);
        OpenButton.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Down or Key.F4){SetOpen(!Menu.IsOpen);e.Handled=true;}};
        Menu.Opened+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>choices[SelectedId].Focus()),DispatcherPriority.Input);
        Menu.Closed+=(_,_)=>chip.SetOpen(false);
        menuSurface.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){SetOpen(false);OpenButton.Focus();e.Handled=true;}
            else if(e.Key is Key.Up or Key.Down or Key.Home or Key.End){var buttons=rowsPanel.Children.OfType<Grid>().Select(g=>g.Children.OfType<Button>().First()).ToArray();int index=Array.FindIndex(buttons,b=>b.IsKeyboardFocusWithin);int next=e.Key==Key.Home?0:e.Key==Key.End?buttons.Length-1:(index+(e.Key==Key.Down?1:-1)+buttons.Length)%buttons.Length;buttons[next].Focus();e.Handled=true;}
        };
        Unloaded+=(_,_)=>Menu.IsOpen=false;Refresh();
    }
    static TextBlock Tip(string text)=>new(){Text=text,MaxWidth=540,TextWrapping=TextWrapping.Wrap,FontSize=12};
    internal static FrameworkElement Meter(string label,int value,bool header){
        var grid=new Grid{Margin=new Thickness(0,2,0,3),ToolTip=Tip($"{label}: {value} of 5 (relative). "+ModelCatalog.RatingNote)};
        grid.ColumnDefinitions.Add(new(){Width=new(52)});grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var caption=new TextBlock{Text=label,FontSize=12};AppTheme.Bind(caption,TextBlock.ForegroundProperty,header?"HeaderText":"Secondary");grid.Children.Add(caption);
        var bars=new UniformGrid{Rows=1,Columns=5,Height=4,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(bars,1);grid.Children.Add(bars);
        for(int i=0;i<5;i++){var bar=new Border{Margin=new Thickness(0,0,i==4?0:3,0)};AppTheme.Bind(bar,Border.BackgroundProperty,i<value?(header?"HeaderText":"Orange"):(header?"HeaderTrack":"Line"));bars.Children.Add(bar);}
        AutomationProperties.SetName(grid,label+": "+value+" of 5 · relative guidance");return grid;
    }
    internal void SetLocked(bool locked){if(Locked==locked)return;Locked=locked;OpenButton.IsEnabled=!locked;if(locked)Menu.IsOpen=false;RefreshTooltip();foreach(var item in trash.Values)item.Update();}
    void RefreshTooltip()=>OpenButton.ToolTip=Tip((Locked?"Finish the recording before changing models.\n\n":"Choose transcription model · Saved model parameters are retained. Edit parameters in Settings.\n\n")+ModelCatalog.Get(SelectedId).Identity);
    internal void Refresh(){
        var profile=ModelCatalog.Get(SelectedId);facts.Text=profile.HeaderLanguages+" · "+(profile.Translates?"→ English":"Original")+" · "+profile.GlossaryLabel;chip.Show(profile.ShortName,installed(SelectedId)?"ready":ModelStore.Downloading(SelectedId)?"downloading":"missing",SelectedId);
        AutomationProperties.SetName(OpenButton,"Transcription model: "+profile.ExactName+" · "+profile.Facts);AutomationProperties.SetHelpText(OpenButton,"Choose a model for the next recording. Context, window and CPU settings stay unchanged and can only be edited in Settings.");
        
        foreach(var pair in choices){cards[pair.Key].Mark(pair.Key==SelectedId,installed(pair.Key));AppTheme.Bind(pair.Value,Control.BackgroundProperty,ModelCards.RowBackground(pair.Key==SelectedId,installed(pair.Key)));AppTheme.Bind(pair.Value,Control.BorderBrushProperty,"Clear");AutomationProperties.SetItemStatus(pair.Value,pair.Key==SelectedId?"Selected":"Not selected");}
        RefreshTooltip();RefreshAvailability();
    }
    // Optional models show their download size; a click downloads instead of selecting.
    // Puts installed models above a separator line and the rest below; only rebuilt when the order changes so an open menu keeps its focus.
    void Arrange(){
        var (have,missing)=ModelCards.MenuOrder(ModelCatalog.All.Select(p=>p.Id),installed,SelectedId);string key=string.Join(",",have)+"|"+string.Join(",",missing);
        if(key==orderKey)return;orderKey=key;rowsPanel.Children.Clear();
        foreach(var id in have)rowsPanel.Children.Add(holders[id]);
        if(have.Length>0&&missing.Length>0)rowsPanel.Children.Add(ModelCards.MenuLine());
        foreach(var id in missing)rowsPanel.Children.Add(holders[id]);
    }
    internal void RefreshAvailability(){
        Arrange();RefreshLanguages();foreach(var item in trash.Values)item.Update();
        foreach(var pair in cards){bool present=installed(pair.Key);pair.Value.ShowState(present);pair.Value.Mark(pair.Key==SelectedId,present);}
        chip.Show(ModelCatalog.Get(SelectedId).ShortName,installed(SelectedId)?"ready":ModelStore.Downloading(SelectedId)?"downloading":"missing",SelectedId);
    }
    internal string AvailabilityText(string id)=>cards[id].State.Text;
    internal void SetOpen(bool open){
        if(open&&Locked)return;
        if(open){var owner=Window.GetWindow(this);var reference=owner?.Content as FrameworkElement??owner;double width=reference?.ActualWidth??600;double anchor=reference==null?0:TranslatePoint(new Point(),reference).X;menuSurface.Width=Math.Max(260,Math.Min(500,Math.Min(width-24,SystemParameters.WorkArea.Width*.9)));Menu.HorizontalOffset=Math.Min(0,width-12-anchor-menuSurface.Width);}
        Menu.IsOpen=open;chip.SetOpen(open);
    }
    internal bool Choose(string id){
        if(Locked)return false;
        // The first download of TinyASR asks which languages are spoken.
        if(id==TinyAsr.Id&&chooseLanguages!=null&&!installed(id)&&!ModelStore.Downloading(id)&&ModelStore.Progress(id)==null){SetOpen(false);chooseLanguages();return false;}
        if(!installed(id)){if(ModelStore.Downloading(id))ModelStore.Cancel(id);else download(id);RefreshAvailability();return false;}
        if(!select(id))return false;Refresh();SetOpen(false);OpenButton.Focus();return true;
    }
}
