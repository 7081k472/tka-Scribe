using System.Collections.Concurrent;
using System.Security.Cryptography;
namespace TkaScribe;
// SHA-256 verification of large model files with a small per-process memory of what was already proven. The first check of a
// file in a process run reads it completely; the proof is reused only while the full path, length and last-write time are unchanged,
// so a replaced or edited file is verified again. Nothing is stored on disk.
internal static class FileVerification
{
    static readonly ConcurrentDictionary<string,(long Length,long Ticks,string Hash)> proven=new(StringComparer.OrdinalIgnoreCase);
    // Number of full reads in this process (used by tests).
    internal static int Reads;
    internal static void Forget()=>proven.Clear();
    internal static async Task<bool> MatchesAsync(string path,string expectedSha256,CancellationToken token=default){
        string expected=expectedSha256.ToLowerInvariant();var info=new FileInfo(path);string key=info.FullName;
        if(info.Exists&&proven.TryGetValue(key,out var known)&&known.Length==info.Length&&known.Ticks==info.LastWriteTimeUtc.Ticks&&known.Hash==expected)return true;
        string hash;Interlocked.Increment(ref Reads);
        await using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1<<20,FileOptions.Asynchronous|FileOptions.SequentialScan))hash=Convert.ToHexString(await SHA256.HashDataAsync(stream,token)).ToLowerInvariant();
        // Length and time are read again after hashing: a file that changed while it was read is not remembered as proven.
        var after=new FileInfo(path);
        if(hash==expected&&after.Length==info.Length&&after.LastWriteTimeUtc==info.LastWriteTimeUtc){proven[key]=(info.Length,info.LastWriteTimeUtc.Ticks,expected);return true;}
        proven.TryRemove(key,out _);return hash==expected;
    }
}