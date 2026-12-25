using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace TkaScribe;
// 0.15.3.1 (review 2026-12-24): the PC went to sleep 14 times during running recordings (Windows idle timeout); sound and text of that time are
// missing. While a holder is active (a recording, "Transcribe files") Windows is asked to stay awake; the screen may still go dark. On battery
// Windows ends such a request five minutes after its sleep time, so there the screen is kept on as well. Closing the lid, the power button and
// Sleep in the Start menu still put the PC to sleep. The request ends with the holder, at the latest with the process.
internal static class KeepAwake
{
    [StructLayout(LayoutKind.Sequential)] struct Reason{public uint Version,Flags;public IntPtr Text;public uint Id,Count;public IntPtr Strings;}
    [DllImport("kernel32.dll",SetLastError=true)] static extern SafeFileHandle PowerCreateRequest(ref Reason context);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool PowerSetRequest(SafeFileHandle request,int type);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool PowerClearRequest(SafeFileHandle request,int type);
    const int Display=0,System=1,Execution=3;
    static readonly object gate=new();static readonly HashSet<string> holders=new();static readonly HashSet<int> set=new();static SafeFileHandle? request;
    // Tests replace the power source.
    internal static Func<bool> OnBattery=()=>global::System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==global::System.Windows.Forms.PowerLineStatus.Offline;
    internal static bool Active{get{lock(gate)return set.Contains(System);}}
    internal static bool KeepsScreen{get{lock(gate)return set.Contains(Display);}}
    internal static void Hold(string holder,bool on){lock(gate){if(on?!holders.Add(holder):!holders.Remove(holder))return;Apply();}}
    // The power cable was plugged in or out.
    internal static void PowerChanged(){lock(gate)if(holders.Count>0)Apply();}
    internal static IDisposable While(string holder,bool wanted){if(!wanted)return new Release(null);Hold(holder,true);return new Release(holder);}
    sealed class Release(string? holder):IDisposable{string? name=holder;public void Dispose(){var n=Interlocked.Exchange(ref name,null);if(n!=null)Hold(n,false);}}
    static void Apply(){
        bool wanted=holders.Count>0,screen=false;if(wanted)try{screen=OnBattery();}catch(Exception){}
        try{
            if(wanted&&request==null){
                var text=Marshal.StringToHGlobalUni("tka-Scribe is recording or transcribing");
                try{var reason=new Reason{Version=0,Flags=1,Text=text};var made=PowerCreateRequest(ref reason);if(made.IsInvalid)throw new global::System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());request=made;}
                finally{Marshal.FreeHGlobal(text);}
            }
            Set(System,wanted);Set(Execution,wanted);Set(Display,screen);
            if(!wanted){request?.Dispose();request=null;}
        }catch(Exception fault){Faults.Note("keeping the PC awake",fault);}
        Diagnostics.Mark("keep_awake",!wanted?"off":screen?"on, with the screen (battery)":"on");
    }
    static void Set(int type,bool on){
        if(request==null||on==set.Contains(type))return;
        if(!(on?PowerSetRequest(request,type):PowerClearRequest(request,type)))throw new global::System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(on)set.Add(type);else set.Remove(type);
    }
    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        var source=OnBattery;bool battery=false;OnBattery=()=>battery;
        try{
            Hold("test",true);Check(Active&&!KeepsScreen,"While recording Windows accepts the request to stay awake; the screen may go dark");
            battery=true;PowerChanged();Check(Active&&KeepsScreen,"On battery the screen is kept on as well");
            battery=false;PowerChanged();Check(Active&&!KeepsScreen,"Back on mains power the screen may go dark again");
            using(While("second",true)){Hold("test",false);Check(Active,"The PC stays awake until the last holder has ended");}
            Check(!Active,"After the recording the PC may sleep again");using(While("off",false))Check(!Active,"Switched off in the settings nothing is requested");
        }finally{OnBattery=source;}
    }
}
