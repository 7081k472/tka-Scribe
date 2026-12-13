using System.Text;
using System.Windows;
namespace TkaScribe;
// Last-resort error path for the desktop app: write a short crash note (type, message, stack, version - never transcript text
// or audio) and flush the recording headers, then let the process end. The app is not kept running after an unexpected error.
internal static class CrashReport
{
    internal static string Folder=>Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT") is {Length:>0} overridden?overridden:Path.Combine(AppContext.BaseDirectory,"diagnostics");
    static int unobserved;
    // Returns the written file or null; never throws.
    internal static string? Write(string kind,Exception? error,string? folder=null){
        try{
            folder??=Folder;Directory.CreateDirectory(folder);var text=new StringBuilder();
            text.AppendLine("tka-Scribe crash note").AppendLine($"Time: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}").AppendLine($"Build: {BuildInfo.Display}").AppendLine($"Kind: {kind}");
            int depth=0;for(var e=error;e!=null&&depth<3;e=e.InnerException,depth++){text.AppendLine(depth==0?"Exception:":$"Inner exception {depth}:").AppendLine("  Type: "+e.GetType().FullName).AppendLine("  Message: "+(e.Message.Length>500?e.Message[..500]:e.Message)).AppendLine("  Stack trace:").AppendLine(e.StackTrace??"  (none)");}
            if(error==null)text.AppendLine("No exception object was available.");
            for(int attempt=0;attempt<50;attempt++){
                string path=Path.Combine(folder,$"crash-{DateTime.Now:yyyyMMdd-HHmmss-fff}{(attempt==0?"":"-"+attempt)}.txt");
                try{using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read);using var writer=new StreamWriter(stream,new UTF8Encoding(false));writer.Write(text.ToString());Prune(folder);return path;}
                catch(IOException) when(File.Exists(path)){}
            }
        }catch{}
        return null;
    }
    static void Prune(string folder){try{foreach(var file in new DirectoryInfo(folder).EnumerateFiles("crash-*.txt").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(20))try{file.Delete();}catch{}}catch{}}
    // Registers the handlers. "flush" writes the recording headers (SessionFiles.EmergencyFlush) so audio recorded so far stays readable.
    internal static void Install(Application app,Action flush){
        void Flush(){try{flush();}catch(Exception fault){Faults.Note("recording headers after a crash",fault);}}
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{Write(e.IsTerminating?"UnhandledException (process ending)":"UnhandledException",e.ExceptionObject as Exception);Flush();};
        app.DispatcherUnhandledException+=(_,e)=>{Write("DispatcherUnhandledException (UI thread)",e.Exception);Flush();e.Handled=false;};
        // Unobserved task errors do not end the process; keep a few notes so they can be traced.
        TaskScheduler.UnobservedTaskException+=(_,e)=>{if(Interlocked.Increment(ref unobserved)<=5)Write("UnobservedTaskException (process continues)",e.Exception);e.SetObserved();};
    }
}