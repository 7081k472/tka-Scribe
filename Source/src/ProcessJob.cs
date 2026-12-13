using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace TkaScribe;
// Closing the app handle also terminates the local model runtime after a crash.
internal sealed class ProcessJob : IDisposable
{
    readonly SafeFileHandle handle;
    [StructLayout(LayoutKind.Sequential)]struct Basic {public long ProcessTime,JobTime;public uint Flags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
    [StructLayout(LayoutKind.Sequential)]struct Io {public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;}
    [StructLayout(LayoutKind.Sequential)]struct Extended {public Basic Basic;public Io Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateJobObject(IntPtr attributes,string? name);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(SafeFileHandle job,int type,ref Extended info,int size);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr process);
    public ProcessJob(Process process){handle=CreateJobObject(IntPtr.Zero,null);var info=new Extended{Basic=new Basic{Flags=0x2000}};if(handle.IsInvalid||!SetInformationJobObject(handle,9,ref info,Marshal.SizeOf<Extended>())||!AssignProcessToJobObject(handle,process.Handle)){int error=Marshal.GetLastWin32Error();handle.Dispose();throw new Win32Exception(error,"Could not attach local summary runtime to the application lifetime.");}}
    public void Dispose()=>handle.Dispose();
}
