using System.Diagnostics;
using System.Text.Json;

namespace TkaScribe;
// One recognized word with its time (ms from the start of the session), when the model reports word times.
public record WordTime(string text, double startMs, double endMs);
public record TranscriptEvent(int schemaVersion, Guid sessionId, int streamId, long segmentId,
    int revision, string kind, double startMs, double endMs, string text,
    string? languageTag = null, string timestampQuality = "estimated", string? errorCode = null, WordTime[]? words = null);
internal record Frame(int Stream, long Sequence, long StartNs, float[] Samples, bool Reset = false, bool Finish = false, long? GapStartNs = null, bool Pause = false);
internal static class Clock
{
    public static long Ns => (long)(Stopwatch.GetTimestamp() * (1_000_000_000.0 / Stopwatch.Frequency));
}
internal sealed class Segments
{
    readonly Dictionary<(Guid,int,long), TranscriptEvent> data = new();
    readonly Dictionary<Guid,int> sessions=new();
    public void Clear(){data.Clear();sessions.Clear();}
    public bool TryGet(Guid session,int stream,long segment,out TranscriptEvent e)=>data.TryGetValue((session,stream,segment),out e!);
    public bool Apply(TranscriptEvent e)
    {
        var key=(e.sessionId,e.streamId,e.segmentId);
        if(data.TryGetValue(key,out var old) && (old.kind=="final" || old.revision>=e.revision)) return false;
        if(!sessions.ContainsKey(e.sessionId))sessions[e.sessionId]=sessions.Count;
        data[key]=e; return true;
    }
    public IEnumerable<TranscriptEvent> Ordered => data.Values.OrderBy(e=>sessions[e.sessionId]).ThenBy(e=>e.startMs).ThenBy(e=>e.streamId).ThenBy(e=>e.segmentId);
}
