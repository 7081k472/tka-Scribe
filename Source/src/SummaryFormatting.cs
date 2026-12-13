using System.Text.RegularExpressions;
using System.Windows.Documents;
namespace TkaScribe;
internal static class SummaryFormatting
{
    static readonly Regex Bold=new(@"\*\*([^*\r\n]+)\*\*",RegexOptions.Compiled);
    public static string Plain(string text)=>Bold.Replace(text,"$1");
    public static Paragraph Paragraph(string value){
        var paragraph=new Paragraph{Foreground=MainWindow.Ink,Margin=new System.Windows.Thickness(0,0,0,8)};int position=0;
        foreach(Match match in Bold.Matches(value)){if(match.Index>position)paragraph.Inlines.Add(new Run(value[position..match.Index]));paragraph.Inlines.Add(new Bold(new Run(match.Groups[1].Value)));position=match.Index+match.Length;}
        if(position<value.Length)paragraph.Inlines.Add(new Run(value[position..]));return paragraph;
    }
}
