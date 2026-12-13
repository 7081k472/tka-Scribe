using System.Diagnostics;
using System.Text.Json;
namespace TkaScribe;
// Append-only metadata: bounded RAM regardless of meeting length. Never accepts
// TranscriptEvent/Text/PCM as an argument; callers pass explicit metric objects.
// Disk use is bounded too: starting a session keeps only the newest session logs (acceleration-*.json calibration is never touched),
// and writes are flushed about once per second instead of after every entry.
// 0.12.8.9 (user choice 2026-12-06, S3): logs of recordings and file transcriptions are kept apart from dictation logs ("dictation-<id>.jsonl"):
// before, every dictation and every period with the dictation model kept ready wrote one of the 20 kept logs, so a meeting's log was gone a day later.
internal sealed class Diagnostics : IDisposable
{
    internal const int KeepSessions=100,KeepDays=30,KeepDictations=10;internal const long KeepBytes=300L*1024*1024,KeepDictationBytes=20L*1024*1024;internal const int FlushMilliseconds=1000;
    internal const string DictationPrefix="dictation-";
    internal static bool IsDictation(FileInfo file)=>file.Name.StartsWith(DictationPrefix,StringComparison.OrdinalIgnoreCase);
    readonly object sync=new();
    readonly Action<string> status;
    readonly Stopwatch clock=Stopwatch.StartNew();long lastFlush;
    StreamWriter? writer;
    bool disabled;
    public Diagnostics(Guid session,Action<string> status,bool dictation=false)
    {
        this.status=status;
        try {
            string dir=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT")??Path.Combine(AppContext.BaseDirectory,"diagnostics");
            Directory.CreateDirectory(dir);PruneAll(dir,dictation);writer=new(Path.Combine(dir,(dictation?DictationPrefix:"")+session+".jsonl"),false,new System.Text.UTF8Encoding(false));
        }catch(Exception ex){Disable(ex);}
    }
    // Keeps the newest session logs: at most "keep" files and about "maxBytes" in total. Only *.jsonl files are considered; a
    // log that cannot be deleted (still open elsewhere) is skipped. Returns the number of deleted files.
    // "match" picks the class of logs (null = all), "maxAge" also removes older ones.
    internal static int Prune(string folder,int keep,long maxBytes,Func<FileInfo,bool>? match=null,TimeSpan? maxAge=null){
        int deleted=0;
        try{
            long total=0;int kept=0;var oldest=maxAge is {} age?DateTime.UtcNow-age:DateTime.MinValue;
            foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*.jsonl").Where(f=>match==null||match(f)).OrderByDescending(f=>f.LastWriteTimeUtc).ThenByDescending(f=>f.Name)){
                if(kept<keep&&total+file.Length<=maxBytes&&file.LastWriteTimeUtc>=oldest){kept++;total+=file.Length;continue;}
                try{file.Delete();deleted++;}catch{}
            }
        }catch{}
        return deleted;
    }
    // Recordings and file transcriptions: up to KeepSessions logs of the last KeepDays days (KeepBytes in all); dictations: the newest KeepDictations.
    // One place is left for the log that is about to be created.
    internal static int PruneAll(string folder,bool forDictation=false)=>Prune(folder,KeepSessions-(forDictation?0:1),KeepBytes,f=>!IsDictation(f),TimeSpan.FromDays(KeepDays))+Prune(folder,KeepDictations-(forDictation?1:0),KeepDictationBytes,IsDictation);
    // The running session's log (set by the engine) so that other parts can leave a mark ("translation_restart", "summary_server_start", …): only names and short
    // technical reasons, never transcript text. "at" is the local clock time, which is how the marks are lined up with translation.log and the load samples.
    internal static Diagnostics? Current;
    internal static void Mark(string name,string? detail=null){Current?.Record(new{kind="event",name,detail=detail==null?null:detail.Length>200?detail[..200]:detail,at=Now()});}
    internal static string Now()=>DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
    void Disable(Exception ex){disabled=true;status("Could not save diagnostics: "+ex.Message);}
    public void Record(object value)
    {
        lock(sync){
            if(disabled||writer==null)return;
            try{writer.WriteLine(JsonSerializer.Serialize(value));if(clock.ElapsedMilliseconds-lastFlush>=FlushMilliseconds){writer.Flush();lastFlush=clock.ElapsedMilliseconds;}}catch(Exception ex){Disable(ex);}
        }
    }
    public void Dispose(){lock(sync){try{writer?.Dispose();}catch(Exception ex){Disable(ex);}writer=null;}}
}