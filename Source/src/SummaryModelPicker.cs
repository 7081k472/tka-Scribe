using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
namespace TkaScribe;

// Relative guidance for the summary models, shown like the recognition picker: size, speed and quality.
// Estimated from model size and published model information; replace with measurements on the target PC where available.
internal sealed record SummaryRating(int Speed,int Quality,string Character);

internal static class SummaryRatings
{
    internal const string Note="Speed and quality are relative guidance (1–5), not benchmarks. Times and RAM were measured on the development PC (16 cores, 4 threads) with one synthetic German test meeting; quality is estimated from model size and published information.";
    internal static SummaryRating Of(string id)=>id switch{
        "qwen3.5-2b-q4"=>new(5,2,"Fast · included · measured 23 s for the first interval, 1.7 GB RAM · lower quality on long meetings"),
        "qwen3.5-4b-q4"=>new(4,3,"Medium · optional download · about 2.7 GB · not yet measured on the development PC"),
        "qwen3.5-9b-q4"=>new(3,4,"Balanced · recommended · optional download · measured 84 s for the first interval, 5.8 GB RAM"),
        "qwen3.6-35b-a3b-iq4xs"=>new(3,5,"High quality · measured 85 s for the first interval, 15.5 GB RAM · mixture of experts (about 3 B active parameters)"),
        "bonsai-2.5-27b-q2"=>new(1,4,"Large ternary model · optional download · about 7.7 GB · not yet measured on the development PC · slow on the CPU, faster with a GPU"),
        _=>new(3,3,"")};
}

