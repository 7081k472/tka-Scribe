using System.Globalization;
using System.Text;
using System.Text.Json;
namespace TkaScribe;

// "How far did recognition fall behind real time, when, and what else was going on?" Reads a session log (Program/diagnostics/*.jsonl) and lists the phases in which
// the recognizer was more than a threshold behind, with the longest single recognizer call, the marks of other parts (translation and summary servers), what the
// worker's threads were waiting for during a stall and the machine load shortly before. Run: tka-Scribe.exe --lag-report [session.jsonl] > report.txt
internal static class LagReport
{
    // StartMs is when the first late acknowledgement arrived; the recognizer was blocked for the length of its longest call before that (BlockStartMs).
    internal sealed record Episode(int Stream,double StartMs,double EndMs,double MaxBacklogMs,double LongestCallMs){internal double BlockStartMs=>StartMs-Math.Min(LongestCallMs,MaxBacklogMs);}
    internal sealed record Mark(double ElapsedMs,string Name,string? Detail,string? At);
    internal sealed record Load(double ElapsedMs,string? At,double? CpuSystem,double? MemoryPercent,double? DiskMiBPerSecond,string Processes,string? Power=null);
    internal sealed record Stall(double ElapsedMs,string? At,double SecondsSinceAck,string Threads);
    internal sealed class Result{
        public List<Episode> Episodes=new();public List<Mark> Marks=new();public List<Load> Loads=new();public List<Stall> Stalls=new();
        public double[] Backlogs0=[],Backlogs1=[];public double DurationMs;public DateTime? Start;
    }
    // Phases: consecutive acknowledgements of one stream whose backlog (time since the end of the audio just recognised) exceeds the threshold.
    internal static Result Analyze(IEnumerable<string> lines,double thresholdSeconds=20){
        var result=new Result();var processed=new List<(double At,int Stream,double Backlog,double Call)>();var pending=new List<(double At,string Text)>();
        foreach(string line in lines){
            if(line.Length<10)continue;JsonDocument json;try{json=JsonDocument.Parse(line);}catch(JsonException){continue;}
            using(json){
                var o=json.RootElement;if(!o.TryGetProperty("kind",out var kindElement))continue;string? kind=kindElement.GetString();double elapsed=Num(o,"elapsedMs");result.DurationMs=Math.Max(result.DurationMs,elapsed);
                switch(kind){
                    case "processed":processed.Add((elapsed,(int)Num(o,"stream"),Num(o,"backlogMs"),Num(o,"processingMs")));break;
                    case "event":result.Marks.Add(new(double.NaN,Str(o,"name")??"?",Str(o,"detail"),Str(o,"at")));break;
                    case "stall":result.Stalls.Add(new(elapsed,Str(o,"at"),Num(o,"secondsSinceAck"),Str(o,"workerThreads")??""));break;
                    case "load":{
                        var parts=new List<string>();if(o.TryGetProperty("processes",out var list)&&list.ValueKind==JsonValueKind.Array)foreach(var p in list.EnumerateArray())parts.Add($"{Str(p,"role")} {Num(p,"cpuPercent").ToString("0.0",CultureInfo.InvariantCulture)} % {Num(p,"workingSetMB").ToString("0",CultureInfo.InvariantCulture)} MB");
                        result.Loads.Add(new(elapsed,Str(o,"at"),Opt(o,"cpuSystem"),Opt(o,"memoryPercent"),Opt(o,"diskMiBPerSecond"),string.Join(", ",parts),Str(o,"power")));break;}
                }
            }
        }
        // elapsed time -> clock time, from the first load sample (the session log has no start time of its own)
        if(result.Loads.FirstOrDefault(l=>l.At!=null) is {} anchor&&DateTime.TryParse(anchor.At,CultureInfo.InvariantCulture,DateTimeStyles.None,out var at))result.Start=at.AddMilliseconds(-anchor.ElapsedMs);
        // marks carry only a clock time; with the anchor they get an elapsed time too
        if(result.Start is {} start)for(int i=0;i<result.Marks.Count;i++)if(DateTime.TryParse(result.Marks[i].At,CultureInfo.InvariantCulture,DateTimeStyles.None,out var markAt))result.Marks[i]=result.Marks[i] with{ElapsedMs=(markAt-start).TotalMilliseconds};
        result.Backlogs0=processed.Where(p=>p.Stream==0).Select(p=>p.Backlog).ToArray();result.Backlogs1=processed.Where(p=>p.Stream==1).Select(p=>p.Backlog).ToArray();
        double limit=thresholdSeconds*1000;
        foreach(int stream in new[]{0,1}){
            Episode? current=null;
            foreach(var p in processed.Where(p=>p.Stream==stream)){
                if(p.Backlog>limit){current=current==null?new(stream,p.At,p.At,p.Backlog,p.Call):current with{EndMs=p.At,MaxBacklogMs=Math.Max(current.MaxBacklogMs,p.Backlog),LongestCallMs=Math.Max(current.LongestCallMs,p.Call)};}
                else if(current!=null){result.Episodes.Add(current);current=null;}
            }
            if(current!=null)result.Episodes.Add(current);
        }
        result.Episodes.Sort((a,b)=>a.StartMs.CompareTo(b.StartMs));return result;
    }
    static double Num(JsonElement o,string name)=>o.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number?v.GetDouble():0;
    static double? Opt(JsonElement o,string name)=>o.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number?v.GetDouble():null;
    static string? Str(JsonElement o,string name)=>o.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    static double Percentile(double[] values,double q){if(values.Length==0)return 0;var sorted=values.OrderBy(x=>x).ToArray();return sorted[(int)Math.Clamp(Math.Round(q*(sorted.Length-1)),0,sorted.Length-1)];}
    static string Clock(Result r,double elapsedMs)=>r.Start is {} s?s.AddMilliseconds(elapsedMs).ToString("HH:mm:ss",CultureInfo.InvariantCulture):"?";
    static string Sec(double ms)=>(ms/1000).ToString("0.0",CultureInfo.InvariantCulture);
    internal static string Render(Result r,double thresholdSeconds=20){
        var text=new StringBuilder();double limit=thresholdSeconds*1000;
        text.AppendLine($"Session length {(r.DurationMs/60000).ToString("0.0",CultureInfo.InvariantCulture)} min · phases are listed when recognition is more than {thresholdSeconds:0} s behind real time");
        foreach(var (name,values) in new[]{("Microphone",r.Backlogs0),("Computer audio",r.Backlogs1)}){
            if(values.Length==0)continue;
            text.AppendLine($"{name}: {values.Length} acknowledgements · backlog median {Sec(Percentile(values,.5))} s · 90 % {Sec(Percentile(values,.9))} s · 99 % {Sec(Percentile(values,.99))} s · {100.0*values.Count(v=>v>limit)/values.Length:0.0} % above {thresholdSeconds:0} s");
        }
        text.AppendLine($"{r.Episodes.Count} phase(s) behind real time"+(r.Episodes.Count==0?".":":"));
        foreach(var e in r.Episodes){
            string where=e.Stream==0?"microphone":"computer audio";
            text.AppendLine($"- from {Clock(r,e.BlockStartMs)} ({(e.BlockStartMs/60000).ToString("0.0",CultureInfo.InvariantCulture)} min) {where}: late acknowledgements for {Sec(e.EndMs-e.StartMs)} s, behind by up to {Sec(e.MaxBacklogMs)} s, longest single recognizer call {Sec(e.LongestCallMs)} s"+(e.LongestCallMs>=e.MaxBacklogMs*.9?" (one call took almost the whole delay: the recognizer itself was blocked)":e.LongestCallMs<limit/4?" (calls were short: audio waited before it reached the recognizer)":""));
            foreach(var m in r.Marks.Where(m=>m.ElapsedMs>=e.BlockStartMs-60000&&m.ElapsedMs<=e.EndMs+30000))text.AppendLine($"    mark {m.At?[11..]??"?"}: {m.Name}{(m.Detail==null?"":" · "+m.Detail)}");
            foreach(var s in r.Stalls.Where(s=>s.ElapsedMs>=e.BlockStartMs-5000&&s.ElapsedMs<=e.EndMs+5000))text.AppendLine($"    stall {s.At?[11..]??"?"}: no answer for {s.SecondsSinceAck.ToString("0.0",CultureInfo.InvariantCulture)} s · worker threads: {s.Threads}");
            if(r.Loads.LastOrDefault(l=>l.ElapsedMs<=e.BlockStartMs) is {} load)text.AppendLine($"    load when it began: system CPU {Fmt(load.CpuSystem)} % · memory {Fmt(load.MemoryPercent)} % · disk {Fmt(load.DiskMiBPerSecond)} MiB/s{(load.Power==null?"":" · power "+load.Power)} · {load.Processes}");
        }
        if(r.Loads.Count==0)text.AppendLine("No load samples in this log (only newer program versions record them): processes, memory and disk cannot be shown.");
        return text.ToString();
    }
    static string Fmt(double? value)=>value==null?"?":value.Value.ToString("0.#",CultureInfo.InvariantCulture);
    // The running program keeps its log open for writing; reading it must not need exclusive access.
    static IEnumerable<string> ReadLinesShared(string path){using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);using var reader=new StreamReader(stream);while(reader.ReadLine() is {} line)yield return line;}
    internal static string Run(string? path,double thresholdSeconds=20){
        string folder=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT")??Path.Combine(AppContext.BaseDirectory,"diagnostics");
        path??=new DirectoryInfo(folder).EnumerateFiles("*.jsonl").Where(f=>!Diagnostics.IsDictation(f)).OrderByDescending(f=>f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        if(path==null||!File.Exists(path))return "No session log found in "+folder;
        return "Log: "+Path.GetFileName(path)+Environment.NewLine+Render(Analyze(ReadLinesShared(path),thresholdSeconds),thresholdSeconds);
    }
}
