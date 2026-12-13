using System.Diagnostics;
namespace TkaScribe;

// 0.12.9.9 (user request 2026-12-07): which models are loaded in memory right now. A model counts as loaded from the moment its
// process (recognition worker, summary or translation server) reports ready until that process is stopped or exits. Several
// owners may hold the same model (for example the meeting summary and the help assistant); it stays loaded while one does.
// The model chips show it: dot in the primary colour = installed, not loaded; dot in the attention colour = loaded.
internal static class ModelResidency
{
    sealed record Hold(string Id,Process? Process);
    static readonly object gate=new();
    static readonly Dictionary<object,Hold> owners=new(ReferenceEqualityComparer.Instance);
    // Raised on the thread that changed the state; listeners dispatch to the UI themselves.
    internal static event Action? Changed;
    internal static bool IsLoaded(string? id){if(string.IsNullOrEmpty(id))return false;lock(gate)return owners.Values.Any(h=>h.Id==id);}
    internal static void Loaded(object owner,string id,Process? process=null){
        var hold=new Hold(id,process);
        lock(gate){if(owners.TryGetValue(owner,out var current)&&current==hold)return;owners[owner]=hold;}
        // A process that ends on its own (crash, out of memory) releases its model; an older process of the same owner does not.
        if(process!=null){try{process.EnableRaisingEvents=true;process.Exited+=(_,_)=>Release(owner,hold);if(process.HasExited)Release(owner,hold);}catch(Exception fault){Faults.Note("model process",fault);}}
        Changed?.Invoke();
    }
    internal static void Released(object owner){bool removed;lock(gate)removed=owners.Remove(owner);if(removed)Changed?.Invoke();}
    static void Release(object owner,Hold hold){bool removed=false;lock(gate){if(owners.TryGetValue(owner,out var current)&&ReferenceEquals(current,hold))removed=owners.Remove(owner);}if(removed)Changed?.Invoke();}
    internal static void ResetForTest(){lock(gate)owners.Clear();Changed?.Invoke();}
}
