using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
namespace TkaScribe;
// 0.15.3.1 (review 2026-12-24): the program ended twice in the middle of a recording (2026-12-16 and 12-17, a fault inside a Windows component), and
// the rest of the meeting was not recorded. While a recording runs, a second small process of this program waits for the end of the first one.
// Ends the program by a fault, the guard starts it again, and it goes on recording with the same sources (MainWindow.Safety). The Windows
// function for this (RegisterApplicationRestart) only offers a restart after a crash and leaves the decision to a dialog.
// A normal end, the end by Task Manager and the end of the Windows session start nothing.
internal static class CrashGuard
{
    internal const string Argument="--guard",ResumeArgument="--resume-recording";
    // A program that was started by the guard and fails again within this time is not started once more.
    internal static readonly TimeSpan Shortest=TimeSpan.FromMinutes(1);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle process,out uint code);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    static Process? guard;
    // Set when this program was started by a guard.
    internal static bool Resumed;
    internal static bool Running=>guard is {HasExited:false};
    // sources: 1 microphone, 2 computer audio, 3 both.
    internal static void Start(int sources,string topic){
        Stop();
        try{
            var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppContext.BaseDirectory};
            foreach(string a in new[]{Argument,Environment.ProcessId.ToString(CultureInfo.InvariantCulture),sources.ToString(CultureInfo.InvariantCulture),Resumed?"again":"first",topic})info.ArgumentList.Add(a);
            guard=Process.Start(info);
        }catch(Exception fault){Faults.Note("starting the recording guard",fault);}
    }
    internal static void Stop(){var g=guard;guard=null;if(g==null)return;try{if(!g.HasExited)g.Kill();}catch(Exception){}g.Dispose();}
    // Which ends count as a fault: every code of Windows or .NET for one, but not a normal end (0), Task Manager and other programs that end it on
    // purpose (1, 0xFFFFFFFF), Ctrl+C or the end of the session.
    internal static bool IsCrash(uint code)=>code>=0x100&&code is not (0xFFFFFFFF or 0x40010004 or 0xC000013A);
    internal static bool Restarts(uint code,bool again,TimeSpan lived)=>IsCrash(code)&&!(again&&lived<Shortest);
    // --guard <process id> <sources> first|again <topic suffix of the recording>
    internal static int Run(string[] args,Action<int>? restart=null){
        // Gone before the guard was ready (the first second or two of a recording): how it ended is no longer known.
        Process found;try{found=Process.GetProcessById(int.Parse(args[1],CultureInfo.InvariantCulture));}catch(ArgumentException){return 0;}
        using var program=found;var handle=program.SafeHandle;int sources=int.Parse(args[2],CultureInfo.InvariantCulture);
        var watch=Stopwatch.StartNew();program.WaitForExit();
        if(!GetExitCodeProcess(handle,out uint code)||GetSystemMetrics(0x2000)!=0||!Restarts(code,args.Length>3&&args[3]=="again",watch.Elapsed))return 0;
        CrashReport.Write($"The program ended by a fault during a recording (exit code 0x{code:X8}); it was started again",null);
        if(restart!=null){restart(sources);return 0;}
        var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,WorkingDirectory=AppContext.BaseDirectory};
        info.ArgumentList.Add(ResumeArgument);info.ArgumentList.Add(sources.ToString(CultureInfo.InvariantCulture));info.ArgumentList.Add(args.Length>4?args[4]:"");Process.Start(info)?.Dispose();return 0;
    }
    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        Check(new uint[]{0x675,0xC0000005,0xC0000409,0xE0434352,0x80131623,0xCFFFFFFF}.All(IsCrash)&&!new uint[]{0,1,2,0xFFFFFFFF,0x40010004,0xC000013A}.Any(IsCrash),"Faults are told from a normal end, Task Manager and the end of the Windows session");
        Check(Restarts(0x675,true,TimeSpan.FromMinutes(5))&&Restarts(0x675,false,TimeSpan.FromSeconds(5))&&!Restarts(0x675,true,TimeSpan.FromSeconds(20)),"A program that fails again right after a restart is not started once more");
        // Real processes: one ends with a fault code, one normally.
        string? folder=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT"),own=Path.Combine(Path.GetTempPath(),"tka-guard-"+Guid.NewGuid().ToString("N"));Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",own);
        try{
            foreach(var (code,expected) in new[]{(1653,true),(0,false)}){
                var info=new ProcessStartInfo("cmd.exe","/d /c \"ping -n 2 127.0.0.1 >nul & exit "+code+"\""){UseShellExecute=false,CreateNoWindow=true};
                using var program=Process.Start(info)!;int asked=0;Run([Argument,program.Id.ToString(CultureInfo.InvariantCulture),"3","first"],s=>asked=s);
                Check(asked==(expected?3:0),expected?"After a fault the program is started again with the same sources":"After a normal end nothing is started");
            }
            Check(Directory.GetFiles(own,"crash-*.txt").Length==1,"The guard leaves a crash note");
        }finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",folder);try{Directory.Delete(own,true);}catch(Exception){}}
    }
}
