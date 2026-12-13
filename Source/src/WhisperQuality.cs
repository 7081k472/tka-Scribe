using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
namespace TkaScribe;

// Examine the whole decode: native 60-character segments can each look normal
// while the same phrase loops across dozens of them. Never match specific words.
internal static class WhisperQuality
{
    internal static bool RepeatsFailedLoop(IReadOnlyList<(double Start,double End,string Text)> failed,IReadOnlyList<(double Start,double End,string Text)> retry){
        string Join(IReadOnlyList<(double Start,double End,string Text)> list)=>string.Join(" ",list.Select(x=>x.Text)).ToLowerInvariant();
        string[] Words(string text)=>Regex.Matches(text,@"[\p{L}\p{N}']+").Select(x=>x.Value).ToArray();
        var original=Words(Join(failed));var candidate=Words(Join(retry));
        // Only invoked after a long failed decode. A shorter copy of its repeated
        // refrain is not independent evidence of speech. Preserve unrelated recovery.
        var grams=Enumerable.Range(0,Math.Max(0,original.Length-2)).Select(i=>string.Join(" ",original.Skip(i).Take(3))).GroupBy(x=>x).Where(g=>g.Count()>=4).Select(g=>g.Key).ToHashSet();
        if(candidate.Length>=4){int matching=Enumerable.Range(0,candidate.Length-2).Count(i=>grams.Contains(string.Join(" ",candidate.Skip(i).Take(3))));if(matching>=2&&matching/(double)(candidate.Length-2)>=.6)return true;}
        string text=Join(retry);return text.Length>=24&&Regex.IsMatch(text,@"([\p{L}]{1,4})\1{7,}");
    }
    internal static bool Suspicious(IReadOnlyList<(double Start,double End,string Text)> segments,double seconds){
        string text=string.Join(" ",segments.Select(x=>x.Text));
        if(text.Length<100)return false; // retain short real repetitions/laughter
        byte[] bytes=Encoding.UTF8.GetBytes(text);
        using var compressed=new MemoryStream();
        using(var zlib=new ZLibStream(compressed,CompressionLevel.Optimal,true))zlib.Write(bytes);
        // Same text-compression threshold used by OpenAI Whisper's decoder
        // fallback (openai/whisper, transcribe.py). Density additionally catches
        // nonidentical runaway output.
        return bytes.Length/(double)compressed.Length>2.4||text.Length>Math.Max(100,seconds*45+40);
    }
}
