using System.Diagnostics;
namespace TkaScribe;

// Measuring aid for "why did recognition fall behind?": which program processes exist (recognition worker, translation and summary servers), how
// much processor and memory each one takes, and - when the recognizer stops answering - what its threads are waiting for (for example PageIn = reading
// memory back from disk). Only numbers and thread states are collected, never transcript text.
internal static class ProcessProbe
{
    static readonly object gate=new();static readonly Dictionary<string,Process> tracked=new();
    // Processes started by the program register under a role name ("recognition", "translation", "summary"); a later start of the same role replaces the earlier one.
    internal static void Track(string role,Process process){lock(gate)tracked[role]=process;}
    internal static void Untrack(string role,Process process){lock(gate){if(tracked.TryGetValue(role,out var current)&&ReferenceEquals(current,process))tracked.Remove(role);}}
    internal sealed record Reading(string Role,int Id,double CpuSeconds,long WorkingSet,long PrivateBytes,int Threads);
    // The program itself ("app") and every tracked process that is still running.
    internal static List<Reading> Read(){
        var result=new List<Reading>();
        try{using var self=Process.GetCurrentProcess();result.Add(Describe("app",self));}catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
        KeyValuePair<string,Process>[] copy;lock(gate)copy=tracked.ToArray();
        foreach(var (role,process) in copy){try{if(!process.HasExited){process.Refresh();result.Add(Describe(role,process));}}catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}}
        return result;
    }
    static Reading Describe(string role,Process process)=>new(role,process.Id,process.TotalProcessorTime.TotalSeconds,process.WorkingSet64,process.PrivateMemorySize64,process.Threads.Count);
    // Thread states of a process as a short text, for example "Wait:UserRequest×5 Wait:PageIn×1 Running×2".
    internal static string Threads(Process process){
        var counts=new SortedDictionary<string,int>(StringComparer.Ordinal);
        try{
            process.Refresh();
            foreach(ProcessThread thread in process.Threads){
                string state;try{state=thread.ThreadState==System.Diagnostics.ThreadState.Wait?"Wait:"+thread.WaitReason:thread.ThreadState.ToString();}catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){state="Unknown";}
                counts[state]=counts.GetValueOrDefault(state)+1;
            }
        }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){return "unavailable";}
        return string.Join(" ",counts.Select(p=>p.Key+"×"+p.Value));
    }
    // Recognition is stalled when audio was sent, nothing came back for a while and nothing is being processed now.
    internal static bool IsStalled(long framesSent,long acknowledged,double secondsSinceAcknowledgement,double thresholdSeconds=8)=>framesSent>acknowledged&&secondsSinceAcknowledgement>=thresholdSeconds;
}
