using System.Text.RegularExpressions;
namespace TkaScribe;

// Design spec 1.9.0, 10.1: English headings (window and dialog titles, pages, sections, cards) are written in Title Case. Buttons, option
// labels, menu entries, tooltips and status texts stay in sentence case. The German translation finds its text regardless of the case.
internal static class Titles
{
    static readonly HashSet<string> Small=new(StringComparer.Ordinal){"a","an","the","at","by","for","from","in","into","of","on","over","per","to","up","via","with","and","but","or","nor","so","yet","as","than"};
    static readonly Regex Word=new(@"\S+"),Stop=new(@"^[·›–—:/&]$");
    // Marks a text block as heading, so it keeps its case when the program returns to English.
    static readonly System.Windows.DependencyProperty HeadingProperty=System.Windows.DependencyProperty.RegisterAttached("Heading",typeof(bool),typeof(Titles),new System.Windows.PropertyMetadata(false));
    internal static System.Windows.Controls.TextBlock Mark(System.Windows.Controls.TextBlock block){block.SetValue(HeadingProperty,true);if(!Localization.IsGerman)block.Text=Case(block.Text);return block;}
    internal static bool Is(System.Windows.Controls.TextBlock block)=>(bool)block.GetValue(HeadingProperty)||block.FontSize==20;
    internal static string Case(string text){
        var words=Word.Matches(text);if(words.Count==0)return text;var result=text.ToCharArray();
        for(int i=0;i<words.Count;i++){
            string word=words[i].Value,core=word.Trim('(',')','“','”','"',',','?','!','…',':','.','\'');
            // names and abbreviations (a capital inside the word), numbers, file names and paths stay as they are
            if(core.Length==0||!core.Any(char.IsLetter)||char.IsLower(core[0])&&core.Any(char.IsUpper)||core.Any(c=>char.IsDigit(c)||c is '.' or '/' or '\\' or '_' or '@' or '#')||core.Split('-').Any(p=>p.Skip(1).Any(char.IsUpper)))continue;
            bool first=i==0||Stop.IsMatch(words[i-1].Value)||words[i-1].Value.EndsWith(':')||word.StartsWith('(');
            bool last=i==words.Count-1||Stop.IsMatch(words[i+1].Value)||word.EndsWith(':')||word.EndsWith(')');
            int at=words[i].Index+word.IndexOf(core,StringComparison.Ordinal);bool start=true;
            foreach(string part in core.Split('-')){
                if(part.Length>0&&(start&&(first||last)||!Small.Contains(part)))result[at]=char.ToUpperInvariant(part[0]);
                at+=part.Length+1;start=false;
            }
        }
        return new string(result);
    }
    internal static void Unit(){
        foreach(var (given,wanted) in new[]{
            ("Speaker recognition","Speaker Recognition"),("Shared folder for transcripts, summaries and MP3","Shared Folder for Transcripts, Summaries and MP3"),
            ("Windows startup & tray","Windows Startup & Tray"),("Search all meetings · tka-Scribe","Search All Meetings · tka-Scribe"),("What to look for","What to Look For"),
            ("Color scheme: the default","Color Scheme: The Default"),("Built-in help","Built-in Help"),("Text-to-speech","Text-to-Speech"),("Settings · tka-Scribe v0.15.6.0 2026-12-31 10:00 CET","Settings · tka-Scribe v0.15.6.0 2026-12-31 10:00 CET")})
            if(Case(given)!=wanted||Case(wanted)!=wanted)throw new Exception($"Title case: {given} -> {Case(given)}, expected {wanted}");
        Console.WriteLine("PASS: English headings are written in Title Case");
    }
}
