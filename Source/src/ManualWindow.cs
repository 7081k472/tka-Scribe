using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TkaScribe;

// The offline HTML manual and this native view share the generated manual.json tree.
internal sealed class ManualWindow : Window
{
    internal sealed class Node { public string Tag {get;set;}="";public string Text {get;set;}="";public Dictionary<string,string> Attrs {get;set;}=new();public List<Node> Children {get;set;}=new(); }
    internal sealed class Manual { public string Build {get;set;}="";public Node Body {get;set;}=new(); }
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    readonly Dictionary<string,Block> anchors=new();readonly List<Image> images=new();readonly HashSet<Image> wide=new();
    internal int WideImageCount=>wide.Count;internal int CalloutCount {get;private set;}
    readonly RichTextBox viewer=new(){IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(0),Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly string? directory;
    internal bool EmbeddedFallback=>directory==null;
    internal int ImageCount=>images.Count;
    internal string PlainText=>new TextRange(viewer.Document.ContentStart,viewer.Document.ContentEnd).Text;
    // 0.12.7: opens near the button it was opened from, on the monitor of the main window.
    internal static void ShowFor(Window owner,FrameworkElement? anchor=null){if(owner is MainWindow{SheetLayout:true} main){main.OpenManual();return;}var existing=owner.OwnedWindows.OfType<ManualWindow>().FirstOrDefault();if(existing!=null){if(existing.WindowState==WindowState.Minimized)existing.WindowState=WindowState.Normal;existing.Activate();return;}var window=new ManualWindow(AppTheme.Mode(owner)){Owner=owner};WindowPlacement.PlaceNear(window,owner,anchor);window.Show();}
    static Stream Embedded(string file)=>Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.Manual."+Path.GetFileName(file))??throw new FileNotFoundException("Embedded manual asset missing",file);
    internal ManualWindow(string theme,bool forceEmbedded=false){
        Title="Introduction & Manual · tka-Scribe";Width=Math.Min(960,SystemParameters.WorkArea.Width*.92);Height=SystemParameters.WorkArea.Height*.9;MinWidth=Math.Min(420,Width);MinHeight=Math.Min(320,Height);WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        // 0.15.1.1: the manual lives in Portable\Manual (until 0.15.1.0 beside Portable)
        Manual? manual=null;string candidate=Path.GetFullPath(Path.Combine(PortablePaths.ProgramRoot,"Manual"));
        if(!Directory.Exists(candidate))candidate=Path.GetFullPath(Path.Combine(PortablePaths.ProgramRoot,"..","Manual"));
        if(!forceEmbedded)try{var content=JsonSerializer.Deserialize<Manual>(File.ReadAllText(Path.Combine(candidate,ProgramLanguage.ManualFile)),Json);if(content?.Build==BuildInfo.Display&&AllImages(content.Body).All(f=>File.Exists(ImagePath(candidate,f)))){manual=content;directory=candidate;}}catch(IOException){}catch(JsonException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        // 0.15.0.1: an older build without the German manual falls back to the English one
        if(manual==null){using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.Manual."+ProgramLanguage.ManualFile)??Embedded("manual.json");manual=JsonSerializer.Deserialize<Manual>(input,Json)??throw new InvalidDataException("Missing manual contents");}
        if(manual.Build!=BuildInfo.Display)throw new InvalidDataException("Manual and application build identities differ");
        var root=new DockPanel{Margin=new Thickness(16)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=Page=root;
        var heading=headingRow=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var close=new Button{Content="Close",IsCancel=true,ToolTip="Close Introduction & Manual",Padding=new Thickness(12,4,12,4)};System.Windows.Automation.AutomationProperties.SetName(close,"Close Introduction & Manual");DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);close.Click+=(_,_)=>Close();
        heading.Children.Add(new TextBlock{Text="tka-Scribe · "+BuildInfo.Display,FontSize=20,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        var document=new FlowDocument{PagePadding=new Thickness(0),FontFamily=AppTheme.UiFont,FontSize=14,ColumnWidth=double.PositiveInfinity};document.SetResourceReference(TextElement.ForegroundProperty,"Ink");viewer.SetResourceReference(Control.BackgroundProperty,"Card");viewer.SetResourceReference(Control.ForegroundProperty,"Ink");document.SetResourceReference(TextElement.BackgroundProperty,"Card");viewer.Document=document;
        foreach(var block in Blocks(manual.Body))document.Blocks.Add(block);
        var card=frame=new Border{Child=viewer,Padding=new Thickness(16),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        viewer.SizeChanged+=(_,_)=>{foreach(var image in images)image.Width=Math.Min(ShownWidth(image),Math.Max(100,viewer.ActualWidth-28));};
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){Close();e.Handled=true;}};
    }
    // The window layout "Sheet" shows the content on its page: without the heading, the frame and the margins of the window.
    internal DockPanel Page {get;private set;}=null!;DockPanel headingRow=null!;Border frame=null!;
    internal void Embed(){Content=null;Page.Margin=new Thickness(0);AppTheme.Bind(Page,Panel.BackgroundProperty,"Clear");headingRow.Visibility=Visibility.Collapsed;frame.BorderThickness=new Thickness(0);frame.Padding=new Thickness(0);}
    // Original size (DIP) at most: 420 for pictures, 900 for wide diagrams. The captures are 192 DPI, so they stay sharp at 200 % scaling.
    double ShownWidth(Image image)=>Math.Min(image.MaxWidth,wide.Contains(image)?900:420);
    internal bool ImagesInOriginalSize=>images.All(i=>i.Source is BitmapSource b&&i.MaxWidth<=b.Width+.5&&i.Width<=i.MaxWidth&&i.StretchDirection==StretchDirection.DownOnly);
    static string ImagePath(string root,string relative){var path=Path.GetFullPath(Path.Combine(root,relative));if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Manual asset outside its folder");return path;}
    static IEnumerable<string> AllImages(Node n)=>n.Tag=="img"?[n.Attrs["src"]]:n.Children.SelectMany(AllImages);
    IEnumerable<Block> Blocks(Node n){
        if(n.Tag is "head" or "style" or "script" or "header" or "svg")yield break; // 0.15.1.0: the page's logo graphic; the window has the app's own logo
        if(n.Tag=="#text"){if(!string.IsNullOrWhiteSpace(n.Text))yield return new Paragraph(new Run(Clean(n.Text)));yield break;}
        // 0.12.7.3 (user report 2026-12-03): the buttons, cards and the section list of the start page were shown as run-on text ("Get started
        // in 5 minutesHow a meeting worksDictation"); they are now real buttons, cards side by side and links separated by " · ".
        if(n.Tag=="p"&&n.Children.Count>0&&n.Children.All(c=>c.Tag=="a"&&Classes(c).Contains("button"))){yield return ButtonRow(n);yield break;}
        if(n.Tag=="div"&&Classes(n).Contains("cards")){yield return Cards(n);yield break;}
        if(n.Tag=="nav"){yield return Contents(n);yield break;}
        if(n.Tag=="img"){
            using var input=directory==null?Embedded(n.Attrs["src"]):File.OpenRead(ImagePath(directory,n.Attrs["src"]));
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=input;bitmap.EndInit();bitmap.Freeze();
            var image=new Image{Source=bitmap,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxWidth=bitmap.Width,HorizontalAlignment=HorizontalAlignment.Left,ToolTip=n.Attrs.GetValueOrDefault("alt","")};System.Windows.Automation.AutomationProperties.SetName(image,n.Attrs.GetValueOrDefault("alt","Manual image"));RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);images.Add(image);if(Classes(n).Contains("wide"))wide.Add(image);image.Width=ShownWidth(image);yield return new BlockUIContainer(image){Margin=new Thickness(0,12,0,8)};yield break;
        }
        if(n.Tag is "ul" or "ol"){
            var list=new System.Windows.Documents.List{MarkerStyle=n.Tag=="ol"?TextMarkerStyle.Decimal:TextMarkerStyle.Disc,Margin=new Thickness(0,4,0,12),Padding=new Thickness(24,0,0,0)};
            foreach(var li in n.Children.Where(x=>x.Tag=="li")){var paragraph=Paragraph(li);list.ListItems.Add(new ListItem(paragraph){Margin=new Thickness(0,0,0,8)});}yield return list;yield break;
        }
        if(n.Tag=="table"){
            var table=new Table{CellSpacing=0,Margin=new Thickness(0,8,0,16)};table.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});table.Columns.Add(new TableColumn{Width=new GridLength(3,GridUnitType.Star)});var rows=new TableRowGroup();table.RowGroups.Add(rows);
            foreach(var row in Descendants(n).Where(x=>x.Tag=="tr")){var r=new TableRow();foreach(var cell in row.Children.Where(x=>x.Tag is "td" or "th")){var c=new TableCell(Paragraph(cell)){Padding=new Thickness(8),BorderThickness=new Thickness(0,0,0,1)};c.SetResourceReference(TableCell.BorderBrushProperty,"Line");if(cell.Tag=="th")c.FontWeight=FontWeights.SemiBold;r.Cells.Add(c);}rows.Rows.Add(r);}yield return table;yield break;
        }
        // 0.12.3: "note", "tip" and "example" become a tinted call-out with a coloured left edge, as on the HTML page.
        if(n.Tag is "p" or "div"&&Classes(n).FirstOrDefault(c=>c is "note" or "tip" or "example") is string callout){
            Block[] inner=n.Tag=="p"?[Paragraph(n)]:n.Children.SelectMany(Blocks).ToArray();var box=new Section{Padding=new Thickness(14,4,12,2),Margin=new Thickness(0,8,0,14),BorderThickness=new Thickness(4,0,0,0)};
            foreach(var block in inner){if(block is Paragraph para)para.Margin=new Thickness(0,6,0,6);box.Blocks.Add(block);}
            box.SetResourceReference(Block.BackgroundProperty,callout=="tip"?"Selection":"OrangeMuted");box.SetResourceReference(Block.BorderBrushProperty,callout=="tip"?"Accent":"Orange");CalloutCount++;yield return box;yield break;
        }
        if(n.Tag is "p" or "h1" or "h2" or "h3" or "figcaption" or "footer" or "header" or "nav" || n.Tag=="div"&&n.Attrs.GetValueOrDefault("class","") is "build" or "eyebrow"){
            var p=Paragraph(n);if(n.Tag is "h1" or "h2" or "h3"){p.LineHeight=double.NaN;p.FontSize=n.Tag=="h3"?14:20;p.FontWeight=FontWeights.SemiBold;p.Margin=new Thickness(0,n.Tag=="h2"?28:16,0,8);}
            if(n.Tag=="h2"){p.Padding=new Thickness(0,0,0,6);p.BorderThickness=new Thickness(0,0,0,1);p.SetResourceReference(Block.BorderBrushProperty,"Line");}
            if(n.Tag=="nav"||n.Tag=="div"&&Classes(n).Contains("eyebrow")){p.FontSize=12;p.SetResourceReference(TextElement.ForegroundProperty,"Muted");}
            if(n.Tag=="p"&&Classes(n).Contains("lead"))p.FontSize=14;if(n.Tag is "figcaption" or "footer"){p.FontSize=12;p.SetResourceReference(TextElement.ForegroundProperty,"Muted");}if(n.Attrs.TryGetValue("id",out var id))anchors[id]=p;yield return p;yield break;
        }
        var blocks=n.Children.SelectMany(Blocks).ToArray();if(n.Attrs.TryGetValue("id",out var section)&&blocks.Length>0)anchors[section]=blocks[0];foreach(var block in blocks)yield return block;
    }
    internal int ButtonCount {get;private set;}internal int CardCount {get;private set;}internal string ContentsText {get;private set;}="";
    void Jump(string target){if(target.StartsWith('#')&&anchors.TryGetValue(target[1..],out var block))block.BringIntoView();}
    static string Text(Node n)=>n.Tag=="#text"?Clean(n.Text):string.Concat(n.Children.Select(Text));
    Block ButtonRow(Node n){
        var row=new WrapPanel{Margin=new Thickness(0,0,0,4)};
        foreach(var a in n.Children){
            string target=a.Attrs.GetValueOrDefault("href","");var button=new Button{Content=Text(a).Trim(),Margin=new Thickness(0,0,8,8),Padding=new Thickness(14,6,14,6),FontSize=14,ToolTip="Go to section",Cursor=System.Windows.Input.Cursors.Hand};
            if(!Classes(a).Contains("ghost"))button.SetResourceReference(StyleProperty,"PrimaryButton");button.Click+=(_,_)=>Jump(target);row.Children.Add(button);ButtonCount++;
        }
        return new BlockUIContainer(row){Margin=new Thickness(0,8,0,12)};
    }
    Block Cards(Node n){
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,0,0,4)};
        foreach(var c in n.Children.Where(c=>Classes(c).Contains("card"))){
            var box=new StackPanel();var card=new Border{Child=box,Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,10,10),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};AppTheme.Bind(card,Border.BackgroundProperty,"Bg");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");
            foreach(var part in c.Children){var t=new TextBlock{Text=Text(part).Trim(),TextWrapping=TextWrapping.Wrap};if(part.Tag is "h3"){t.FontSize=14;t.FontWeight=FontWeights.SemiBold;t.Margin=new Thickness(0,0,0,6);}else{t.FontSize=14;t.LineHeight=20;AppTheme.Bind(t,TextBlock.ForegroundProperty,"Muted");}box.Children.Add(t);}
            grid.Children.Add(card);CardCount++;
        }
        grid.Columns=Math.Max(1,grid.Children.Count);
        // narrow windows: one card per row
        grid.SizeChanged+=(_,_)=>{int columns=grid.ActualWidth<540?1:Math.Max(1,grid.Children.Count);if(grid.Columns!=columns){grid.Columns=columns;grid.Rows=columns==1?grid.Children.Count:1;}};
        return new BlockUIContainer(grid){Margin=new Thickness(0,8,0,8)};
    }
    Block Contents(Node n){
        var p=new Paragraph{Margin=new Thickness(0,8,0,12),LineHeight=24,FontSize=14};bool first=true;
        foreach(var child in n.Children){
            if(child.Tag!="a"){foreach(var inline in Inlines(child))p.Inlines.Add(inline);continue;}
            if(!first){var dot=new Run("  ·  ");dot.SetResourceReference(TextElement.ForegroundProperty,"Muted");p.Inlines.Add(dot);}first=false;
            foreach(var inline in Inlines(child))p.Inlines.Add(inline);
        }
        ContentsText=new TextRange(p.ContentStart,p.ContentEnd).Text;return p;
    }
    static string[] Classes(Node n)=>n.Attrs.GetValueOrDefault("class","").Split(' ',StringSplitOptions.RemoveEmptyEntries);
    static IEnumerable<Node> Descendants(Node n)=>n.Children.SelectMany(c=>new[]{c}.Concat(Descendants(c)));
    static string Clean(string text)=>Regex.Replace(text,@"\s+"," ");
    Paragraph Paragraph(Node n){var p=new Paragraph{Margin=new Thickness(0,4,0,12)};p.SetResourceReference(Block.LineHeightProperty,"TextLine");foreach(var inline in Inlines(n))p.Inlines.Add(inline);return p;}
    IEnumerable<Inline> Inlines(Node n){
        if(n.Tag=="#text"){yield return new Run(Clean(n.Text));yield break;}
        if(n.Tag=="br"){yield return new LineBreak();yield break;}
        if(n.Tag=="img")yield break;
        if(n.Tag=="a"){
            var link=new Hyperlink();foreach(var child in n.Children.SelectMany(Inlines))link.Inlines.Add(child);link.SetResourceReference(TextElement.ForegroundProperty,"Accent");string target=n.Attrs.GetValueOrDefault("href","");link.ToolTip=target.StartsWith('#')?"Go to section":"Offline manual reference";link.Click+=(_,_)=>{if(target.StartsWith('#')&&anchors.TryGetValue(target[1..],out var block))block.BringIntoView();};yield return link;yield break;
        }
        if(n.Tag is "strong" or "em" or "code"){
            Span span=n.Tag=="strong"?new Bold():n.Tag=="em"?new Italic():new Span{FontFamily=AppTheme.UiFont,FontSize=14};foreach(var child in n.Children.SelectMany(Inlines))span.Inlines.Add(child);yield return span;yield break;
        }
        foreach(var child in n.Children.SelectMany(Inlines))yield return child;
    }
}
