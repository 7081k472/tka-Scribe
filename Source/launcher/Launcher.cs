using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly:System.Reflection.AssemblyVersion("0.15.4.0")]
[assembly:System.Reflection.AssemblyFileVersion("0.15.4.0")]
[assembly:System.Reflection.AssemblyProduct("tka-Scribe")]
// Tiny launcher uses the .NET Framework built into supported Windows 11.
// The actual WPF app and its private, self-contained runtime live in Program.
internal static class Launcher
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern uint GetFileAttributesW(string path);
    static string Quote(string arg){
        var b=new StringBuilder("\"");int slash=0;
        foreach(char c in arg){if(c=='\\'){slash++;continue;}if(c=='\"'){b.Append('\\',slash*2+1);b.Append(c);}else{b.Append('\\',slash);b.Append(c);}slash=0;}
        b.Append('\\',slash*2);return b.Append('"').ToString();
    }
    // The program file carries the "downloaded from the internet" mark (an alternate data stream Zone.Identifier).
    static bool MarkedAsDownloaded(string path){try{return GetFileAttributesW(path+":Zone.Identifier")!=0xFFFFFFFF;}catch{return false;}}
    // What went wrong when Windows did not start Program\tka-Scribe.exe, and what helps. "Zugriff verweigert" (error 5) used to be shown
    // as "Please extract the entire application folder" although nothing was missing: Windows or a security program refused to start it.
    internal static string Explain(Exception ex,string exe){
        var win32=ex as Win32Exception;int code=win32!=null?win32.NativeErrorCode:0;bool marked=MarkedAsDownloaded(exe); // C# 5: the launcher is built with the .NET Framework compiler
        string text;
        if(code==2||code==3||!File.Exists(exe))
            text="The program file was not found:\n"+exe+"\n\nExtract the whole ZIP file into a folder first (do not start it from inside the ZIP), and keep the folders Program and models next to tka-Scribe.exe.";
        else if(code==5||code==1260||code==4551||code==225||code==1920)
            text="Windows did not allow tka-Scribe to start (error "+code+": "+ex.Message+").\n\n"+
                 "The files are there; a protection rule blocked the program file:\n"+exe+"\n\n"+
                 "Common causes and what helps:\n"+
                 "- Company rules for programs (AppLocker, Microsoft Defender rules, Smart App Control): ask your IT department to allow this folder.\n"+
                 "- The antivirus program blocked or quarantined the file: see Windows Security > Virus & threat protection > Protection history.\n"+
                 "- A folder in which programs may not run (network drive, synced or protected folder): extract the ZIP to a local folder, for example C:\\Tools\\tka-Scribe.\n"+
                 (marked?"- The files are marked as downloaded from the internet: before extracting, right-click the ZIP file > Properties > Unblock, then extract it again.\n":"");
        else text="Could not start tka-Scribe (error "+code+": "+ex.Message+").\n\n"+exe+"\n\nExtract the whole ZIP file again into a local folder and try once more.";
        Log(exe,code,ex.Message,marked);return text;
    }
    // A note for support in the user profile (the program folder may be the place that is not allowed).
    static void Log(string exe,int code,string message,bool marked){
        try{string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"tka-Scribe");Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,"launcher-errors.txt"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  error "+code+" · "+message+" · "+exe+" · exists "+File.Exists(exe)+" · downloaded mark "+marked+Environment.NewLine);}catch{}
    }
    // 0.15.3.1: an update renames Program to Program.previous and Program.new to Program. If the PC goes off between the two, there is no
    // Program folder: the former one comes back.
    static void Repair(string root){
        try{string program=Path.Combine(root,"Program"),previous=Path.Combine(root,"Program.previous");
            if(!Directory.Exists(program)&&File.Exists(Path.Combine(previous,"tka-Scribe.exe")))Directory.Move(previous,program);}catch{}
    }
    static int Main(string[] args){
        bool cli=args.Length>0&&args[0]!="--startup";
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string exe=Path.Combine(root,"Program","tka-Scribe.exe");Repair(root);
        try{
            var info=new ProcessStartInfo(exe){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=cli,RedirectStandardError=cli};
            info.Arguments=string.Join(" ",Array.ConvertAll(args,Quote));
            using(var process=Process.Start(info)){
                if(!cli)return 0;
                Task output=process.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput());
                Task error=process.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError());
                process.WaitForExit();Task.WaitAll(output,error);return process.ExitCode;
            }
        }catch(Exception ex){string text=Explain(ex,exe);if(!cli)MessageBox.Show(text,"tka-Scribe",MessageBoxButtons.OK,MessageBoxIcon.Error);else Console.Error.WriteLine(text);return 1;}
    }
}
