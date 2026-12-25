using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
namespace TkaScribe;

// 0.15.3.3 (user request 2026-12-25): search over all saved meetings. The texts of the transcript folder (transcripts, translations, summaries and
// screen texts; dictations have a history of their own) are read once into memory and searched there; nothing is written and no index is kept.
// Several words must all occur in one text of a meeting (its topic counts as well), "words in quotation marks" are searched as they stand;
// upper and lower case do not matter. No window needed: MeetingSearchWindow shows the results (tests: MeetingSearchTests).
internal sealed class MeetingSearch
{
    internal enum Kind{Transcript,Summary,Translation,ScreenText}
    internal static string Name(Kind kind)=>kind switch{Kind.Transcript=>"Transcript",Kind.Summary=>"Summary",Kind.Translation=>"Translation",_=>"Screen text"};
    // One paragraph with a hit: its heading ("[10:12:03] Microphone · Speaker 1") and the text, shortened around the first hit when it is long.
    internal sealed record Passage(string Heading,string Text);
    internal sealed record Found(string Path,Kind Kind,int Hits,IReadOnlyList<Passage> Passages);
    internal sealed record Meeting(string Folder,DateTime Start,string Topic,int Minutes,IReadOnlyList<Found> Texts){internal int Hits=>Texts.Sum(t=>t.Hits);}
    internal const int MinLength=2,PassagesPerText=60,LongText=600;

    sealed record Source(string Path,Kind Kind,long Length,DateTime Written,string Text);
    sealed record Entry(string Folder,DateTime Start,string Topic,int Minutes,List<Source> Sources);
    readonly string root;readonly Dictionary<string,Source> read=new(StringComparer.OrdinalIgnoreCase);readonly SemaphoreSlim gate=new(1,1);List<Entry> entries=[];
    internal MeetingSearch(string root)=>this.root=root;
    internal int Count {get;private set;}

