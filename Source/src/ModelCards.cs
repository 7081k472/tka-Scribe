using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace TkaScribe;

// One look for every model, wherever it is chosen (0.12, user decision 2026-12-02, modelled on Handy's model status button):
// - the chip: a status dot, the role, the model name and an arrow (transcription in the status bar, summary in the summary column,
//   translation in the status bar, file transcription and the Models page in Settings);
// - the card: name with badges (Active · Recommended · Installed/Included), one line on what it is for, the two meters Quality and
//   Speed, the size, and a state line for downloads. Quantisation and file names only in the tooltip ("Details").
internal static class ModelCards
{
    internal sealed record Info(string Id,string Kind,string Name,string Purpose,int Quality,int Speed,string Size,bool Recommended,bool Bundled,string Details);
    // 0.15.1.2 (user request 2026-12-13): models that serve several purposes say so in every model list. The chosen transcription model
    // also dictates and transcribes files; the chosen summary model also writes dictation prompts and corrections and answers in Scribe Helper.
    internal static string? UsedFor(string kind)=>kind==ModelStore.Recognition?"Transcription · dictation · files":kind==ModelStore.Summary?"Summary · dictation prompts · Scribe Helper":null;
    internal static string RoleName(string kind)=>kind==ModelStore.Recognition?"Transcription":kind==ModelStore.Summary?"Summary":"Translation";
    internal static Info Of(string id){
        var package=ModelStore.Get(id);
        if(package.Kind==ModelStore.Recognition){
            var p=ModelCatalog.Get(id);
            return new(id,package.Kind,p.ShortName,p.HeaderLanguages+" · "+(p.Translates?"English translation":"original language")+" · "+FirstClause(p),p.Accuracy,p.Speed,package.Size,ModelCatalog.Recommended(id),package.Bundled,p.Identity);
        }
        if(package.Kind==ModelStore.Summary){
            var r=SummaryRatings.Of(id);
            return new(id,package.Kind,package.Title.Split(" · ")[0],SummaryPurpose(id),r.Quality,r.Speed,package.Size,id==ModelStore.RecommendedSummary,package.Bundled,package.Title+"\n"+package.Detail+"\n"+r.Character+"\n\n"+SummaryRatings.Note);
        }
        bool large=id==ModelStore.TranslationLarge;
        return new(id,package.Kind,package.Title.Split(" · ")[0],large?"More accurate translation · 55 languages · slower, needs more memory":"Translates the transcript · 55 languages",large?5:4,large?2:3,package.Size,id==ModelStore.TranslationPackage,package.Bundled,package.Title+"\n"+package.Detail);
    }
    // Design spec 1.10.0, 14.3 (user decision 2026-12-31): the downloaded models, then those still to download; in each group the model in use
    // first, then the recommended ones, then the others by the name shown.
    internal static IEnumerable<string> Sorted(IEnumerable<string> ids,string active,Func<string,bool>? installed=null){
        installed??=id=>ModelStore.Installed(id)&&!ModelStore.Downloading(id);
        return ids.OrderByDescending(installed).ThenByDescending(id=>id==active).ThenByDescending(id=>Of(id).Recommended).ThenBy(id=>Of(id).Name,StringComparer.OrdinalIgnoreCase);
    }
    // The menus of the chips (0.15.4.2): the same order; the downloaded models above a thin line, the others below it.
    internal static (string[] Have,string[] Missing) MenuOrder(IEnumerable<string> ids,Func<string,bool> installed,string active){
        var sorted=Sorted(ids,active,installed).ToArray();return (sorted.Where(installed).ToArray(),sorted.Where(id=>!installed(id)).ToArray());
    }
    internal static Border MenuLine(){var line=new Border{Height=1,Margin=new Thickness(8,4,8,7),IsHitTestVisible=false};AppTheme.Bind(line,Border.BackgroundProperty,"Line");AutomationProperties.SetName(line,"Models not downloaded yet");return line;}
    // 0.14.0.0 (user request 2026-12-09): in every model list a downloaded model keeps the light surface, one still to download is
    // tinted grey; the chosen one keeps the selection tint.
    internal static string RowBackground(bool selected,bool installed,string installedKey="Clear")=>selected?"Selection":installed?installedKey:"Control";
    internal static string? MemoryNote(Info info){
        try{var package=ModelStore.Get(info.Id);return MemoryCheck.CardNote(MemoryCheck.Need(package.Files.Sum(f=>f.Bytes),info.Kind==ModelStore.Summary?8192:info.Kind==ModelStore.Recognition?0:4096));}catch{return null;}
    }
    // The first thing worth saying about a model; what the line already says (languages, output) and technical wording is left out (0.15.4.2).
    static string FirstClause(RecognitionProfile p){var parts=p.Character.Split(" · ");return parts.FirstOrDefault(x=>x is not ("Default" or "Original language" or "Chunked decoding")&&x!=p.Languages&&x!=p.HeaderLanguages)??parts[0];}
    static string SummaryPurpose(string id)=>id switch{
        "qwen3.5-2b-q4"=>"Fast · summaries and dictation prompts on any PC",
        "qwen3.5-4b-q4"=>"Medium · better dictation prompts, still quick",
        "qwen3.5-9b-q4"=>"Balanced · better summaries of long meetings",
        "qwen3.6-35b-a3b-iq4xs"=>"Best quality · needs about 16 GB RAM",
        "bonsai-2.5-27b-q2"=>"Large ternary 27B model · slow on the CPU, better with a GPU",
        _=>"Summaries and dictation prompts"};
    // ---- the chip ----
    internal sealed class Chip
    {
        internal readonly Border Dot=new(){Width=8,Height=8,CornerRadius=new CornerRadius(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
        internal readonly TextBlock Role=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
        internal readonly TextBlock Name=new(){FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        internal readonly TextBlock Extra=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,0,0)};
        // 0.12.9.3 (user decision 2026-12-06, dropdown variant 3): the same chevron as every drop-down list, turned up while the menu is open.
        internal readonly System.Windows.Shapes.Path Arrow=Chevron(new Thickness(8,0,0,0));
        internal void SetOpen(bool open)=>Arrow.RenderTransform=new RotateTransform(open?180:0);
        internal readonly DockPanel Content=new(){LastChildFill=true};
        internal Chip(string kind){
            Role.Text=RoleName(kind);AppTheme.Bind(Role,TextBlock.ForegroundProperty,"Muted");AppTheme.Bind(Extra,TextBlock.ForegroundProperty,"Muted");
            DockPanel.SetDock(Dot,Dock.Left);DockPanel.SetDock(Role,Dock.Left);DockPanel.SetDock(Arrow,Dock.Right);DockPanel.SetDock(Extra,Dock.Right);
            Content.Children.Add(Dot);Content.Children.Add(Role);Content.Children.Add(Arrow);Content.Children.Add(Extra);Content.Children.Add(Name);
            ToolTipService.SetShowOnDisabled(Dot,true);
            void Refresh()=>Content.Dispatcher.BeginInvoke(UpdateDot);
            Content.Loaded+=(_,_)=>{ModelResidency.Changed-=Refresh;ModelResidency.Changed+=Refresh;UpdateDot();};Content.Unloaded+=(_,_)=>ModelResidency.Changed-=Refresh;
        }
        // 0.12.9.9 (user request 2026-12-07): the dot tells whether the model is in memory - primary colour (dark blue / dark petrol) = installed,
        // not loaded; attention colour (orange / amber) = loaded; muted grey = not installed. Downloading counts as not loaded.
        string? modelId;string state="missing";
        internal string DotKey {get;private set;}="Muted";
        internal void Show(string name,string state,string? id=null){
            full=name;this.state=state;modelId=id;UpdateDot();
            Extra.Text=state switch{"downloading"=>"· downloading","missing"=>"· not installed","loading"=>"· loading",_=>""};Apply();
        }
        void UpdateDot(){
            bool loaded=state=="ready"&&ModelResidency.IsLoaded(modelId);
            DotKey=state=="missing"?"Muted":loaded?"Orange":"Navy";AppTheme.Bind(Dot,Border.BackgroundProperty,DotKey);
            Dot.ToolTip=state=="missing"?"Not installed":loaded?"Loaded in memory":state=="downloading"?"Downloading · not loaded":"Installed · not loaded yet (loads when needed)";
            AutomationProperties.SetName(Dot,(string)Dot.ToolTip);
        }
        // 0.12.9.7 (user request 2026-12-06): the chip row is one line with the load display. When room is short, the state words are left out
        // and the model name is shortened in the middle ("Parakeet…Ultra", start and end stay); hovering the name shows it in full.
        string full="";double? nameLimit;bool extraShown=true;
        internal string FullName=>full;
        internal bool Shortened=>Name.Text!=full;
        internal void Limit(double? nameWidth,bool showExtra){if(nameLimit==nameWidth&&extraShown==showExtra)return;nameLimit=nameWidth;extraShown=showExtra;Apply();}
        void Apply(){
            Name.Text=nameLimit is double w?MiddleEllipsis(full,w,s=>TextWidth(s,Name)):full;Name.ToolTip=Shortened?full:null;ToolTipService.SetShowOnDisabled(Name,true);
            Extra.Visibility=extraShown&&Extra.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        }
        internal double NameNatural=>TextWidth(full,Name)+1;
        internal double ExtraNatural=>Extra.Text.Length==0?0:TextWidth(Extra.Text,Extra)+Extra.Margin.Left+1;
    }
    internal static double TextWidth(string text,TextBlock style){
        double dpi=1;try{dpi=VisualTreeHelper.GetDpi(style).PixelsPerDip;}catch(Exception){}
        return new FormattedText(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(style.FontFamily,style.FontStyle,style.FontWeight,style.FontStretch),style.FontSize,Brushes.Black,dpi).WidthIncludingTrailingWhitespace;
    }
    // Shortens in the middle: as many characters as fit, the start a little longer than the end, joined by "…".
    internal static string MiddleEllipsis(string text,double max,Func<string,double> width){
        if(width(text)<=max||text.Length<3)return text;
        static string Cut(string t,int keep){int head=(keep+1)/2,tail=keep-head;return t[..head].TrimEnd()+"…"+t[^tail..].TrimStart();}
        int low=0,high=text.Length-1;
        while(low<high){int mid=(low+high+1)/2;if(width(Cut(text,mid))<=max)low=mid;else high=mid-1;}
        return Cut(text,Math.Max(2,low));
    }
    // The chevron of every drop-down (same geometry as the ComboBox template in PrecisionStyles): 8 x 4, rounded, muted.
    internal const string ChevronData="M 0 0 L 4 4 L 8 0";
    internal static System.Windows.Shapes.Path Chevron(Thickness margin){
        var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(ChevronData),StrokeThickness=1.75,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=8,Height=4,Stretch=Stretch.None,Margin=margin,VerticalAlignment=VerticalAlignment.Center,RenderTransformOrigin=new Point(.5,.5),IsHitTestVisible=false};
        p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Muted");return p;
    }
    internal const double ChipHeight=30,ChipRadius=8;
    // The button style of every chip: 0.12.9.3 the same height, corners and chevron as the drop-down lists, tinted in the accent (models are their own role).
    internal static void StyleChip(Button button){
        var t=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border),"Back");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(ChipRadius));border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.PaddingProperty,new Thickness(10,2,10,2));
        // 0.12.9 (design variant D): a tinted chip without outline; the outline appears on hover and focus.
        border.SetResourceReference(Border.BackgroundProperty,"ChipSurface");border.SetValue(Border.BorderBrushProperty,Brushes.Transparent);
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);t.VisualTree=border;
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BorderBrushProperty,new DynamicResourceExtension("Accent"),"Back"));t.Triggers.Add(hover);
        var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};focus.Setters.Add(new Setter(Border.BorderBrushProperty,new DynamicResourceExtension("Accent"),"Back"));t.Triggers.Add(focus);
        var off=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};off.Setters.Add(new Setter(UIElement.OpacityProperty,.7));t.Triggers.Add(off);
        button.Template=t;button.Height=ChipHeight;button.MinHeight=0;button.Cursor=System.Windows.Input.Cursors.Hand;button.SetResourceReference(Control.ForegroundProperty,"Ink");
    }
    // ---- the card ----
    internal sealed class Card
    {
        internal readonly Grid Root=new(){Margin=new Thickness(0,0,34,0)};
        internal readonly WrapPanel Badges=new(){VerticalAlignment=VerticalAlignment.Center};
        internal readonly TextBlock Uses=new(){Name="ModelUsedFor",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,0,0)};
        internal readonly TextBlock State=new(){FontSize=12,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0),Visibility=Visibility.Collapsed};
        internal readonly Info Model;readonly TextBlock size;
        internal Card(Info info,bool trashSpace=true){
            Model=info;if(!trashSpace)Root.Margin=new Thickness(0);
            var text=new StackPanel();Root.Children.Add(text);
            var title=new WrapPanel();var name=new TextBlock{Text=info.Name,FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};title.Children.Add(name);title.Children.Add(Badges);
            if(UsedFor(info.Kind) is {} uses){Uses.Text=uses;AppTheme.Bind(Uses,TextBlock.ForegroundProperty,"Secondary");title.Children.Add(Uses);}
            text.Children.Add(title);
            var purpose=new TextBlock{Text=info.Purpose,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,3)};AppTheme.Bind(purpose,TextBlock.ForegroundProperty,"Muted");text.Children.Add(purpose);
            var meters=new WrapPanel();meters.Children.Add(Meter("Quality",info.Quality));meters.Children.Add(Meter("Speed",info.Speed));size=new TextBlock{Text=info.Size,FontSize=12,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(size,TextBlock.ForegroundProperty,"Muted");meters.Children.Add(size);text.Children.Add(meters);
            // 0.12.5: a note when the model is large for the memory of this PC (an estimate, see MemoryCheck).
            if(MemoryNote(info) is {} note){var memory=new TextBlock{Text=note,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};AppTheme.Bind(memory,TextBlock.ForegroundProperty,"AttentionText");text.Children.Add(memory);}
            AppTheme.Bind(State,TextBlock.ForegroundProperty,"AttentionText");text.Children.Add(State);
        }
        // Badges: Active (the chosen one), Recommended, Included (comes with the app) or Installed (downloaded). 0.14.0.0 (user request
        // 2026-12-09): the active model also shows whether it is included or installed.
        internal void Mark(bool active,bool installed){
            Badges.Children.Clear();
            if(active)Badges.Children.Add(Badge("Active","Navy","AccentText"));
            if(Model.Recommended)Badges.Children.Add(Badge("Recommended","OrangeMuted","AttentionText"));
            if(installed)Badges.Children.Add(Badge(Model.Bundled?"Included":"Installed","Control","Secondary"));
        }
        // The download line: progress, error or the size to download; hidden when installed.
        internal void ShowState(bool installed){
            var progress=ModelStore.Progress(Model.Id);string bytes=ModelStore.Get(Model.Id).Size;size.Text=bytes; // TinyASR: the size follows the chosen languages
            State.Text=installed?"":ModelStore.Downloading(Model.Id)&&progress!=null?$"Downloading {progress.Percent} % · {ModelStore.Size(progress.Done)} of {bytes} · click to pause":progress?.Error is {} error?error+" · click to continue":$"Not installed · click to download {bytes}";
            State.Visibility=installed?Visibility.Collapsed:Visibility.Visible;
        }
    }
    static Border Badge(string text,string background,string foreground){var b=new Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(7,0,7,1),Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock{Text=text,FontSize=12,FontWeight=FontWeights.SemiBold}};AppTheme.Bind(b,Border.BackgroundProperty,background);((TextBlock)b.Child).SetResourceReference(TextBlock.ForegroundProperty,foreground);AutomationProperties.SetName(b,text);return b;}
    internal static FrameworkElement Meter(string label,int value){
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center,ToolTip=$"{label}: {value} of 5 (relative guidance, not a benchmark)"};
        var caption=new TextBlock{Text=label,FontSize=12,Margin=new Thickness(0,0,5,0)};AppTheme.Bind(caption,TextBlock.ForegroundProperty,"Secondary");row.Children.Add(caption);
        var bars=new UniformGrid{Rows=1,Columns=5,Width=56,Height=4,VerticalAlignment=VerticalAlignment.Center};for(int i=0;i<5;i++){var bar=new Border{Margin=new Thickness(0,0,i==4?0:2,0),CornerRadius=new CornerRadius(2)};AppTheme.Bind(bar,Border.BackgroundProperty,i<value?"Orange":"Line");bars.Children.Add(bar);}row.Children.Add(bars);
        AutomationProperties.SetName(row,label+": "+value+" of 5");return row;
    }
    internal static TextBlock Tip(string text)=>new(){Text=text,MaxWidth=520,TextWrapping=TextWrapping.Wrap,FontSize=12};
}
