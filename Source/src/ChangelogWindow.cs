using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
namespace TkaScribe;
internal sealed class ChangelogWindow : Window
{
    internal static string Read(bool? german=null){using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(german??Localization.IsGerman?"TkaScribe.Changelog.de.txt":"TkaScribe.Changelog.txt")!;using var reader=new StreamReader(input);return System.Text.RegularExpressions.Regex.Replace(reader.ReadToEnd(),@"(?m)^V(?=\d)","v");}
    internal ChangelogWindow(string theme){
        Title="Changelog · tka-Scribe";Width=Math.Min(600,SystemParameters.WorkArea.Width*.9);Height=Math.Min(640,SystemParameters.WorkArea.Height*.9);WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        var heading=new TextBlock{Text="Changelog",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,16)};DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var close=new Button{Content="Close",IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};close.SetResourceReference(StyleProperty,"PrimaryButton");DockPanel.SetDock(close,Dock.Bottom);root.Children.Add(close);close.Click+=(_,_)=>Close();
        var document=Document=Format(Read());document.SetResourceReference(FlowDocument.LineHeightProperty,"TextLine");
        var text=new RichTextBox{Document=document,IsReadOnly=true,BorderThickness=new Thickness(0),Background=System.Windows.Media.Brushes.Transparent,Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var card=new Border{Child=text,Padding=new Thickness(16),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
    }
    internal FlowDocument Document {get;}
    // 0.12.8.3 (user request 2026-12-04): easier to scan. "- " and "• " lines become a bulleted list whose wrapped lines stay indented under
    // the text (not at the left edge); a version heading sits close above its own entries and with more room above it than below; the
    // line spacing is a little tighter. Older entries written as paragraphs stay paragraphs.
    internal const double HeadingAbove=20,HeadingBelow=6;
    internal static FlowDocument Format(string log){
        var document=new FlowDocument{PagePadding=new Thickness(0),FontFamily=AppTheme.UiFont,FontSize=14,LineHeight=Spacing.TextLine,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
        List? list=null;
        foreach(var line in log.Split('\n')){
            string value=line.TrimEnd();if(value.Trim().Length==0){list=null;continue;}
            bool version=char.IsDigit(value[0])||System.Text.RegularExpressions.Regex.IsMatch(value,@"^v\d+\.\d");
            if(version){
                list=null;var heading=new Paragraph(new Run(value)){Margin=new Thickness(0,document.Blocks.Count==0?0:HeadingAbove,0,HeadingBelow),FontSize=14,FontWeight=FontWeights.SemiBold,KeepWithNext=true};
                heading.SetResourceReference(TextElement.ForegroundProperty,"Accent");document.Blocks.Add(heading);continue;
            }
            var bullet=System.Text.RegularExpressions.Regex.Match(value,@"^\s*[-•*]\s+(.*)$");
            if(bullet.Success){
                if(list==null){list=new List{MarkerStyle=TextMarkerStyle.Disc,Margin=new Thickness(0,0,0,2),Padding=new Thickness(18,0,0,0)};list.SetResourceReference(TextElement.ForegroundProperty,"Ink");document.Blocks.Add(list);}
                list.ListItems.Add(new ListItem(new Paragraph(new Run(bullet.Groups[1].Value)){Margin=new Thickness(0,0,0,3)}));continue;
            }
            list=null;var paragraph=new Paragraph(new Run(value)){Margin=new Thickness(0,0,0,6)};paragraph.SetResourceReference(TextElement.ForegroundProperty,"Ink");document.Blocks.Add(paragraph);
        }
        return document;
    }
}