// Drop-down for the summary model: title with size, installation state, speed and quality meters.
// A model that is not installed starts its download when clicked instead of being selected.
internal sealed class SummaryModelPicker : UserControl
{
    readonly Func<string> current;readonly Func<ModelPackage,bool> select;readonly Action<string> download;
    // The closed control is a chip (0.12): status dot, "Summary", model name, arrow.
    readonly ModelCards.Chip chip=new(ModelStore.Summary);readonly Dictionary<string,ModelCards.Card> cards=new();
    readonly Border surface=new(){BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(4)};
    readonly Dictionary<string,Button> rows=new();readonly Dictionary<string,TextBlock> states=new();
    internal Button OpenButton {get;}=new(){Name="SummaryPaneModel",HorizontalContentAlignment=HorizontalAlignment.Stretch};
    internal Popup Menu {get;}=new(){Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=false};
    internal IReadOnlyDictionary<string,Button> Rows=>rows;
    internal int Count=>rows.Count;
    readonly Dictionary<string,ModelTrash> trash=new();readonly Action<string> report;
    // Installed models first, a thin line, then the models that still have to be downloaded.
    readonly StackPanel panel=new();readonly Dictionary<string,Grid> holders=new();string orderKey="";
    internal IReadOnlyList<string> VisualOrder=>panel.Children.OfType<FrameworkElement>().Skip(1).Select(c=>c is Grid g?holders.FirstOrDefault(p=>p.Value==g).Key??"":"|").ToArray();
    // True when the chosen summary model is on this PC; false after it was deleted or before it was downloaded.
    internal bool HasModel=>ModelStore.SummaryFor(current()) is {} chosen&&ModelStore.Installed(chosen.Id);
    internal event Action? AvailabilityChanged;
    internal Button TrashOf(string id)=>trash[id].Button;
    internal string SelectedId=>ModelStore.SummaryFor(current())?.Id??"";
    internal SummaryModelPicker(Func<string> current,Func<ModelPackage,bool> select,Action<string>? download=null,Action<string>? report=null){this.report=report??(_=>{});
        this.current=current;this.select=select;this.download=download??(id=>_=ModelStore.Download(id));
        ModelCards.StyleChip(OpenButton);OpenButton.Content=chip.Content;AutomationProperties.SetName(OpenButton,"Summary model");
        var layout=new Grid();layout.Children.Add(OpenButton);Content=layout;
        Menu.PlacementTarget=this;Menu.VerticalOffset=4;Menu.Child=surface;layout.Children.Add(Menu);
        AppTheme.Bind(surface,Border.BackgroundProperty,"Card");AppTheme.Bind(surface,Border.BorderBrushProperty,"Line");surface.Width=420;
        var note=new TextBlock{Text="Quality and speed are relative guidance · speed = how fast a summary is written",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,2,6,6),ToolTip=Tip(SummaryRatings.Note)};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");panel.Children.Add(note);
        foreach(var package in ModelStore.Of(ModelStore.Summary)){
            var rating=SummaryRatings.Of(package.Id);var card=new ModelCards.Card(ModelCards.Of(package.Id));cards[package.Id]=card;var content=card.Root;var state=card.State;states[package.Id]=state;
            var row=new Button{Name="ChooseSummary_"+package.Id.Replace('-','_').Replace('.','_'),Content=content,Padding=new Thickness(8),Margin=new Thickness(0,0,0,3),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=Tip(package.Title+"\n"+package.Detail+"\n\n"+SummaryRatings.Note)};
            AutomationProperties.SetName(row,package.Title+(package.Id==ModelStore.RecommendedSummary?" (recommended)":"")+(package.Bundled?" (included)":"")+" · "+package.Size+" · Speed "+rating.Speed+" of 5 · Quality "+rating.Quality+" of 5");
            row.SetResourceReference(StyleProperty,"ModelMenuButton");row.Click+=(_,_)=>Choose(package);rows[package.Id]=row;
            var packageId=package.Id;var remove=new ModelTrash(packageId,()=>!IsEnabled||!OpenButton.IsEnabled?"Not available while a summary, a recording or another action is running":null,this.report,()=>{Refresh();ModelStore.NotifyChanged();});trash[packageId]=remove;
            var holder=new Grid();holder.Children.Add(row);holder.Children.Add(remove.Button);holders[packageId]=holder;
        }
        Arrange();
        surface.Child=panel;KeyboardNavigation.SetTabNavigation(panel,KeyboardNavigationMode.Cycle);
        OpenButton.Click+=(_,_)=>SetOpen(!Menu.IsOpen);OpenButton.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Down or Key.F4){SetOpen(!Menu.IsOpen);e.Handled=true;}};
        Menu.Opened+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>(rows.GetValueOrDefault(SelectedId)??rows.Values.First()).Focus()),System.Windows.Threading.DispatcherPriority.Input);
        Menu.Closed+=(_,_)=>chip.SetOpen(false);
        surface.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){SetOpen(false);OpenButton.Focus();e.Handled=true;}
            else if(e.Key is Key.Up or Key.Down or Key.Home or Key.End){var buttons=panel.Children.OfType<Grid>().Select(g=>g.Children.OfType<Button>().First()).ToArray();int index=Array.FindIndex(buttons,b=>b.IsKeyboardFocusWithin);int next=e.Key==Key.Home?0:e.Key==Key.End?buttons.Length-1:(index+(e.Key==Key.Down?1:-1)+buttons.Length)%buttons.Length;buttons[next].Focus();e.Handled=true;}
        };
        IsEnabledChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>{foreach(var item in trash.Values)item.Update();}));Action changed=()=>Dispatcher.BeginInvoke(new Action(Refresh));Loaded+=(_,_)=>{ModelStore.Changed-=changed;ModelStore.Changed+=changed;Refresh();};Unloaded+=(_,_)=>{ModelStore.Changed-=changed;Menu.IsOpen=false;};
        Refresh();
    }
    static TextBlock Tip(string text)=>new(){Text=text,MaxWidth=480,TextWrapping=TextWrapping.Wrap,FontSize=12};
    internal void SetOpen(bool open){if(open&&!IsEnabled)return;Menu.IsOpen=open;chip.SetOpen(open);}
    internal bool Choose(ModelPackage package){
        if(!ModelStore.Installed(package.Id)){if(ModelStore.Downloading(package.Id))ModelStore.Cancel(package.Id);else download(package.Id);Refresh();return false;}
        if(!select(package))return false;Refresh();SetOpen(false);OpenButton.Focus();return true;
    }
    // Updates the closed button, the selection marks and the download state of every row.
    void Arrange(){
        var ids=ModelStore.Of(ModelStore.Summary).Select(p=>p.Id).ToArray();var have=ids.Where(ModelStore.Installed).ToArray();var missing=ids.Where(id=>!ModelStore.Installed(id)).ToArray();string key=string.Join(",",have)+"|"+string.Join(",",missing);
        if(key==orderKey)return;orderKey=key;
        while(panel.Children.Count>1)panel.Children.RemoveAt(1);
        foreach(var id in have)panel.Children.Add(holders[id]);
        if(have.Length>0&&missing.Length>0){var line=new Border{Height=1,Margin=new Thickness(8,4,8,7),IsHitTestVisible=false};AppTheme.Bind(line,Border.BackgroundProperty,"Line");AutomationProperties.SetName(line,"Models not downloaded yet");panel.Children.Add(line);}
        foreach(var id in missing)panel.Children.Add(holders[id]);
    }
    internal void Refresh(){
        Arrange();foreach(var item in trash.Values)item.Update();
        var package=ModelStore.SummaryFor(current());if(!HasModel)package=null;var wanted=ModelStore.SummaryFor(current());chip.Show(package==null?(wanted==null?"No model":ModelCards.Of(wanted.Id).Name):ModelCards.Of(package.Id).Name,package!=null?"ready":wanted!=null&&ModelStore.Downloading(wanted.Id)?"downloading":"missing",package?.Id);
        ToolTip=Tip("Summary model for the next summary or Rebuild all · "+(package==null?"No model selected · Summary is not possible until one is downloaded and chosen":SummaryRatings.Of(package.Id).Character)+"\nModels are downloaded and removed in Settings › Models or here.");
        foreach(var pair in rows){
            bool present=ModelStore.Installed(pair.Key),chosen=pair.Key==package?.Id;var item=ModelStore.Get(pair.Key);var progress=ModelStore.Progress(pair.Key);
            cards[pair.Key].ShowState(present);cards[pair.Key].Mark(chosen,present);
            AppTheme.Bind(pair.Value,Control.BackgroundProperty,ModelCards.RowBackground(chosen,present));AppTheme.Bind(pair.Value,Control.BorderBrushProperty,"Clear");AutomationProperties.SetItemStatus(pair.Value,chosen?"Selected":"Not selected");
        }
        AvailabilityChanged?.Invoke();
    }
}
