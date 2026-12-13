using System.Diagnostics;
using System.Text;
using System.Text.Json;
namespace TkaScribe;
// Measuring aids for recognition lag: process probe, session marks, stall rule and the lag report.
internal static class LagTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Run(){
        // process probe: a tracked process is listed with its role, its threads can be described, untracking removes it
        var sleeper=Process.Start(new ProcessStartInfo("ping.exe"){ArgumentList={"-n","6","127.0.0.1"},UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})!;
        try{
            ProcessProbe.Track("test-role",sleeper);var readings=ProcessProbe.Read();
            Check(readings.Any(r=>r.Role=="app"&&r.WorkingSet>0)&&readings.Any(r=>r.Role=="test-role"&&r.Id==sleeper.Id&&r.Threads>=1),"The probe lists this program and every tracked process");
            string threads=ProcessProbe.Threads(sleeper);Check(threads.Length>0&&threads!="unavailable"&&threads.Contains('×'),"Thread states of a process are described ("+threads+")");
            ProcessProbe.Untrack("test-role",sleeper);Check(!ProcessProbe.Read().Any(r=>r.Role=="test-role"),"An untracked process is no longer listed");
        }finally{try{if(!sleeper.HasExited)sleeper.Kill(true);}catch{}sleeper.Dispose();}
        Check(ProcessProbe.IsStalled(5,3,9)&&!ProcessProbe.IsStalled(5,5,60)&&!ProcessProbe.IsStalled(5,3,2)&&!ProcessProbe.IsStalled(0,0,100),"Recognition counts as stalled only with audio in flight and no answer for a while");
        // marks go to the running session log, carry the clock time and keep only a short reason
        string folder=Path.Combine(Path.GetTempPath(),"tka-lag-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string? saved=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT");
        try{
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",folder);Guid session=Guid.NewGuid();var log=new Diagnostics(session,_=>{});Diagnostics.Current=log;
            Diagnostics.Mark("translation_restart",new string('x',500));Diagnostics.Mark("summary_done");Diagnostics.Current=null;Diagnostics.Mark("ignored");log.Dispose();
            var lines=File.ReadAllLines(Path.Combine(folder,session+".jsonl"));var events=lines.Select(l=>JsonDocument.Parse(l).RootElement).ToArray();
            Check(events.Length==2&&events[0].GetProperty("kind").GetString()=="event"&&events[0].GetProperty("name").GetString()=="translation_restart"&&events[0].GetProperty("detail").GetString()!.Length==200&&events[0].GetProperty("at").GetString()!.Length==19&&events[1].GetProperty("detail").ValueKind==JsonValueKind.Null,"Marks are written to the session log with the clock time and a reason cut to 200 characters; without a running session nothing is written");
        }finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",saved);try{Directory.Delete(folder,true);}catch{}}
        // report: one phase of 150 s on the microphone caused by one long recognizer call, with the marks, the stall and the load around it
        var log2=new List<string>();string P(double at,int stream,double backlog,double call)=>JsonSerializer.Serialize(new{kind="processed",stream,sequence=0,backlogMs=backlog,processingMs=call,elapsedMs=at});
        log2.Add(JsonSerializer.Serialize(new{kind="load",at="2026-11-18T10:00:00",elapsedMs=0.0,cpuSystem=12.5,memoryPercent=61.0,diskMiBPerSecond=3.0,power="battery 54 %",processes=new[]{new{role="app",cpuPercent=1.2,workingSetMB=400,threads=40},new{role="translation",cpuPercent=20.0,workingSetMB=2600,threads=30}}}));
        for(int i=0;i<60;i++)log2.Add(P(i*1000,0,40,30));
        log2.Add(JsonSerializer.Serialize(new{kind="event",name="translation_restart",detail="GPU · did not answer in time",at="2026-11-18T10:01:30"}));
        log2.Add(JsonSerializer.Serialize(new{kind="stall",at="2026-11-18T10:01:10",elapsedMs=100000.0,secondsSinceAck=10.2,pending=3,workerThreads="Wait:PageIn×2 Wait:UserRequest×5"}));
        log2.Add(P(208000,0,148000,148000));log2.Add(P(209000,0,120000,50));log2.Add(P(210000,0,3000,50));
        log2.Add(P(65000,1,500,20));log2.Add("not json");log2.Add("{\"kind\":\"processed\"");
        var result=LagReport.Analyze(log2);string text=LagReport.Render(result);
        Check(result.Episodes.Count==1&&result.Episodes[0].Stream==0&&Math.Abs(result.Episodes[0].MaxBacklogMs-148000)<1&&Math.Abs(result.Episodes[0].LongestCallMs-148000)<1&&result.Episodes[0].EndMs-result.Episodes[0].StartMs==1000,"A phase behind real time is found with its length, its maximum and its longest call; broken lines and the other stream are ignored");
        Check(text.Contains("from 10:01:00")&&text.Contains("recognizer itself was blocked")&&text.Contains("translation_restart")&&text.Contains("GPU · did not answer")&&text.Contains("Wait:PageIn×2")&&text.Contains("load when it began")&&text.Contains("translation 20.0 %")&&text.Contains("memory 61 %")&&text.Contains("power battery 54 %"),"The report names the clock time, the blocked recognizer, the marks, what the worker waited for and the load before ("+text.Replace("\n"," | ")+")");
        Check(LagReport.Analyze(log2.Where(l=>!l.Contains("148000")&&!l.Contains("120000"))).Episodes.Count==0&&LagReport.Render(LagReport.Analyze(["{\"kind\":\"processed\",\"stream\":0,\"backlogMs\":5,\"processingMs\":1,\"elapsedMs\":1}"])).Contains("0 phase(s)"),"No phase is reported when recognition kept up");
        Console.WriteLine("PASS: recognition lag measuring aids (process probe, thread states, session marks, stall rule, lag report)");
    }
}