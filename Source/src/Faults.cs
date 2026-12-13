namespace TkaScribe;

// Errors the app gets over without telling the user (a sound that cannot play, a voice sample that cannot be deleted, the model that did not
// load ahead of time). Before 0.14.0.7 such a catch was empty and left no trace; now it adds one line to diagnostics/faults.log: time,
// version, place, type and message of the error, never transcript text. A catch stays empty only where nothing is lost (closing, disposing,
// probing). The same error at the same place is written three times, then at most every ten minutes with the number since.
internal static class Faults
{
    internal const string FileName="faults.log";internal const long KeepBytes=200_000;
    const int FirstTimes=3;static readonly TimeSpan Repeat=TimeSpan.FromMinutes(10);
    sealed class Seen{internal int Total,Since;internal DateTime Last;}
    static readonly Dictionary<(string,Type),Seen> seen=new();
    // Never throws. A cancelled operation is not an error.
    internal static void Note(string where,Exception error)=>Note(where,error,CrashReport.Folder,DateTime.Now);
    internal static bool Note(string where,Exception error,string folder,DateTime now){
        if(error is OperationCanceledException)return false;
        try{
            lock(seen){
                var key=(folder+"|"+where,error.GetType());if(!seen.TryGetValue(key,out var entry))seen[key]=entry=new();
                entry.Total++;if(entry.Total>FirstTimes&&now-entry.Last<Repeat){entry.Since++;return false;}
                string message=error.Message.ReplaceLineEndings(" ");if(message.Length>300)message=message[..300]+" …";
                string line=$"{now:yyyy-MM-dd HH:mm:ss}  {BuildInfo.Version}  {where}: {error.GetType().Name}: {message}"+(entry.Since>0?$" ({entry.Since} more since {entry.Last:HH:mm:ss})":"");
                entry.Since=0;entry.Last=now;Directory.CreateDirectory(folder);string path=Path.Combine(folder,FileName);
                // one earlier file is kept, so the log never grows beyond twice its limit
                if(File.Exists(path)&&new FileInfo(path).Length>KeepBytes)File.Move(path,path+".old",true);
                File.AppendAllText(path,line+Environment.NewLine);
            }
            Diagnostics.Mark("fault",where+" · "+error.GetType().Name);return true;
        }catch{return false;}
    }
    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        string folder=Path.Combine(Path.GetTempPath(),"tka-faults-"+Guid.NewGuid().ToString("N"));
        try{
            var start=new DateTime(2026,12,10,9,0,0);string path=Path.Combine(folder,FileName);
            for(int i=0;i<6;i++)Note("test",new IOException("first line\nsecond line"),folder,start.AddSeconds(i));
            var lines=File.ReadAllLines(path);Check(lines.Length==3&&lines[0].Contains("test: IOException: first line second line")&&lines[0].StartsWith("2026-12-10 09:00:00"),"A swallowed error is noted in one line, a repeated one three times");
            Check(Note("test",new IOException("later"),folder,start.AddMinutes(11))&&File.ReadAllLines(path)[^1].Contains("3 more since"),"After ten minutes the same error is noted again with the number since");
            Check(!Note("test",new OperationCanceledException(),folder,start)&&Note("other",new InvalidOperationException("x"),folder,start),"A cancelled operation is no error; another place is noted on its own");
            File.WriteAllText(path,new string('x',(int)KeepBytes+1));Check(Note("third",new IOException("y"),folder,start)&&File.ReadAllLines(path).Length==1&&File.Exists(path+".old"),"The log is limited and keeps one earlier file");
            string blocked=Path.Combine(folder,"file");File.WriteAllText(blocked,"");Check(!Note("test",new IOException("z"),blocked,start),"A log that cannot be written never throws");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: swallowed errors are noted in diagnostics/faults.log, bounded and without repeating themselves");
    }
}
