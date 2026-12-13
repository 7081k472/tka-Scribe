using System.Text.Json;
using System.Text.RegularExpressions;
namespace TkaScribe;
internal sealed class LatencyProbe
{
    internal record Word(string text,double startMs,double endMs);
    internal record Annotation(int schemaVersion,string audio,string? annotationSource,bool isExample,bool synthetic,Word[] words);
    readonly Annotation reference;
    readonly double?[] firstSeen;
    readonly List<string> finalTokens=new();
    int cursor;
    public LatencyProbe(string path)
    {
        reference=JsonSerializer.Deserialize<Annotation>(File.ReadAllText(path))??throw new InvalidDataException("Empty reference");
        if(reference.schemaVersion!=1||reference.isExample||reference.words==null||reference.words.Length==0)throw new InvalidDataException("A real schema-version-1 word reference is required; examples are rejected");
        double previous=-1;
        foreach(var w in reference.words){if(Tokens(w.text).Length!=1||w.startMs<previous||w.endMs<=w.startMs)throw new InvalidDataException("Invalid word timestamp");previous=w.startMs;}
        firstSeen=new double?[reference.words.Length];
    }
    internal static string[] Tokens(string text)=>Regex.Matches(text.ToLowerInvariant(),@"[\p{L}\p{N}]+").Select(m=>m.Value).ToArray();
    // Align one utterance against a reference prefix; unspoken reference suffix
    // is free. Ties prefer the shortest prefix, preserving repeated occurrences.
    internal static (int consumed,int distance,List<(int Reference,int Hypothesis)> matches) Align(string[] reference,string[] hypothesis,bool prefix)
    {
        var d=new int[reference.Length+1,hypothesis.Length+1];
        for(int i=0;i<=reference.Length;i++)d[i,0]=i;for(int j=0;j<=hypothesis.Length;j++)d[0,j]=j;
        for(int i=1;i<=reference.Length;i++)for(int j=1;j<=hypothesis.Length;j++)d[i,j]=Math.Min(Math.Min(d[i-1,j]+1,d[i,j-1]+1),d[i-1,j-1]+(reference[i-1]==hypothesis[j-1]?0:1));
        int end=reference.Length;
        if(prefix){end=0;for(int i=1;i<=reference.Length;i++)if(d[i,hypothesis.Length]<d[end,hypothesis.Length])end=i;}
        int x=end,y=hypothesis.Length;var matches=new List<(int,int)>();
        while(x>0||y>0){
            if(x>0&&y>0&&d[x,y]==d[x-1,y-1]+(reference[x-1]==hypothesis[y-1]?0:1)){if(reference[x-1]==hypothesis[y-1])matches.Add((x-1,y-1));x--;y--;}
            else if(x>0&&d[x,y]==d[x-1,y]+1)x--;else y--;
        }
        matches.Reverse();return(end,d[end,hypothesis.Length],matches);
    }
    public void Observe(TranscriptEvent e,double receivedMs)
    {
        if(e.kind is not ("partial" or "final"))return;
        var hyp=Tokens(e.text);
        // Only include independently annotated words whose audio has been fed.
        var candidate=reference.words.Skip(cursor).TakeWhile(w=>w.startMs<=e.endMs).ToArray();
        var aligned=Align(candidate.Select(w=>Tokens(w.text)[0]).ToArray(),hyp,true);
        foreach(var match in aligned.matches)firstSeen[cursor+match.Reference]??=receivedMs;
        if(e.kind=="final") {cursor+=aligned.consumed;finalTokens.AddRange(hyp);}
    }
    public object Summary()
    {
        var errors=Align(reference.words.Select(w=>Tokens(w.text)[0]).ToArray(),finalTokens.ToArray(),false);
        var latencies=reference.words.Select((w,i)=>firstSeen[i].HasValue?(double?)(firstSeen[i]!.Value-w.endMs):null).Where(v=>v.HasValue).Select(v=>v!.Value).Order().ToArray();
        return new {reference.synthetic,reference.annotationSource,referenceWords=reference.words.Length,observedWords=latencies.Length,missingWords=reference.words.Length-latencies.Length,
            werPercent=100.0*errors.distance/reference.words.Length,wordReceiveLatencyP95Ms=latencies.Length>0?(double?)latencies[(int)Math.Ceiling(latencies.Length*0.95)-1]:null,
            timing="worker-result-received",uiDisplayMeasured=false,acceptanceGatePassed=false,
            note="Synthetic renderer annotations and worker reception do not constitute the human-reference UI latency gate."};
    }
}
