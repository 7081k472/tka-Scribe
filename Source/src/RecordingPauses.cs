using System.Globalization;
namespace TkaScribe;

// Notes in the transcript about phases in which Windows interrupted a running recording: the PC was locked, in sleep mode, or the
// microphone delivered no audio for a while. The recording itself goes on by itself afterwards (Capture continues after the gap and the
// audio timeline keeps the real time); these notes say what happened in between, at the right place in the transcript.
// Events go in as they happen; a note is ready once its phase has ended and nothing related happened for Settle (the audio gap of a
// sleep phase is reported only when the audio returns, a few seconds after the wake-up). Pure logic, no UI: see MainWindow.Pauses.cs.
internal sealed class RecordingPauses
{
    internal static readonly TimeSpan MinimumLock=TimeSpan.FromSeconds(60),MinimumGap=TimeSpan.FromSeconds(30),MinimumSleep=TimeSpan.FromSeconds(5),Settle=TimeSpan.FromSeconds(10),Tolerance=TimeSpan.FromSeconds(5);
    internal sealed record Note(DateTimeOffset From,DateTimeOffset To,string Text);
    sealed record Phase(string Kind,DateTimeOffset From,DateTimeOffset To,bool Standalone);
    readonly List<Phase> phases=new();DateTimeOffset? lockedSince,sleepingSince;DateTimeOffset lastChange=DateTimeOffset.MinValue;
    internal bool Open=>lockedSince!=null||sleepingSince!=null;
    internal void Lock(DateTimeOffset at){lockedSince??=at;lastChange=at;}
    internal void Unlock(DateTimeOffset at){if(lockedSince is {} from&&at>from)phases.Add(new("locked",from,at,at-from>=MinimumLock));lockedSince=null;lastChange=at;}
    internal void Suspend(DateTimeOffset at){sleepingSince??=at;lastChange=at;}
    internal void Resume(DateTimeOffset at){if(sleepingSince is {} from&&at>from)phases.Add(new("sleep",from,at,at-from>=MinimumSleep));sleepingSince=null;lastChange=at;}
    // An interruption of the audio timeline of one source. Microphone gaps of MinimumGap or more are noted on their own; computer-audio gaps
    // only together with a lock or sleep phase (the computer audio delivers nothing whenever nothing plays).
    internal void Gap(int stream,DateTimeOffset from,DateTimeOffset to,DateTimeOffset at){if(to-from<TimeSpan.FromSeconds(1))return;phases.Add(new(stream==0?"no audio":"no computer audio",from,to,stream==0&&to-from>=MinimumGap));lastChange=at;}
    // Notes whose phases are over and settled; all=true at the end of a recording (open phases end at "at").
    internal List<Note> Take(DateTimeOffset at,bool all=false){
        if(all){if(lockedSince!=null)Unlock(at);if(sleepingSince!=null)Resume(at);}
        var notes=new List<Note>();if(phases.Count==0||!all&&(Open||at-lastChange<Settle))return notes;
        // Overlapping phases (with a little tolerance) form one note.
        var order=phases.OrderBy(p=>p.From).ToList();var groups=new List<List<Phase>>();
        foreach(var p in order){if(groups.Count>0&&p.From<=groups[^1].Max(x=>x.To)+Tolerance)groups[^1].Add(p);else groups.Add([p]);}
        foreach(var g in groups)if(g.Any(p=>p.Standalone))notes.Add(new(g.Min(p=>p.From),g.Max(p=>p.To),Describe(g)));
        phases.Clear();return notes;
    }
    static string Describe(List<Phase> g){
        var sleep=Span(g,"sleep");var locked=Span(g,"locked");var silent=Span(g,"no audio");
        var parts=new List<string>();
        if(sleep!=null)parts.Add("PC was in sleep mode "+Range(sleep.Value));
        if(locked!=null)parts.Add((sleep!=null?"locked ":"PC was locked ")+Range(locked.Value));
        if(silent!=null)parts.Add("no microphone audio "+Range(silent.Value)+(sleep==null&&locked!=null?" (probably sleep mode or the microphone was switched off)":""));
        bool audioMissing=sleep!=null||silent!=null;
        return "Recording note · "+string.Join("; ",parts)+(audioMissing?". The recording continued afterwards.":". The recording continued.");
    }
    static (DateTimeOffset From,DateTimeOffset To)? Span(List<Phase> g,string kind){var of=g.Where(p=>p.Kind==kind).ToList();return of.Count==0?null:(of.Min(p=>p.From),of.Max(p=>p.To));}
    internal static string Range((DateTimeOffset From,DateTimeOffset To) r)=>$"{r.From.ToLocalTime():HH:mm}–{r.To.ToLocalTime():HH:mm} ({Duration(r.To-r.From)})";
    internal static string Duration(TimeSpan d){
        if(d<TimeSpan.FromMinutes(1))return Math.Max(1,(int)Math.Round(d.TotalSeconds)).ToString(CultureInfo.InvariantCulture)+" s";
        int minutes=(int)Math.Round(d.TotalMinutes);return minutes<60?minutes+" min":$"{minutes/60} h {minutes%60} min";
    }
}
