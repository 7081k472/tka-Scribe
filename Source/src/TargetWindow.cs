using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace TkaScribe;
// The window a dictation would be pasted into: its name for the countdown ("Outlook · Neue E-Mail") and whether it can take text at all.
internal static class TargetWindow
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int count);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    // Desktop, taskbar, start menu and similar shell surfaces take no text.
    static readonly string[] ShellClasses=["Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","NotifyIconOverflowWindow","Windows.UI.Core.CoreWindow","TopLevelWindowForOverflowXamlIsland","XamlExplorerHostIslandWindow"];
    internal static string ClassOf(IntPtr window){var b=new StringBuilder(256);GetClassName(window,b,b.Capacity);return b.ToString();}
    internal static string TitleOf(IntPtr window){var b=new StringBuilder(512);GetWindowText(window,b,b.Capacity);return b.ToString();}
    static int ProcessOf(IntPtr window){GetWindowThreadProcessId(window,out uint id);return (int)id;}
    // Not usable: no window, an invisible one, the shell, or a window of tka-Scribe itself (the text would land in its own boxes).
    internal static bool Usable(IntPtr window){
        if(window==IntPtr.Zero||!IsWindowVisible(window))return false;
        if(ShellClasses.Contains(ClassOf(window),StringComparer.Ordinal))return false;
        return ProcessOf(window)!=Environment.ProcessId;
    }
    internal static string Describe(IntPtr window){
        if(!Usable(window))return "no window (click where the text belongs)";
        string program="";try{using var p=Process.GetProcessById(ProcessOf(window));program=p.ProcessName;}catch(Exception){}
        string title=TitleOf(window).Trim();if(title.Length>48)title=title[..45]+" …";
        return program.Length==0?title:title.Length==0||title.Equals(program,StringComparison.OrdinalIgnoreCase)?program:program+" · "+title;
    }
}
