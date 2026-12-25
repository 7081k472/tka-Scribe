using System.Text;
namespace TkaScribe;

// 0.15.2.1 (user request 2026-12-23): the glossary for models that cannot take hints while they recognize (Parakeet, Cohere, Whisper, Qwen).
// The recognized text of a dictation (since 0.15.3.3 also of meetings and files) is compared with the terms afterwards: words that sound like a term are written like the term. Careful on
// purpose: only longer terms, only the same sound or a single different letter inside a long word; endings ("Projekt" / "Projekts") stay.
internal static class GlossaryMatcher
{
    internal const int MinSound=5,MinEdit=8;
    sealed record Term(string Text,string Sound,int Words);
    // Letters as they sound, in German and English: ph = f, ck/c = k, th = t, ß = ss, y = i, ie = i, w = v, double letters once.
    internal static string Sound(string text){
        var b=new StringBuilder();foreach(char c in text.ToLowerInvariant().Replace("ß","ss"))if(char.IsLetterOrDigit(c))b.Append(c);
        string s=b.ToString().Replace("ph","f").Replace("th","t").Replace("ck","k").Replace("c","k").Replace("y","i").Replace("ie","i").Replace("w","v");
        b.Clear();foreach(char c in s)if(b.Length==0||b[^1]!=c||char.IsDigit(c))b.Append(c);return b.ToString();
    }
    internal static string Apply(string text,IReadOnlyList<string>? glossary)=>Apply(text,glossary,null);
    internal static string Apply(string text,IReadOnlyList<string>? glossary,Action<string,string>? changed){
        if(string.IsNullOrWhiteSpace(text)||Terms(glossary) is not {Length:>0} terms)return text;
        return string.Join(" ",Match(text.Split(' '),terms,changed).Select(x=>x.Text));
    }
    // 0.15.3.3 (user request 2026-12-25): a finished paragraph of a meeting or a file. The words with their times get the same spelling, because the
    // speaker recognition builds the text of its blocks from them; a term written with another number of words shares the time of the words it replaces.
    internal static (string Text,WordTime[]? Words) Apply(string text,WordTime[]? words,IReadOnlyList<string>? glossary){
        if(string.IsNullOrWhiteSpace(text)||Terms(glossary) is not {Length:>0} terms)return (text,words);
        string written=string.Join(" ",Match(text.Split(' '),terms,null).Select(x=>x.Text));
        if(words is not {Length:>0}||words.Any(w=>w.text.Length==0||w.text.Contains(' ')))return (written,words);
        var timed=new List<WordTime>(words.Length);
        foreach(var (from,count,now) in Match(words.Select(w=>w.text).ToArray(),terms,null)){
            if(count==1&&now==words[from].text){timed.Add(words[from]);continue;}
            var parts=now.Split(' ');double start=words[from].startMs,step=(words[from+count-1].endMs-start)/parts.Length;
            for(int k=0;k<parts.Length;k++)timed.Add(new(parts[k],start+k*step,start+(k+1)*step));
        }
        return (written,timed.ToArray());
    }
    // The terms prepared for the comparison; kept for the glossary used last (a meeting asks once per paragraph).
    sealed record Prepared(IReadOnlyList<string> Source,Term[] Terms);
    static Prepared? prepared;
    static Term[]? Terms(IReadOnlyList<string>? glossary){
        if(glossary==null||glossary.Count==0)return null;
        if(prepared is {} known&&ReferenceEquals(known.Source,glossary)&&glossary is string[])return known.Terms;
        var terms=glossary.Select(t=>t.Trim()).Where(t=>t.Length>0).Select(t=>new Term(t,Sound(t),t.Split([' ','-'],StringSplitOptions.RemoveEmptyEntries).Length)).Where(t=>t.Sound.Length>=MinSound&&t.Words<=4).OrderByDescending(t=>t.Sound.Length).ToArray();
        prepared=new(glossary,terms);return terms;
    }
    // The words in their order: unchanged ones on their own, a replaced group with the place and number of its words.
    static List<(int From,int Count,string Text)> Match(string[] words,Term[] terms,Action<string,string>? changed){
        var result=new List<(int,int,string)>(words.Length);int longest=terms.Max(t=>t.Words)+1;
        for(int i=0;i<words.Length;){
            bool replaced=false;
            for(int n=Math.Min(longest,words.Length-i);n>0&&!replaced;n--){
                var group=words[i..(i+n)];
                // only punctuation around the whole group is allowed, none between its words
                if(group.Any(w=>w.Length==0||!w.Any(char.IsLetterOrDigit))||group.Skip(1).Any(w=>!char.IsLetterOrDigit(w[0]))||group.SkipLast(1).Any(w=>!char.IsLetterOrDigit(w[^1])))continue;
                string joined=string.Join(" ",group);int from=0,to=joined.Length;while(!char.IsLetterOrDigit(joined[from]))from++;while(!char.IsLetterOrDigit(joined[to-1]))to--;
                string core=joined[from..to],sound=Sound(core);
                foreach(var term in terms){
                    if(Math.Abs(term.Words-n)>1||!Fits(core,sound,term))continue;
                    result.Add((i,n,joined[..from]+term.Text+joined[to..]));changed?.Invoke(core,term.Text);i+=n;replaced=true;break;
                }
            }
            if(!replaced){result.Add((i,1,words[i]));i++;}
        }
        return result;
    }
    static bool Fits(string core,string sound,Term term){
        if(core==term.Text)return false;
        // a term written in small letters does not undo the capital at the start of a sentence
        if(string.Equals(core,term.Text,StringComparison.OrdinalIgnoreCase))return term.Text.Any(char.IsUpper);
        if(sound==term.Sound)return true;
        // a name in capitals ("PLORIS") with one other vowel ("Pluris"); ordinary words of the glossary do not get this
        if(term.Text.Count(char.IsUpper)>=5&&!core.Contains(' ')&&sound.Length==term.Sound.Length&&OneEdit(sound,term.Sound)&&sound.Zip(term.Sound).All(x=>x.First==x.Second||Vowel(x.First)&&Vowel(x.Second)))return true;
        return term.Sound.Length>=MinEdit&&sound.Length>0&&sound[0]==term.Sound[0]&&sound[^1]==term.Sound[^1]&&Math.Abs(sound.Length-term.Sound.Length)<=1&&!sound.Any(char.IsDigit)&&OneEdit(sound,term.Sound);
    }
    static bool Vowel(char c)=>"aeiouäöü".Contains(c);
    static bool OneEdit(string a,string b){
        int i=0;while(i<a.Length&&i<b.Length&&a[i]==b[i])i++;int x=a.Length-1,y=b.Length-1;while(x>=i&&y>=i&&a[x]==b[y]){x--;y--;}
        return x-i<1&&y-i<1;
    }
}

