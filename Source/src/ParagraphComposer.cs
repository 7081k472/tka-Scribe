using System.Text.RegularExpressions;
namespace TkaScribe;
// Recognition chunks are transport units, not display paragraphs. Revisions
// replace their original contribution, keeping the visible paragraph identity.
internal sealed class ParagraphComposer(Action<TranscriptEvent> emit)
{
    sealed class Paragraph(Guid session,int stream,long id){public Guid Session=session;public int Stream=stream;public long Id=id;public int Revision;public bool Closed,Final,Pending,Refined;public long PendingTicks;public readonly List<TranscriptEvent> Parts=new();}
    readonly Dictionary<(Guid,int,long),Paragraph> owners=new();
    readonly object gate=new();
    readonly Dictionary<(Guid,int),Paragraph> current=new();readonly List<Paragraph> paragraphs=new();long next;
    // 0.12.9.12 (user request 2026-12-07, translation of long single-speaker turns came far too late): a paragraph is the unit the translation
    // waits for, and recognition chunks (about 4 s) rarely end exactly at a sentence end, so one speaker's turn grew to 2400 characters before
    // it was finished. Now a paragraph ends at the sentence end that completes its third sentence, or at the first sentence end after
    // SoftMaxChars; without any sentence end it is closed at a chunk boundary after HardMaxChars.
    internal const int MaxSentences=3,SoftMaxChars=450,HardMaxChars=900;
    static readonly Regex EndMark=new(@"[.!?。！？][""'”’)\]]*(?=\s|$)");
    // Positions just after each sentence end in the text (abbreviations and ordinals such as "3." are not sentence ends).
    static List<int> SentenceEnds(string text){
        var ends=new List<int>();
        foreach(Match m in EndMark.Matches(text)){int at=m.Index+m.Length;string head=text[..at];if(m.Value[0]=='.'&&Regex.IsMatch(head,@"(?:^|\s)\d{1,2}\.$"))continue;if(SentenceEnd(head))ends.Add(at);}
        return ends;
    }
    // Where the new final chunk is cut (a character index inside its text), or null when it is added whole.
    static int? SplitPoint(Paragraph p,TranscriptEvent e){
        string before=string.Join(" ",p.Parts.Select(x=>x.text.Trim()).Where(x=>x.Length>0)),text=e.text.Trim();
        int sentences=SentenceEnds(before).Count,length=before.Length+(before.Length>0?1:0);
        foreach(int end in SentenceEnds(text)){
            if(end>=text.Length)break; // a chunk that ends with its sentence closes the paragraph anyway
            sentences++;if(sentences>=MaxSentences||length+end>=SoftMaxChars)return end;
        }
        return null;
    }
    // Head and tail of a chunk cut at a character index; word times are divided when they match the words of the text, otherwise the times are
    // shared out by length and the word times dropped (that paragraph is then not recognised a second time).
    static (TranscriptEvent Head,TranscriptEvent Tail) SplitEvent(TranscriptEvent e,int cut){
        string text=e.text.Trim(),head=text[..cut].Trim(),tail=text[cut..].Trim();
        int headWords=head.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length,allWords=text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length;
        if(e.words is {Length:>0} words&&words.Length==allWords&&headWords<words.Length){
            var a=words[..headWords];var b=words[headWords..];
            return (e with{text=head,endMs=a[^1].endMs,words=a},e with{text=tail,startMs=b[0].startMs,words=b});
        }
        double at=e.startMs+(e.endMs-e.startMs)*cut/Math.Max(1,text.Length);
        return (e with{text=head,endMs=at,words=null,timestampQuality="estimated"},e with{text=tail,startMs=at,words=null,timestampQuality="estimated"});
    }
    static bool SentenceEnd(string text){string t=text.TrimEnd().TrimEnd('"','\'','”','’',')',']');if(!Regex.IsMatch(t,@"[.!?。！？]$"))return false;return !Regex.IsMatch(t,@"\b(?:Mr|Mrs|Ms|Dr|Prof|Sr|Jr|St|vs|etc|z\.B|bzw)\.$",RegexOptions.IgnoreCase);}
    // Second pass: when a paragraph is about to become final, the owner may ask for it to be recognised once more in one piece (session, stream, paragraph id,
    // start and end in ms; true = asked). Until the better text arrives (Refined), the paragraph stays in progress; Expire and Flush finish it with the live text.
    public Func<Guid,int,long,double,double,bool>? RequestRefine;
    // 0.15.3.3: the spelling of glossary terms in a paragraph that becomes final (GlossaryMatcher); the text in progress stays as recognized.
    public Func<string,WordTime[]?,(string Text,WordTime[]? Words)>? Correct;
    public void Apply(TranscriptEvent e){lock(gate)ApplyCore(e);}
    void ApplyCore(TranscriptEvent e){
        if(e.kind is "status" or "gap"){if(e.kind=="gap")Close(e.sessionId,e.streamId);emit(e);return;}
        var key=(e.sessionId,e.streamId,e.segmentId);
        if(!owners.TryGetValue(key,out var p)){
            if(string.IsNullOrWhiteSpace(e.text))return;
            var source=(e.sessionId,e.streamId);
            if(current.TryGetValue(source,out p)&&(p.Closed||p.Final||SentenceEnd(p.Parts[^1].text)||e.startMs-p.Parts[^1].endMs>2200||p.Parts.Sum(x=>x.text.Length)>HardMaxChars)){p.Closed=true;Publish(p);}
            if(p==null||p.Closed||p.Final){p=new(e.sessionId,e.streamId,next++);paragraphs.Add(p);current[source]=p;}
            // 0.12.9.12: a long turn of one speaker is cut at a sentence end inside the chunk once the paragraph holds MaxSentences sentences
            // or SoftMaxChars characters; the rest of the chunk starts the next paragraph.
            if(e.kind=="final"&&SplitPoint(p,e) is int cut){
                var (head,tail)=SplitEvent(e,cut);p.Parts.Add(head);p.Closed=true;Publish(p);
                p=new(e.sessionId,e.streamId,next++);paragraphs.Add(p);current[source]=p;e=tail;
            }
            owners[key]=p;p.Parts.Add(e);
        }else{
            int i=p.Parts.FindIndex(x=>x.segmentId==e.segmentId);if(i<0)return;var old=p.Parts[i];if(p.Final||old.revision>=e.revision||old.kind=="final")return;p.Parts[i]=e;
        }
        Publish(p);
    }
    void Publish(Paragraph p,bool force=false){
        if(p.Final)return;var parts=p.Parts;string text=string.Join(" ",parts.Select(x=>x.text.Trim()).Where(x=>x.Length>0));
        bool final=force||(parts.All(x=>x.kind=="final")&&(p.Closed||SentenceEnd(text)));
        if(final&&!force&&RequestRefine!=null){
            if(p.Pending)return;
            if(!p.Refined&&Refinable(parts,text)&&RequestRefine(p.Session,p.Stream,p.Id,parts.Min(x=>x.startMs),parts.Max(x=>x.endMs))){p.Pending=true;p.PendingTicks=System.Diagnostics.Stopwatch.GetTimestamp();final=false;}
        }
        var words=parts.All(x=>x.words is {Length:>0})?parts.SelectMany(x=>x.words!).ToArray():null;if(final&&Correct!=null)(text,words)=Correct(text,words);
        var first=parts[0];emit(first with{segmentId=p.Id,revision=++p.Revision,kind=final?"final":"partial",text=text,startMs=parts.Min(x=>x.startMs),endMs=parts.Max(x=>x.endMs),timestampQuality=parts.All(x=>x.timestampQuality=="model")?"model":"estimated",words=words});p.Final=final;
    }
    // Only paragraphs with word times and a sensible length are recognised again.
    static bool Refinable(List<TranscriptEvent> parts,string text){double length=parts.Max(x=>x.endMs)-parts.Min(x=>x.startMs);return parts.All(x=>x.timestampQuality=="model"&&x.words is {Length:>0})&&length>=1500&&length<=40000&&text.Length>=12;}
    // The better text of a paragraph that was asked for. It replaces the live text when it is plausible (not empty, not far shorter or longer); otherwise the live text becomes final.
    public void Refined(TranscriptEvent e){
        lock(gate){
            var p=paragraphs.FirstOrDefault(x=>x.Session==e.sessionId&&x.Stream==e.streamId&&x.Id==e.segmentId);if(p==null||!p.Pending||p.Final)return;
            p.Pending=false;p.Refined=true;string old=string.Join(" ",p.Parts.Select(x=>x.text.Trim())),fresh=e.text.Trim();
            if(fresh.Length>0&&e.words is {Length:>0}&&fresh.Length>=old.Length*.5&&fresh.Length<=old.Length*2+10){var first=p.Parts[0];p.Parts.Clear();p.Parts.Add(e with{kind="final",languageTag=first.languageTag});}
            Publish(p,true);
        }
    }
    // Paragraphs that wait for their better text longer than this are finished with the live text.
    public void Expire(TimeSpan limit){lock(gate)foreach(var p in paragraphs)if(p.Pending&&System.Diagnostics.Stopwatch.GetElapsedTime(p.PendingTicks)>limit){p.Pending=false;p.Refined=true;Publish(p,true);}}
    public void Close(Guid session,int stream){lock(gate)if(current.TryGetValue((session,stream),out var p)){p.Closed=true;Publish(p);}}
    // The recognition was restarted (0.12.8.9): the paragraph in progress ends with the text it has; the new worker starts a new one.
    public void Settle(Guid session,int stream){lock(gate)if(current.TryGetValue((session,stream),out var p)){p.Closed=true;p.Pending=false;Publish(p,true);}}
    public void Flush(){lock(gate)foreach(var p in paragraphs)Publish(p,true);}
}
