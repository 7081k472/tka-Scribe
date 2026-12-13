using System.Runtime.InteropServices;
namespace TkaScribe;

// 0.12.5: before a model is loaded, its memory need is compared with the memory of this PC. The need is an estimate, not a measurement:
// model file × 1.1 + about 0.4 GB for the runtime + about 48 KB per context token (llama.cpp cache). A short warning in the status line
// suggests closing programs or choosing a smaller model; loading is never refused, because Windows can still page memory out (only slowly).
internal static class MemoryCheck
{
    const double Gb=1073741824d;
    internal const long RuntimeBytes=400L*1024*1024,BytesPerContextToken=48*1024;
    internal static (ulong Total,ulong Available)? ForTest;
    internal static (ulong Total,ulong Available)? Read(){
        if(ForTest is {} test)return test;
        var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        return GlobalMemoryStatusEx(ref memory)?(memory.TotalPhysical,memory.AvailablePhysical):null;
    }
    internal static long Need(long fileBytes,int contextTokens=0)=>(long)(fileBytes*1.1)+RuntimeBytes+Math.Max(0,contextTokens)*BytesPerContextToken;
    internal static long Need(IEnumerable<string> files,int contextTokens=0)=>Need(files.Sum(f=>File.Exists(f)?new FileInfo(f).Length:0),contextTokens);
    // Null when the memory is enough (or cannot be read); otherwise a short warning for the status line.
    internal static string? Warning(string model,long need){
        if(Read() is not {} memory||memory.Total==0)return null;
        if((ulong)need>memory.Total*.9)return $"{model} needs about {Size(need)} of memory, this PC has {Size((long)memory.Total)} · it may be very slow; a smaller model in Settings › Models is recommended";
        if((ulong)need>memory.Available)return $"Memory is tight: {model} needs about {Size(need)}, {Size((long)memory.Available)} is free · close other programs or choose a smaller model in Settings › Models";
        return null;
    }
    // For the model cards: a note when the model is larger than suits this PC at all (independent of the programs running now).
    internal static string? CardNote(long need){
        if(Read() is not {} memory||memory.Total==0||(ulong)need<=memory.Total*.75)return null;
        return $"Needs about {Size(need)} of memory · this PC has {Size((long)memory.Total)}";
    }
    internal static string Size(long bytes)=>(bytes/Gb).ToString(bytes<10*Gb?"0.0":"0",System.Globalization.CultureInfo.InvariantCulture)+" GB";
    [StructLayout(LayoutKind.Sequential)]struct MemoryStatus{public uint Length,MemoryLoad;public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;}
    [DllImport("kernel32.dll")][return:MarshalAs(UnmanagedType.Bool)]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