// 0.15.2.1 (user request 2026-12-23): after Stop the whole dictation is recognized once more in one piece, or, when it is long, in pieces that are
// cut at pauses (a single pass takes disproportionately long beyond about a minute and a half).
internal static class DictationPieces
{
    internal const int Longest=16000*60,Shortest=16000*30,Pause=4800;
    internal static List<(int From,int Length)> Split(float[] audio){
        var pieces=new List<(int,int)>();int from=0;
        while(audio.Length-from>Longest){
            // the quietest 0.3 s between 30 and 60 s
            int best=from+Longest;double least=double.MaxValue;
            for(int at=from+Shortest;at+Pause<=from+Longest;at+=800){double energy=0;for(int i=at;i<at+Pause;i+=4)energy+=audio[i]*(double)audio[i];if(energy<=least){least=energy;best=at+Pause/2;}}
            pieces.Add((from,best-from));from=best;
        }
        if(audio.Length>from)pieces.Add((from,audio.Length-from));return pieces;
    }
    // The text of the whole pass replaces the live text only when it is plausible (as in the second pass of meetings).
    internal static bool Plausible(string live,string whole)=>live.Any(char.IsLetterOrDigit)&&whole.Any(char.IsLetterOrDigit)&&whole.Length>=live.Length*.5&&whole.Length<=live.Length*2+10;
}