    // The words of a query; words in quotation marks stay together.
    internal static string[] Words(string? query)=>Regex.Matches(query??"","[\"“”„]([^\"“”„]+)[\"“”„]|([^\\s\"“”„]+)").Select(m=>(m.Groups[1].Success?m.Groups[1]:m.Groups[2]).Value.Trim()).Where(w=>w.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal static bool Enough(string[] words)=>words.Any(w=>w.Length>=MinLength);

    // "2026-12-23_12-41-21-501_fec43d38_Topic (44 min)", older folders without milliseconds or id.
    static readonly Regex FolderName=new(@"^(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)(?:-\d{3})?(?:_[0-9a-f]{8})?(?:_(.*?))?(?: \((\d+) min\))?$",RegexOptions.CultureInvariant);
    internal static (DateTime Start,string Topic,int Minutes)? Parse(string folder){
        var m=FolderName.Match(folder);if(!m.Success||!DateTime.TryParseExact(m.Groups[1].Value,"yyyy-MM-dd_HH-mm-ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var start))return null;
        return (start,m.Groups[2].Value.Replace('-',' ').Trim(),m.Groups[3].Success?int.Parse(m.Groups[3].Value,CultureInfo.InvariantCulture):0);
    }
    internal static Kind KindOf(string file)=>file.EndsWith(".summary.txt",StringComparison.OrdinalIgnoreCase)?Kind.Summary:file.EndsWith(".screen-ocr.txt",StringComparison.OrdinalIgnoreCase)?Kind.ScreenText:file.Contains(".translation-",StringComparison.OrdinalIgnoreCase)?Kind.Translation:Kind.Transcript;

    // Reads what is new or changed since the last call (a running recording goes on writing its transcript).
    internal async Task Refresh(CancellationToken stop=default){
        await gate.WaitAsync(stop);
        try{await Task.Run(()=>{
            var found=new List<Entry>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(Directory.Exists(root))foreach(var folder in new DirectoryInfo(root).EnumerateDirectories()){
                stop.ThrowIfCancellationRequested();if(Parse(folder.Name) is not {} named)continue;var sources=new List<Source>();
                try{
                    foreach(var file in folder.EnumerateFiles("*.txt")){
                        seen.Add(file.FullName);file.Refresh(); // the folder listing shows the old size of a file that is still open
                        if(!read.TryGetValue(file.FullName,out var source)||source.Length!=file.Length||source.Written!=file.LastWriteTimeUtc)
                            read[file.FullName]=source=new(file.FullName,KindOf(file.Name),file.Length,file.LastWriteTimeUtc,Load(file.FullName));
                        if(source.Text.Length>0)sources.Add(source);
                    }
                }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("reading a meeting for the search",ex);}
                if(sources.Count>0)found.Add(new(folder.FullName,named.Start,named.Topic,named.Minutes,sources.OrderBy(s=>s.Kind).ThenBy(s=>s.Path,StringComparer.OrdinalIgnoreCase).ToList()));
            }
            foreach(string gone in read.Keys.Where(k=>!seen.Contains(k)).ToArray())read.Remove(gone);
            entries=found.OrderByDescending(e=>e.Start).ToList();Count=entries.Count;
        },stop);}finally{gate.Release();}
    }
    // The text without the note on speaker recognition at its top (its words would be found in every meeting).
    static string Load(string path){
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);using var reader=new StreamReader(stream,Encoding.UTF8);
        string text=reader.ReadToEnd().Replace("\r","");return (SpeakerNotice.Starts(text)?text[SpeakerNotice.Text.Length..]:text).Trim();
    }

    // The meetings that contain all words, newest first.
    internal Task<IReadOnlyList<Meeting>> Find(string[] words,CancellationToken stop=default){
        var all=entries;return Task.Run<IReadOnlyList<Meeting>>(()=>{
            var result=new List<Meeting>();if(!Enough(words))return result;
            foreach(var entry in all){
                stop.ThrowIfCancellationRequested();var texts=new List<Found>();
                foreach(var source in entry.Sources)if(words.All(w=>Has(source.Text,w)||Has(entry.Topic,w))&&Search(source,words) is {Hits:>0} found)texts.Add(found);
                if(texts.Count>0||words.All(w=>Has(entry.Topic,w)))result.Add(new(entry.Folder,entry.Start,entry.Topic,entry.Minutes,texts));
            }
            return result;
        },stop);
    }
    static bool Has(string text,string word)=>text.Contains(word,StringComparison.OrdinalIgnoreCase);
    // Paragraphs with all words when there are any, otherwise every paragraph with one of them.
    static Found Search(Source source,string[] words){
        var some=new List<Passage>();var whole=new List<Passage>();
        foreach(string block in source.Text.Split("\n\n",StringSplitOptions.RemoveEmptyEntries)){
            var (heading,text)=Divide(block);int present=words.Count(w=>Has(text,w));if(present==0)continue;
            var passage=new Passage(heading,text);some.Add(passage);if(present==words.Length)whole.Add(passage);
        }
        var shown=whole.Count>0?whole:some;
        return new(source.Path,source.Kind,shown.Sum(p=>Marks(p.Text,words).Count),shown.Take(PassagesPerText).Select(p=>p with{Text=Shorten(p.Text,words)}).ToArray());
    }
    static readonly Regex HeadingLine=new(@"^\W*\[[\d :\-–]+\]|\d\d:\d\d:\d\d[–-]\d\d:\d\d:\d\d",RegexOptions.CultureInvariant);
    internal static (string Heading,string Text) Divide(string block){
        block=block.Trim('\n');int end=block.IndexOf('\n');string first=end<0?block:block[..end];
        return end>0&&first.Length<200&&HeadingLine.IsMatch(first)?(first.Trim(),block[(end+1)..].Trim()):("",block.Trim());
    }
    // Where the words stand in the text, in order and without overlaps (marked in the results).
    internal static IReadOnlyList<(int Start,int Length)> Marks(string text,string[] words){
        var marks=new List<(int Start,int Length)>();
        foreach(string word in words)for(int at=text.IndexOf(word,StringComparison.OrdinalIgnoreCase);at>=0;at=text.IndexOf(word,at+word.Length,StringComparison.OrdinalIgnoreCase))marks.Add((at,word.Length));
        var result=new List<(int Start,int Length)>();foreach(var mark in marks.OrderBy(m=>m.Start).ThenByDescending(m=>m.Length))if(result.Count==0||mark.Start>=result[^1].Start+result[^1].Length)result.Add(mark);
        return result;
    }
    static string Shorten(string text,string[] words){
        if(text.Length<=LongText)return text;
        int hit=Marks(text,words)[0].Start,from=Math.Max(0,Math.Min(hit-LongText/3,text.Length-LongText)),to=Math.Min(text.Length,from+LongText);
        if(from>0){int space=text.IndexOfAny([' ','\n'],from);if(space>=0&&space<hit)from=space+1;}
        if(to<text.Length){int space=text.LastIndexOfAny([' ','\n'],to-1);if(space>hit+60)to=space;}
        return (from>0?"… ":"")+text[from..to]+(to<text.Length?" …":"");
    }
}