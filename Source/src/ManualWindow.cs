using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TkaScribe;

// The manual in the app. It shows the pages of the generated manual.json (scripts/make-manual.py), the same as the offline HTML manual:
// since 0.15.6.3 (user request 2026-12-31) one page per topic, with search and contents in a left column like the one of the settings.
internal sealed class ManualWindow : Window
{
    internal sealed class Node { public string Tag {get;set;}="";public string Text {get;set;}="";public Dictionary<string,string> Attrs {get;set;}=new();public List<Node> Children {get;set;}=new(); }
    internal sealed class Manual { public string Build {get;set;}="";public Node Body {get;set;}=new(); }
    // One page: its article and, once shown, its document with the places links can jump to.
    internal sealed class Page(string id,string group,string label,Node body){
        public string Id=>id;public string Group=>group;public string Label=>label;public Node Body=>body;
        public FlowDocument? Document;public readonly Dictionary<string,Block> Anchors=new();public readonly Dictionary<string,Action> Open=new();
    }
    internal sealed record Hit(string Title,string Where,string Target,string Text,bool Top);
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    const double PictureWidth=420,WideWidth=900,NavLeast=200;
    readonly List<Page> pages=new();readonly List<Hit> index=new();readonly Dictionary<string,Button> tabs=new();
    readonly List<Image> images=new();readonly HashSet<Image> wide=new();
    readonly RichTextBox viewer=new(){Name="ManualPage",IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(0),Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly TextBox query=new(){Name="ManualSearch",Height=30,Padding=new Thickness(8,4,8,4)};
    readonly StackPanel contents=new(){Name="ManualContents"},results=new(){Name="ManualResults",Visibility=Visibility.Collapsed};
    readonly string? directory;Page current;Page building;
    internal bool EmbeddedFallback=>directory==null;
    internal IReadOnlyList<Page> Pages=>pages;internal Page Current=>current;internal TextBox Query=>query;internal StackPanel Results=>results;internal RichTextBox Viewer=>viewer;
    internal IReadOnlyDictionary<string,Button> Tabs=>tabs;
    internal int ImageCount=>pages.Sum(p=>AllImages(p.Body).Count());
    internal int WideImageCount=>wide.Count;internal int CalloutCount {get;private set;}internal int CardCount {get;private set;}internal int PinCount {get;private set;}internal int FoldCount {get;private set;}
    internal string PlainText {get;}
    // 0.12.7: opens near the button it was opened from, on the monitor of the main window. 0.15.6.3: at a page or section, when one is named.
    internal static void ShowFor(Window owner,FrameworkElement? anchor=null,string? section=null){
        var window=owner.OwnedWindows.OfType<ManualWindow>().FirstOrDefault();
        if(window==null){window=new ManualWindow(AppTheme.Mode(owner)){Owner=owner};WindowPlacement.PlaceNear(window,owner,anchor);window.Show();}
        else{if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();}
        if(section!=null)window.Go(section);
    }
    static Stream Embedded(string file)=>Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.Manual."+Path.GetFileName(file))??throw new FileNotFoundException("Embedded manual asset missing",file);
    internal ManualWindow(string theme,bool forceEmbedded=false){
        Title="Introduction & Manual · tka-Scribe";Width=Math.Min(1100,SystemParameters.WorkArea.Width*.92);Height=SystemParameters.WorkArea.Height*.9;MinWidth=Math.Min(560,Width);MinHeight=Math.Min(320,Height);WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=AppTheme.UiFont;FontSize=14;UseLayoutRounding=true;Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        // 0.15.1.1: the manual lives in Portable\Manual (until 0.15.1.0 beside Portable)
        Manual? manual=null;string candidate=Path.GetFullPath(Path.Combine(PortablePaths.ProgramRoot,"Manual"));
        if(!Directory.Exists(candidate))candidate=Path.GetFullPath(Path.Combine(PortablePaths.ProgramRoot,"..","Manual"));
        if(!forceEmbedded)try{var content=JsonSerializer.Deserialize<Manual>(File.ReadAllText(Path.Combine(candidate,ProgramLanguage.ManualFile)),Json);if(content?.Build==BuildInfo.Display&&AllImages(content.Body).All(f=>File.Exists(ImagePath(candidate,f)))){manual=content;directory=candidate;}}catch(IOException){}catch(JsonException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        // 0.15.0.1: an older build without the German manual falls back to the English one
        if(manual==null){using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.Manual."+ProgramLanguage.ManualFile)??Embedded("manual.json");manual=JsonSerializer.Deserialize<Manual>(input,Json)??throw new InvalidDataException("Missing manual contents");}
        if(manual.Build!=BuildInfo.Display)throw new InvalidDataException("Manual and application build identities differ");
        foreach(var n in manual.Body.Children.Where(n=>n.Tag=="article"))pages.Add(new(n.Attrs["id"],n.Attrs["data-group"],n.Attrs["data-nav"],n));
        if(pages.Count==0)throw new InvalidDataException("The manual has no pages");
        current=building=pages[0];foreach(var page in pages)Index(page);PlainText=manual.Build+"\n"+string.Join("\n",pages.Select(p=>p.Label+"\n"+Text(p.Body)));

        var root=new DockPanel{Margin=new Thickness(16)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=root;
        var heading=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var close=new Button{Content="Close",ToolTip="Close Introduction & Manual",Padding=new Thickness(12,4,12,4)};AutomationProperties.SetName(close,"Close Introduction & Manual");DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);close.Click+=(_,_)=>Close();
        heading.Children.Add(new TextBlock{Text="tka-Scribe · "+BuildInfo.Display,FontSize=20,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});

        // Left column: search, then the contents in groups (the look of the settings list), replaced by the results while something is typed.
        double navWidth=NavWidth(VisualTreeHelper.GetDpi(this).PixelsPerDip);var side=new DockPanel{Width=navWidth,Margin=new Thickness(0,0,16,0)};DockPanel.SetDock(side,Dock.Left);root.Children.Add(side);
        var hint=new TextBlock{Text="Search the manual",IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(11,0,8,0),TextTrimming=TextTrimming.CharacterEllipsis};AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");
        var field=new Grid{Margin=new Thickness(0,0,4,8)};field.Children.Add(query);field.Children.Add(hint);DockPanel.SetDock(field,Dock.Top);side.Children.Add(field);
        AutomationProperties.SetName(query,"Search the manual");query.ToolTip="Search the manual (Ctrl+F)";
        var lists=new StackPanel{Margin=new Thickness(0,0,4,0)};lists.Children.Add(contents);lists.Children.Add(results);
        side.Children.Add(new ScrollViewer{Content=lists,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
        AutomationProperties.SetName(contents,"Contents of the manual");
        foreach(var group in pages.GroupBy(p=>p.Group)){
            contents.Children.Add(GroupTitle(group.Key));
            foreach(var page in group){var button=NavButton(page.Label,null,new Thickness(12,0,0,0));button.Click+=(_,_)=>Go(page.Id);tabs[page.Id]=button;contents.Children.Add(button);}
        }
        query.TextChanged+=(_,_)=>{hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;ShowResults();};
        query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&results.Children.OfType<Button>().FirstOrDefault() is {} first){first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));e.Handled=true;}};

        AppTheme.Bind(viewer,Control.BackgroundProperty,"Card");AppTheme.Bind(viewer,Control.ForegroundProperty,"Ink");
        var card=new Border{Child=viewer,Padding=new Thickness(24,16,8,16),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        viewer.SizeChanged+=(_,_)=>Fit();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){if(query.IsKeyboardFocusWithin&&query.Text.Length>0)query.Clear();else Close();e.Handled=true;}
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){query.Focus();query.SelectAll();e.Handled=true;}
        };
        Go(pages[0].Id);
    }
    double NavWidth(double dpi)=>Math.Max(NavLeast,Math.Ceiling(pages.Max(p=>new FormattedText(p.Label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(AppTheme.UiFont,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),14,Brushes.Black,dpi).WidthIncludingTrailingWhitespace))+12+24+4+SystemParameters.VerticalScrollBarWidth); // the scroll bar takes room when the window is low
    static TextBlock GroupTitle(string text){var title=Localization.Keep(new TextBlock{Text=text,FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,2)});AppTheme.Bind(title,TextBlock.ForegroundProperty,"Muted");return title;}
    static Button NavButton(string title,string? where,Thickness margin){
        var text=new StackPanel();var line=Localization.Keep(new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap});text.Children.Add(line);
        if(where!=null){var small=Localization.Keep(new TextBlock{Text=where,FontSize=12,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Normal});AppTheme.Bind(small,TextBlock.ForegroundProperty,"Muted");text.Children.Add(small);}
        var button=new Button{Content=text,Padding=new Thickness(10,2,10,2),Margin=new Thickness(margin.Left,0,0,1),MinHeight=26,HorizontalContentAlignment=HorizontalAlignment.Left};button.SetResourceReference(StyleProperty,"NavButton");
        line.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=button});AutomationProperties.SetName(button,title);return button;
    }

    // Shows the page of an id; a section is scrolled into view, a fold-out is opened.
    internal void Go(string target){
        var page=pages.FirstOrDefault(p=>p.Id==target)??pages.FirstOrDefault(p=>Descendants(p.Body).Any(n=>n.Attrs.GetValueOrDefault("id")==target));if(page==null)return;
        current=page;page.Document??=Build(page);if(viewer.Document!=page.Document)viewer.Document=page.Document;Fit();
        foreach(var (id,button) in tabs){
            bool on=id==page.Id;button.FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;AutomationProperties.SetItemStatus(button,on?"Current page":"");
            if(on){AppTheme.Bind(button,Control.BackgroundProperty,"Selection");AppTheme.Bind(button,Control.ForegroundProperty,"AccentLabel");}else{button.ClearValue(Control.BackgroundProperty);button.ClearValue(Control.ForegroundProperty);}
        }
        tabs[page.Id].BringIntoView();
        if(page.Open.TryGetValue(target,out var open))open();
        if(target==page.Id)viewer.ScrollToHome();else Dispatcher.BeginInvoke(new Action(()=>ScrollTo(page,target)),System.Windows.Threading.DispatcherPriority.Loaded);
    }
    void ScrollTo(Page page,string target){
        if(current!=page||!page.Anchors.TryGetValue(target,out var block))return;viewer.UpdateLayout();
        var place=block.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
        if(place.IsEmpty)block.BringIntoView();else viewer.ScrollToVerticalOffset(Math.Max(0,viewer.VerticalOffset+place.Top-8));
    }

    // Search: pages, sections and fold-outs that contain all words; a match in a title comes first.
    void Index(Page page){
        index.Add(new(page.Label,page.Group,page.Id,Flat(page.Label+" "+string.Join(" ",page.Body.Children.Where(n=>n.Tag=="h1"||Classes(n).Contains("lead")).Select(Text))),true));
        var all=page.Body.Children;
        for(int i=0;i<all.Count;i++)if(all[i].Tag=="h2"&&all[i].Attrs.TryGetValue("id",out var id)){
            string text=Text(all[i]);for(int k=i+1;k<all.Count&&all[k].Tag!="h2";k++)if(all[k].Tag!="details")text+=" "+Text(all[k]);
            index.Add(new(Text(all[i]).Trim(),page.Label,id,Flat(text),false));
        }
        foreach(var n in Descendants(page.Body).Where(n=>n.Tag=="details"))index.Add(new(Text(n.Children.First(c=>c.Tag=="summary")).Trim(),page.Label,n.Attrs["id"],Flat(Text(n)),false));
    }
    static string Flat(string text)=>Clean(text).ToLowerInvariant();
    internal IReadOnlyList<Hit> Search(string text){
        var words=text.ToLowerInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries);if(words.Length==0)return [];
        return index.Where(h=>words.All(h.Text.Contains)).OrderByDescending(h=>words.All(h.Title.ToLowerInvariant().Contains)).ThenByDescending(h=>h.Top).Take(14).ToArray();
    }
    void ShowResults(){
        bool searching=!string.IsNullOrWhiteSpace(query.Text);contents.Visibility=searching?Visibility.Collapsed:Visibility.Visible;results.Visibility=searching?Visibility.Visible:Visibility.Collapsed;results.Children.Clear();if(!searching)return;
        var hits=Search(query.Text);
        if(hits.Count==0){var none=new TextBlock{Text="Nothing found. Try another word.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};AppTheme.Bind(none,TextBlock.ForegroundProperty,"Muted");results.Children.Add(none);}
        foreach(var hit in hits){var button=NavButton(hit.Title,hit.Where,new Thickness(0));button.Click+=(_,_)=>Go(hit.Target);results.Children.Add(button);}
    }

    // Original size (DIP) at most: 420 for pictures, 900 for wide diagrams and the numbered picture. The captures are 192 DPI, so they stay sharp at 200 % scaling.
    double ShownWidth(Image image)=>Math.Min(image.MaxWidth,wide.Contains(image)?WideWidth:PictureWidth);
    void Fit(){foreach(var image in images)image.Width=Math.Min(ShownWidth(image),Math.Max(100,viewer.ActualWidth-36));}
    internal bool ImagesInOriginalSize=>images.All(i=>i.Source is BitmapSource b&&i.MaxWidth<=b.Width+.5&&i.Width<=i.MaxWidth&&i.StretchDirection==StretchDirection.DownOnly);
    // For the tests: every page as a document, not only the ones that were opened.
    internal void BuildAll(){foreach(var page in pages)page.Document??=Build(page);Fit();}
    static string ImagePath(string root,string relative){var path=Path.GetFullPath(Path.Combine(root,relative));if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Manual asset outside its folder");return path;}
    static IEnumerable<string> AllImages(Node n)=>n.Tag=="img"?[n.Attrs["src"]]:n.Children.SelectMany(AllImages);

    FlowDocument Build(Page page){
        building=page;var document=new FlowDocument{PagePadding=new Thickness(0,0,12,0),FontFamily=AppTheme.UiFont,FontSize=14,ColumnWidth=double.PositiveInfinity};
        AppTheme.Bind(document,FlowDocument.ForegroundProperty,"Ink");AppTheme.Bind(document,FlowDocument.BackgroundProperty,"Card");
        var where=new Paragraph(new Run(page.Group)){FontSize=12,Margin=new Thickness(0)};AppTheme.Bind(where,TextElement.ForegroundProperty,"Muted");document.Blocks.Add(where);
        foreach(var block in page.Body.Children.SelectMany(Blocks))document.Blocks.Add(block);
        document.Blocks.Add(Pager(page));return document;
    }
    // Back and next at the end of a page.
    Block Pager(Page page){
        int at=pages.IndexOf(page);var row=new DockPanel{LastChildFill=false};
        Button Step(Page to,string word,Dock dock){var button=NavButton(to.Label,Localization.T(word),new Thickness(0));button.Name="Manual"+word;button.HorizontalContentAlignment=dock==Dock.Left?HorizontalAlignment.Left:HorizontalAlignment.Right;foreach(var t in ((StackPanel)button.Content).Children.OfType<TextBlock>())t.TextAlignment=dock==Dock.Left?TextAlignment.Left:TextAlignment.Right;var both=(StackPanel)button.Content;var small=both.Children[1];both.Children.RemoveAt(1);both.Children.Insert(0,small);DockPanel.SetDock(button,dock);button.Click+=(_,_)=>Go(to.Id);return button;}
        if(at>0)row.Children.Add(Step(pages[at-1],"Back",Dock.Left));if(at+1<pages.Count)row.Children.Add(Step(pages[at+1],"Next",Dock.Right));
        var line=new Border{Child=row,BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,8,0,0)};AppTheme.Bind(line,Border.BorderBrushProperty,"Line");return new BlockUIContainer(line){Margin=new Thickness(0,24,0,8)};
    }

    IEnumerable<Block> Blocks(Node n){
        if(n.Tag=="#text"){if(!string.IsNullOrWhiteSpace(n.Text))yield return Paragraph(n);yield break;}
        if(n.Tag=="img"){yield return Picture(n);yield break;}
        if(n.Tag=="details"){yield return Fold(n);yield break;}
        if(n.Tag=="table"){yield return Grid(n);yield break;}
        if(n.Tag=="ul"&&Classes(n).Contains("links")){yield return Links(n);yield break;}
        if(n.Tag is "ul" or "ol"){yield return Classes(n).Contains("steps")?Steps(n):Classes(n).Contains("legend")?Legend(n):List(n);yield break;}
        if(n.Tag=="div"){
            var classes=Classes(n);
            if(classes.Contains("tasks")){yield return Tasks(n);yield break;}
            if(classes.Contains("shot")){yield return Numbered(n);yield break;}
            if(classes.Contains("box")){
                var box=new Section{Padding=new Thickness(14,6,12,6),Margin=new Thickness(0,8,0,16)};foreach(var block in n.Children.SelectMany(Blocks)){block.Margin=new Thickness(0,4,0,4);box.Blocks.Add(block);}
                AppTheme.Bind(box,Block.BackgroundProperty,classes.Contains("warn")?"OrangeMuted":"Selection");CalloutCount++;yield return box;yield break;
            }
        }
        if(n.Tag is "p" or "h1" or "h2" or "h3" or "figcaption"){
            var p=Paragraph(n);
            if(n.Tag is "h1" or "h2" or "h3"){p.LineHeight=double.NaN;p.FontSize=n.Tag=="h1"?20:n.Tag=="h2"?16:14;p.FontWeight=FontWeights.SemiBold;p.Margin=n.Tag=="h1"?new Thickness(0,2,0,4):new Thickness(0,24,0,6);}
            if(Classes(n).Contains("lead")){p.Margin=new Thickness(0,0,0,16);AppTheme.Bind(p,TextElement.ForegroundProperty,"Muted");}
            if(n.Tag=="figcaption"){p.FontSize=12;p.Margin=new Thickness(0,0,0,16);AppTheme.Bind(p,TextElement.ForegroundProperty,"Muted");}
            if(n.Attrs.TryGetValue("id",out var id))building.Anchors[id]=p;yield return p;yield break;
        }
        foreach(var block in n.Children.SelectMany(Blocks))yield return block;
    }
    // A picture; its description is the tooltip and the name for screen readers.
    Image Load(Node n){
        using var input=directory==null?Embedded(n.Attrs["src"]):File.OpenRead(ImagePath(directory,n.Attrs["src"]));
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=input;bitmap.EndInit();bitmap.Freeze();string alt=n.Attrs.GetValueOrDefault("alt","Manual image");
        var image=Localization.Keep(new Image{Source=bitmap,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxWidth=bitmap.Width,HorizontalAlignment=HorizontalAlignment.Left});AutomationProperties.SetName(image,alt);RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);images.Add(image);return image;
    }
    Block Picture(Node n){var image=Load(n);if(Classes(n).Contains("wide"))wide.Add(image);image.Width=ShownWidth(image);return new BlockUIContainer(image){Margin=new Thickness(0,8,0,6)};}

    // The picture with numbers: a number and its line in the list below light up together.
    readonly Dictionary<string,Border> pins=new();readonly Dictionary<string,ListItem> places=new();
    void Mark(string? n){
        foreach(var (key,pin) in pins)AppTheme.Bind(pin,Border.BackgroundProperty,key==n?"Navy":"Ink");
        foreach(var (key,item) in places)if(key==n)AppTheme.Bind(item,Block.BackgroundProperty,"Selection");else item.ClearValue(Block.BackgroundProperty);
    }
    Block Numbered(Node n){
        var image=Load(n.Children.First(c=>c.Tag=="img"));wide.Add(image);image.Width=ShownWidth(image);
        var layer=new Canvas();var host=new Grid{HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(11,0,0,0)};host.Children.Add(image);host.Children.Add(layer);
        foreach(var c in n.Children.Where(c=>Classes(c).Contains("pin"))){
            string key=c.Attrs["data-n"];var at=Regex.Matches(c.Attrs["style"],@"(left|top):([\d.]+)%").ToDictionary(m=>m.Groups[1].Value,m=>double.Parse(m.Groups[2].Value.StartsWith('.')?"0"+m.Groups[2].Value:m.Groups[2].Value,CultureInfo.InvariantCulture)/100);
            var label=Localization.Keep(new TextBlock{Text=key,FontSize=12,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});AppTheme.Bind(label,TextBlock.ForegroundProperty,"Card");
            var pin=new Border{Child=label,Width=22,Height=22,CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1.5)};AppTheme.Bind(pin,Border.BackgroundProperty,"Ink");AppTheme.Bind(pin,Border.BorderBrushProperty,"Card");
            pin.MouseEnter+=(_,_)=>Mark(key);pin.MouseLeave+=(_,_)=>Mark(null);pins[key]=pin;layer.Children.Add(pin);PinCount++;
            image.SizeChanged+=(_,_)=>{Canvas.SetLeft(pin,at["left"]*image.ActualWidth-11);Canvas.SetTop(pin,at["top"]*image.ActualHeight-11);};
        }
        return new BlockUIContainer(host){Margin=new Thickness(0,8,0,8)};
    }
    Block Legend(Node n){
        var list=(System.Windows.Documents.List)List(n);int i=0;
        foreach(var item in list.ListItems){string key=(++i).ToString(CultureInfo.InvariantCulture);places[key]=item;item.MouseEnter+=(_,_)=>Mark(key);item.MouseLeave+=(_,_)=>Mark(null);}
        return list;
    }
    Block List(Node n){
        var list=new System.Windows.Documents.List{MarkerStyle=n.Tag=="ol"?TextMarkerStyle.Decimal:TextMarkerStyle.Disc,Margin=new Thickness(0,4,0,12),Padding=new Thickness(24,0,0,0)};
        foreach(var li in n.Children.Where(x=>x.Tag=="li")){var p=Paragraph(li);p.Margin=new Thickness(0,2,0,4);list.ListItems.Add(new ListItem(p));}return list;
    }
    // Short links in two columns without bullets, read from top to bottom.
    Block Links(Node n){
        var items=n.Children.Where(x=>x.Tag=="li").ToArray();int half=(items.Length+1)/2;var table=new Table{CellSpacing=0,Margin=new Thickness(0,0,0,8)};for(int i=0;i<2;i++)table.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});var rows=new TableRowGroup();table.RowGroups.Add(rows);
        for(int i=0;i<half;i++){var row=new TableRow();foreach(int at in new[]{i,i+half}){var p=at<items.Length?Paragraph(items[at]):new Paragraph();p.Margin=new Thickness(0,2,12,4);row.Cells.Add(new TableCell(p));}rows.Rows.Add(row);}
        return table;
    }
    // Steps: a number in a circle, the title in bold, the explanation below it.
    Block Steps(Node n){
        const double indent=40,circleSize=26;var steps=new Section{Margin=new Thickness(0,8,0,8)};int i=0;
        foreach(var li in n.Children.Where(x=>x.Tag=="li")){
            var number=Localization.Keep(new TextBlock{Text=(++i).ToString(CultureInfo.InvariantCulture),FontSize=14,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});AppTheme.Bind(number,TextBlock.ForegroundProperty,"AccentText");
            var circle=new Border{Child=number,Width=circleSize,Height=circleSize,CornerRadius=new CornerRadius(circleSize/2),Margin=new Thickness(0,0,indent-circleSize,0)};AppTheme.Bind(circle,Border.BackgroundProperty,"Navy");
            var title=li.Children.First(c=>c.Tag=="strong");var head=new Paragraph(new InlineUIContainer(circle){BaselineAlignment=BaselineAlignment.Center}){Margin=new Thickness(indent,0,0,0),TextIndent=-indent,FontWeight=FontWeights.SemiBold};foreach(var inline in title.Children.SelectMany(Inlines))head.Inlines.Add(inline);steps.Blocks.Add(head);
            var rest=Paragraph(new Node{Tag="p",Children=li.Children.Where(c=>c!=title).ToList()});rest.Margin=new Thickness(indent,0,0,12);steps.Blocks.Add(rest);
        }
        return steps;
    }
    Block Grid(Node n){
        var rowsOf=Descendants(n).Where(x=>x.Tag=="tr").ToArray();int columns=rowsOf.Max(r=>r.Children.Count(x=>x.Tag is "td" or "th"));
        var table=new Table{CellSpacing=0,Margin=new Thickness(0,8,0,16)};foreach(double share in columns==3?new[]{2.2,2.2,1.4}:new[]{2.0,3.0})table.Columns.Add(new TableColumn{Width=new GridLength(share,GridUnitType.Star)});var rows=new TableRowGroup();table.RowGroups.Add(rows);
        foreach(var row in rowsOf){
            var r=new TableRow();
            foreach(var cell in row.Children.Where(x=>x.Tag is "td" or "th")){
                var p=Paragraph(cell);p.Margin=new Thickness(0);var c=new TableCell(p){Padding=new Thickness(0,7,12,7),BorderThickness=new Thickness(0,0,0,1)};AppTheme.Bind(c,TableCell.BorderBrushProperty,"Line");
                if(cell.Tag=="th"){p.FontSize=12;c.FontWeight=FontWeights.SemiBold;AppTheme.Bind(c,TextElement.ForegroundProperty,"Muted");}r.Cells.Add(c);
            }
            rows.Rows.Add(r);
        }
        return table;
    }
    // A fold-out: the title is a link (mouse and keyboard), the text appears below it.
    Block Fold(Node n){
        FoldCount++;var title=n.Children.First(c=>c.Tag=="summary");var box=new Section{Margin=new Thickness(0),BorderThickness=new Thickness(0,0,0,1)};AppTheme.Bind(box,Block.BorderBrushProperty,"Line");
        var arrow=new Run("▸");var link=new Hyperlink{TextDecorations=null,FontWeight=FontWeights.SemiBold};AppTheme.Bind(link,TextElement.ForegroundProperty,"Ink");link.Inlines.Add(arrow);link.Inlines.Add(new Run("  "));foreach(var inline in title.Children.SelectMany(Inlines))link.Inlines.Add(inline);
        AutomationProperties.SetName(link,Text(title).Trim());AutomationProperties.SetItemStatus(link,"Closed");
        var head=new Paragraph(link){Margin=new Thickness(0,7,0,7)};box.Blocks.Add(head);Section? text=null;
        void Set(bool open){
            if(open==(text?.Parent!=null))return;
            if(open){if(text==null){text=new Section{Margin=new Thickness(20,0,0,8)};foreach(var block in n.Children.Where(c=>c!=title).SelectMany(Blocks))text.Blocks.Add(block);}box.Blocks.Add(text);Fit();}else box.Blocks.Remove(text);
            arrow.Text=open?"▾":"▸";AutomationProperties.SetItemStatus(link,open?"Open":"Closed");
        }
        link.Click+=(_,_)=>Set(text?.Parent==null);var page=building;page.Open[n.Attrs["id"]]=()=>Set(true);page.Anchors[n.Attrs["id"]]=head;folds.Add(()=>{building=page;Set(true);});return box;
    }
    readonly List<Action> folds=new();
    internal void OpenAll(){BuildAll();foreach(var fold in folds.ToArray())fold();}
    // The tasks of the first page: two cards beside each other, below each other when it is narrow.
    static readonly Dictionary<string,string> TaskIcons=new(){["recording"]="\uE720",["dictation"]="\uE765",["transcribe"]="\uE8AA",["files"]="\uE721"};
    Block Tasks(Node n){
        var grid=new UniformGrid{Columns=2};
        foreach(var a in n.Children.Where(c=>c.Tag=="a")){
            var box=new StackPanel();foreach(var part in a.Children){var t=Localization.Keep(new TextBlock{Text=Text(part).Trim(),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Left});if(part.Tag=="strong"){t.FontWeight=FontWeights.SemiBold;t.Margin=new Thickness(0,0,0,2);AppTheme.Bind(t,TextBlock.ForegroundProperty,"AccentLabel");}else{t.FontWeight=FontWeights.Normal;AppTheme.Bind(t,TextBlock.ForegroundProperty,"Muted");}box.Children.Add(t);}
            string target=a.Attrs["href"][1..];var line=new DockPanel();if(TaskIcons.TryGetValue(target,out var glyph)){var icon=Iconography.Create(glyph);icon.Margin=new Thickness(0,0,12,0);icon.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);}line.Children.Add(box);var button=new Button{Name="ManualTask",Content=line,Padding=new Thickness(14,10,14,10),Margin=new Thickness(0,0,8,8),HorizontalContentAlignment=HorizontalAlignment.Left,VerticalContentAlignment=VerticalAlignment.Top,Height=double.NaN};AppTheme.Bind(button,Control.ForegroundProperty,"AccentLabel");AutomationProperties.SetName(button,Text(a.Children[0]).Trim());button.Click+=(_,_)=>Go(target);grid.Children.Add(button);CardCount++;
        }
        grid.SizeChanged+=(_,_)=>{int columns=grid.ActualWidth<440?1:2;if(grid.Columns!=columns)grid.Columns=columns;};
        return new BlockUIContainer(grid){Margin=new Thickness(0,8,0,8)};
    }

    static string Text(Node n)=>n.Tag=="#text"?Clean(n.Text):string.Join(n.Tag is "article" or "div" or "ul" or "ol" or "li" or "table" or "tr" or "details" or "a"?" ":"",n.Children.Select(Text));
    static string[] Classes(Node n)=>n.Attrs.GetValueOrDefault("class","").Split(' ',StringSplitOptions.RemoveEmptyEntries);
    static IEnumerable<Node> Descendants(Node n)=>n.Children.SelectMany(c=>new[]{c}.Concat(Descendants(c)));
    static string Clean(string text)=>Regex.Replace(text,@"\s+"," ");
    Paragraph Paragraph(Node n){var p=new Paragraph{Margin=new Thickness(0,4,0,10)};p.SetResourceReference(Block.LineHeightProperty,"TextLine");foreach(var inline in n.Tag=="#text"?Inlines(n):n.Children.SelectMany(Inlines))p.Inlines.Add(inline);return p;}
    IEnumerable<Inline> Inlines(Node n){
        if(n.Tag=="#text"){yield return new Run(Clean(n.Text));yield break;}
        if(n.Tag=="br"){yield return new LineBreak();yield break;}
        if(n.Tag=="img")yield break;
        if(n.Tag=="a"){
            var link=new Hyperlink();foreach(var child in n.Children.SelectMany(Inlines))link.Inlines.Add(child);AppTheme.Bind(link,TextElement.ForegroundProperty,"AccentLabel");string target=n.Attrs.GetValueOrDefault("href","");
            link.Click+=(_,_)=>{if(target.StartsWith('#'))Go(target[1..]);};yield return link;yield break;
        }
        if(n.Tag=="kbd"){var key=new Span(new Run("\u2009"+Text(n)+"\u2009")){FontWeight=FontWeights.SemiBold};AppTheme.Bind(key,TextElement.BackgroundProperty,"ToolGroup");yield return key;yield break;}
        if(n.Tag is "strong" or "b" or "em" or "code"){
            Span span=n.Tag=="em"?new Italic():n.Tag=="code"?new Span():new Span{FontWeight=FontWeights.SemiBold};if(n.Tag=="code")AppTheme.Bind(span,TextElement.BackgroundProperty,"ToolGroup");foreach(var child in n.Children.SelectMany(Inlines))span.Inlines.Add(child);yield return span;yield break;
        }
        foreach(var child in n.Children.SelectMany(Inlines))yield return child;
    }
}
