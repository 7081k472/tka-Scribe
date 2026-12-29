using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
namespace TkaScribe;

// 0.15.0.2 (user request 2026-12-12): updates from GitHub Releases. "Check for updates" beside the version asks the GitHub API for the
// latest release of Repository; a newer version is shown there and can be installed at once:
//  1. download the release asset tka-Scribe-v<version>-Portable-x64.zip (since 0.15.1.0 the same ZIP people download: Portable and
//     Manual without model weights; until 0.15.0.3 a separate <stem>-Update.zip), checked against the SHA-256 that GitHub
//     publishes for the asset (or a <asset>.sha256 file);
//  2. extract it to %TEMP%\tka-Scribe-update\<version> and check that Portable\Program\version.json names this version;
//     only Program and the launcher are taken from it (its settings, glossary and model list are factory files);
//  3. start the NEW program from there with --apply-update; the running app quits normally (open files are finished first);
//  4. the helper waits for the old process, renames Portable\Program to Program.previous, copies the new Program folder in,
//     moves Program\diagnostics over, replaces the launcher and starts tka-Scribe again;
//  5. the new version deletes Program.previous and the temporary folder after it has run for two minutes.
// Settings, glossary, recordings, voice profiles and models are outside Program and stay untouched. Only the request to GitHub
// leaves the PC (no user data); the automatic check runs at most once a day and can be switched off.
internal sealed record UpdateInfo(string Version,string Tag,string Notes,string PageUrl,string AssetName,string AssetUrl,long Bytes,string? Sha256,string? ShaUrl,string? SetupName=null,string? SetupUrl=null,string? SetupSha256=null);

internal static class Updates
{
    // The GitHub repository "owner/name" that publishes tka-Scribe; AppSettings.UpdateRepository can override it.
    internal const string DefaultRepository="7081k472/tka-Scribe";
    internal static string ApiBase="https://api.github.com";
    internal static Func<HttpClient> ClientFactory=()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=true,MaxAutomaticRedirections=5,ConnectTimeout=TimeSpan.FromSeconds(20)}){Timeout=Timeout.InfiniteTimeSpan};
    internal const string AssetSuffix="-Portable-x64.zip";internal static string AssetName(string version)=>"tka-Scribe-v"+version+AssetSuffix; // 0.15.1.1: versions are always written v1.2.3.4 (tka Build & Release Spec)

    // 0.15.1.1: an installed copy (C:\Program Files, PortablePaths.Installed) updates by running the new Setup, which needs administrator
    // rights there; a portable copy swaps its Program folder as before.
    internal static bool InstalledMode=PortablePaths.Installed;
    internal static string SetupName(string version)=>"tka-Scribe-v"+version+"-Setup-x64.exe";
    internal static string Repository(AppSettings settings)=>Clean(settings.UpdateRepository)??Clean(DefaultRepository)??"";
    static string? Clean(string? repo){repo=repo?.Trim().Trim('/');return repo is {Length:>2}&&System.Text.RegularExpressions.Regex.IsMatch(repo,@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")?repo:null;}

    // "v0.15.0.3" > "0.15.0.2"; anything that is not a plain version number is never newer.
    internal static bool Newer(string candidate,string current)=>Version.TryParse(candidate.TrimStart('v','V'),out var a)&&Version.TryParse(current.TrimStart('v','V'),out var b)&&a>b;

    static HttpRequestMessage Request(string url,bool json){
        var request=new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("tka-Scribe-update-check");if(json)request.Headers.Accept.ParseAdd("application/vnd.github+json");
        return request;
    }

    // The latest published release (GitHub leaves out drafts and pre-releases), or null when it is not newer than this build.
    internal static async Task<UpdateInfo?> Latest(string repository,CancellationToken token){
        if(Clean(repository)==null)throw new InvalidOperationException("No update source is set.");
        using var http=ClientFactory();http.Timeout=TimeSpan.FromSeconds(30);
        using var response=await http.SendAsync(Request($"{ApiBase}/repos/{repository}/releases/latest",true),token);
        if(response.StatusCode==System.Net.HttpStatusCode.NotFound)return null; // no release published yet
        response.EnsureSuccessStatusCode();
        var info=Parse(await response.Content.ReadAsStringAsync(token));
        return info!=null&&Newer(info.Version,BuildInfo.Version)?info with{Notes=await AllNotes(http,repository,info,BuildInfo.Version,token)}:null;
    }
    // 0.15.4.2 (spec 5.5): someone who skipped versions sees the changes of every published version since the installed one, newest first, each
    // under its version. When the list cannot be read, the notes of the newest version alone are shown; the update itself does not depend on it.
    internal static async Task<string> AllNotes(HttpClient http,string repository,UpdateInfo newest,string installed,CancellationToken token){
        try{
            using var response=await http.SendAsync(Request($"{ApiBase}/repos/{repository}/releases?per_page=50",true),token);response.EnsureSuccessStatusCode();
            return Combine(await response.Content.ReadAsStringAsync(token),newest,installed);
        }catch(Exception fault) when(!token.IsCancellationRequested&&fault is HttpRequestException or JsonException or IOException or OperationCanceledException or InvalidOperationException or KeyNotFoundException){token.ThrowIfCancellationRequested();return newest.Notes;}
    }
    internal static string Combine(string json,UpdateInfo newest,string installed){
        using var document=JsonDocument.Parse(json);var found=new Dictionary<Version,string>{[Version.Parse(newest.Version)]=newest.Notes};
        foreach(var release in document.RootElement.EnumerateArray()){
            bool Is(string name)=>release.TryGetProperty(name,out var flag)&&flag.ValueKind==JsonValueKind.True;
            string version=(release.GetProperty("tag_name").GetString()??"").TrimStart('v','V');
            if(Is("draft")||Is("prerelease")||!Newer(version,installed)||Newer(version,newest.Version))continue;
            found.TryAdd(Version.Parse(version),WhatsNew(release.TryGetProperty("body",out var body)?body.GetString()??"":""));
        }
        var shown=found.Where(x=>x.Value.Length>0).OrderByDescending(x=>x.Key).ToArray();
        return shown.Length<2?newest.Notes:string.Join("\n\n",shown.Select(x=>$"v{x.Key}\n\n{x.Value}"));
    }

    // Documentation screenshots only (--update-window, --update-available): the next version with the notes of this release.
    internal static UpdateInfo Preview(){var v=Version.Parse(BuildInfo.Version);string next=$"{v.Major}.{v.Minor}.{v.Build}.{Math.Max(0,v.Revision)+1}";string notes=string.Join("\n",ChangelogWindow.Read().Replace("\r","").Split('\n').Skip(1).SkipWhile(l=>l.Trim().Length==0).TakeWhile(l=>!l.StartsWith("v")));return new(next,"v"+next,WhatsNew("## Download\n\n| | |\n|---|---|\n| **Installer** | recommended |\n\n## Changes\n\n"+notes),"https://github.com/",AssetName(next),"https://github.com/",281_000_000,new string('0',64),null);}
    // 0.15.4.1: the text of a release is Markdown for the GitHub page (download table, links, system requirements). The update window shows only
    // its section "Changes", as plain lines; a text without that section is shown as a whole, also without Markdown characters.
    internal static string WhatsNew(string body){
        body=body.Replace("\r","");var start=System.Text.RegularExpressions.Regex.Match(body,@"(?m)^#{1,6}[ \t]+Changes[ \t]*$");
        if(start.Success){body=body[(start.Index+start.Length)..];var next=System.Text.RegularExpressions.Regex.Match(body,@"(?m)^#{1,2}[ \t]+\S");if(next.Success)body=body[..next.Index];}
        var lines=body.Split('\n').Where(line=>!line.TrimStart().StartsWith('|')).Select(line=>{
            line=System.Text.RegularExpressions.Regex.Replace(line,@"^#{1,6}[ \t]+","");line=System.Text.RegularExpressions.Regex.Replace(line,@"\[([^\]]+)\]\([^)\s]+\)","$1");
            line=System.Text.RegularExpressions.Regex.Replace(line,@"\*\*(.+?)\*\*","$1");return System.Text.RegularExpressions.Regex.Replace(line,"`([^`]+)`","$1").Replace(@"\\",@"\").TrimEnd();});
        return string.Join("\n",lines).Trim();
    }
    internal static UpdateInfo? Parse(string json){
        using var document=JsonDocument.Parse(json);var root=document.RootElement;
        string tag=root.GetProperty("tag_name").GetString()??"";string version=tag.TrimStart('v','V');
        if(!Version.TryParse(version,out _))return null;
        string notes=root.TryGetProperty("body",out var body)?body.GetString()??"":"";string page=root.TryGetProperty("html_url",out var html)?html.GetString()??"":"";
        JsonElement? asset=null;string? shaUrl=null;
        foreach(var a in root.GetProperty("assets").EnumerateArray()){
            string name=a.GetProperty("name").GetString()??"";
            if(string.Equals(name,AssetName(version),StringComparison.OrdinalIgnoreCase))asset=a;
        }
        if(asset is not {} chosen)return null;
        string assetName=chosen.GetProperty("name").GetString()!;
        foreach(var a in root.GetProperty("assets").EnumerateArray())if(a.GetProperty("name").GetString()==assetName+".sha256")shaUrl=a.GetProperty("browser_download_url").GetString();
        string? sha=chosen.TryGetProperty("digest",out var digest)&&digest.GetString() is {} d&&d.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)?d[7..].ToLowerInvariant():null;
        string? setupUrl=null,setupSha=null;
        foreach(var a in root.GetProperty("assets").EnumerateArray())if(string.Equals(a.GetProperty("name").GetString(),SetupName(version),StringComparison.OrdinalIgnoreCase)){setupUrl=a.GetProperty("browser_download_url").GetString();setupSha=a.TryGetProperty("digest",out var sd)&&sd.GetString() is {} s&&s.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)?s[7..].ToLowerInvariant():null;}
        return new(version,tag,WhatsNew(notes),page,assetName,chosen.GetProperty("browser_download_url").GetString()!,chosen.GetProperty("size").GetInt64(),sha,shaUrl,setupUrl!=null?SetupName(version):null,setupUrl,setupSha);
    }

    internal static string StagingRoot=>Path.Combine(Path.GetTempPath(),"tka-Scribe-update");

    // Code signature (tka Build & Release Spec 1.3, 5.8): a signed program (GitHub build, signed by SignPath) installs only updates whose
    // Setup, or whose launcher and own program files, carry a valid Authenticode signature of the same publisher. An unsigned program
    // (a local build, or a version from before signing) keeps the checksum check alone, so the move to signed releases needs no extra step.
    internal static Func<string?> RequiredPublisher=()=>Signer(Environment.ProcessPath??"");
    internal static readonly string[] SignedFiles=["tka-Scribe.exe","Program/tka-Scribe.exe","Program/tka-Scribe.dll"];

    // The publisher (common name) of a file's valid Authenticode signature, or null when the file is unsigned or the signature is not valid.
    internal static string? Signer(string file){
        if(!File.Exists(file)||!WinTrust.Valid(file))return null;
        try{
#pragma warning disable SYSLIB0057
            using var certificate=new System.Security.Cryptography.X509Certificates.X509Certificate2(System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
            return certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName,false);
        }catch(System.Security.Cryptography.CryptographicException){return null;}
    }

    static void CheckSignatures(string folderOrFile,bool setup){
        if(RequiredPublisher() is not {Length:>0} publisher)return;
        foreach(string file in setup?[folderOrFile]:SignedFiles.Select(f=>Path.Combine(folderOrFile,f)))
            if(Signer(file)!=publisher)throw new InvalidDataException($"{Path.GetFileName(file)} in the update is not signed by {publisher}; the update was not installed.");
    }

    static class WinTrust{
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct FileInfo{public uint Size;public IntPtr Path;public IntPtr Handle;public IntPtr Subject;}
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Data{public uint Size;public IntPtr PolicyCallback;public IntPtr SipClient;public uint UiChoice;public uint Revocation;public uint UnionChoice;public IntPtr File;public uint StateAction;public IntPtr State;public IntPtr UrlReference;public uint ProviderFlags;public uint UiContext;public IntPtr SignatureSettings;}
        [System.Runtime.InteropServices.DllImport("wintrust.dll",ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref Data data);
        static Guid GenericVerifyV2=new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        // Offline check (no revocation lookup): embedded signature, trusted chain, unchanged file; an expired certificate counts when timestamped.
        internal static bool Valid(string file){
            IntPtr path=System.Runtime.InteropServices.Marshal.StringToHGlobalUni(file);
            IntPtr info=System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf<FileInfo>());
            try{
                System.Runtime.InteropServices.Marshal.StructureToPtr(new FileInfo{Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf<FileInfo>(),Path=path},info,false);
                var data=new Data{Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf<Data>(),UiChoice=2,Revocation=0,UnionChoice=1,File=info,StateAction=1,ProviderFlags=0x10};
                int result=WinVerifyTrust(new IntPtr(-1),ref GenericVerifyV2,ref data);
                data.StateAction=2;WinVerifyTrust(new IntPtr(-1),ref GenericVerifyV2,ref data);
                return result==0;
            }finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(info);System.Runtime.InteropServices.Marshal.FreeHGlobal(path);}
        }
    }

    // Downloads and checks the update; returns the extracted Portable folder (Program folder and launcher), or for an installed copy the
    // checked Setup file.
    internal static async Task<string> Prepare(UpdateInfo info,Action<long,long>? progress,CancellationToken token){
        using var http=ClientFactory();
        if(InstalledMode){
            if(info.SetupUrl==null||info.SetupName==null||info.SetupSha256 is not {Length:64})throw new InvalidDataException("The release has no installer with a published SHA-256 checksum, so it is not installed.");
            string setupFolder=Path.Combine(StagingRoot,info.Version);if(Directory.Exists(setupFolder))Directory.Delete(setupFolder,true);Directory.CreateDirectory(setupFolder);
            string setup=Path.Combine(setupFolder,info.SetupName);
            try{await Download(http,info.SetupUrl,setup,info.SetupSha256,0,progress,token);CheckSignatures(setup,true);return setup;}
            catch{try{Directory.Delete(setupFolder,true);}catch(IOException){}catch(UnauthorizedAccessException){}throw;}
        }
        string? expected=info.Sha256;
        if(expected==null&&info.ShaUrl!=null){using var r=await http.SendAsync(Request(info.ShaUrl,false),token);r.EnsureSuccessStatusCode();expected=(await r.Content.ReadAsStringAsync(token)).Split((char[])[' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();}
        if(expected is not {Length:64})throw new InvalidDataException("The release publishes no SHA-256 checksum for the update, so it is not installed.");
        string folder=Path.Combine(StagingRoot,info.Version);if(Directory.Exists(folder))Directory.Delete(folder,true);Directory.CreateDirectory(folder);
        string zip=Path.Combine(StagingRoot,info.AssetName);
        try{
            await Download(http,info.AssetUrl,zip,expected,info.Bytes,progress,token);
            ZipFile.ExtractToDirectory(zip,folder); // refuses entries that would land outside the folder
            string portable=Path.Combine(folder,"Portable");
            Check(portable,info.Version);
            CheckSignatures(portable,false);
            return portable;
        }catch{try{Directory.Delete(folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}throw;}
        finally{try{File.Delete(zip);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }

    static async Task Download(HttpClient http,string url,string path,string expected,long size,Action<long,long>? progress,CancellationToken token){
        using var response=await http.SendAsync(Request(url,false),HttpCompletionOption.ResponseHeadersRead,token);
        response.EnsureSuccessStatusCode();long total=response.Content.Headers.ContentLength??size;bool matches;
        await using(var input=await response.Content.ReadAsStreamAsync(token))
        await using(var output=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None,1<<20,true)){
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var buffer=new byte[1<<20];long done=0;int read;
            while((read=await input.ReadAsync(buffer,token))>0){await output.WriteAsync(buffer.AsMemory(0,read),token);hash.AppendData(buffer,0,read);done+=read;progress?.Invoke(done,total);}
            matches=Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant()==expected;
        }
        if(!matches){File.Delete(path);throw new InvalidDataException("The downloaded update does not match its published checksum; it was not installed.");}
    }

    internal static void Check(string folder,string version){
        string manifest=Path.Combine(folder,"Program","version.json");
        if(!File.Exists(manifest))throw new InvalidDataException("The update package has no Portable\\Program\\version.json.");
        using var document=JsonDocument.Parse(File.ReadAllText(manifest));
        if(document.RootElement.GetProperty("version").GetString()!=version)throw new InvalidDataException("The update package holds another version than the release.");
        foreach(string file in new[]{"Program/tka-Scribe.exe","Program/tka-Scribe.dll"})if(!File.Exists(Path.Combine(folder,file)))throw new InvalidDataException("The update package is incomplete ("+file+" is missing).");
    }

    internal static string PortableRoot=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));

    // Starts the new program as the installer; the caller then quits. The helper does nothing until this process has ended.
    internal static void StartInstall(string staged){
        if(InstalledMode&&staged.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)){Process.Start(SetupHelper(staged,Environment.ProcessId,PortablePaths.ProgramRoot))?.Dispose();return;}
        var info=new ProcessStartInfo(Path.Combine(staged,"Program","tka-Scribe.exe")){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=staged};
        foreach(string arg in new[]{"--apply-update",Environment.ProcessId.ToString(),staged,PortableRoot})info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose();
    }

    // Installed copy: a small Windows PowerShell script waits until this process has ended, runs the checked Setup silently (with the
    // administrator prompt when the program folder is write-protected) and starts the app again as the user.
    internal static ProcessStartInfo SetupHelper(string setup,int pid,string programRoot){
        bool writable;try{string probe=Path.Combine(programRoot,".write-test-"+Guid.NewGuid().ToString("N"));File.WriteAllText(probe,"");File.Delete(probe);writable=true;}catch(Exception fault) when(fault is IOException or UnauthorizedAccessException){writable=false;}
        string script=Path.Combine(Path.GetDirectoryName(setup)!,"run-setup.ps1");
        File.WriteAllText(script,"param([int]$Id,[string]$Setup,[string]$App,[string]$Scope,[string]$Elevate)\r\n"+
            "try{Wait-Process -Id $Id -Timeout 900 -ErrorAction Stop}catch{}\r\n"+
            "$arguments=@('/SILENT','/SUPPRESSMSGBOXES','/NORESTART',$Scope)\r\n"+
            "try{if($Elevate -eq '1'){Start-Process -FilePath $Setup -ArgumentList $arguments -Verb RunAs -Wait}else{Start-Process -FilePath $Setup -ArgumentList $arguments -Wait}}catch{}\r\n"+
            "Start-Process -FilePath $App\r\n");
        var info=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(setup)!};
        foreach(string arg in new[]{"-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-WindowStyle","Hidden","-File",script,"-Id",pid.ToString(),"-Setup",setup,"-App",Path.Combine(programRoot,"tka-Scribe.exe"),"-Scope",writable?"/CURRENTUSER":"/ALLUSERS","-Elevate",writable?"0":"1"})info.ArgumentList.Add(arg);
        return info;
    }

    // --apply-update <pid> <staged folder> <portable folder>: runs from the staged copy.
    internal static int Apply(string[] args){
        string staged=args[2],portable=args[3],log=Path.Combine(staged,"update.log");
        void Log(string text){try{File.AppendAllText(log,$"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\n");}catch(IOException){}}
        try{
            Log("waiting for the running app (process "+args[1]+")");
            try{using var old=Process.GetProcessById(int.Parse(args[1]));if(!old.WaitForExit(TimeSpan.FromMinutes(15)))throw new TimeoutException("tka-Scribe did not end within 15 minutes; the update was not installed.");}catch(ArgumentException){}
            ApplyFiles(staged,portable);Log("installed");
            try{File.Copy(log,Path.Combine(portable,"Program","diagnostics","update.log"),true);}catch(IOException){}catch(UnauthorizedAccessException){}
            if(Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_UPDATE_NO_RESTART")!="1") // release check of the swap without opening a window
                Process.Start(new ProcessStartInfo(Path.Combine(portable,"tka-Scribe.exe")){UseShellExecute=false,WorkingDirectory=portable})?.Dispose();
            return 0;
        }catch(Exception fault){
            Log("failed: "+fault);
            try{if(System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(Path.Combine(portable,"tka-Scribe.json")),"\"UiLanguage\"\\s*:\\s*\"Deutsch\""))Localization.Set(Localization.German);}catch(Exception){} // the helper has no settings of its own
            System.Windows.MessageBox.Show(Localization.T("The update could not be installed:")+"\n"+fault.Message+"\n\n"+Localization.T("The previous version stays in place and starts again."),Localization.T("tka-Scribe update"),System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);
            try{Process.Start(new ProcessStartInfo(Path.Combine(portable,"tka-Scribe.exe")){UseShellExecute=false,WorkingDirectory=portable})?.Dispose();}catch(Exception){}
            return 1;
        }
    }

    // Swaps the Program folder; on any failure the previous folder is put back. 0.15.3.1: the new folder is copied completely beside the old one
    // first (Program.new), then two renames follow. Before, the old folder was moved away before the copy: with a new file that a virus scanner
    // held, or a write-protected one, the half-copied folder could not be deleted and the old program did not come back.
    internal static void ApplyFiles(string staged,string portable){
        string program=Path.Combine(portable,"Program"),previous=Path.Combine(portable,"Program.previous"),incoming=Path.Combine(staged,"Program");
        if(!Directory.Exists(incoming))throw new InvalidDataException("The update package has no Program folder.");
        string fresh=Path.Combine(portable,"Program.new");Remove(fresh);
        try{Copy(incoming,fresh);Remove(previous);}catch{TryRemove(fresh);throw;}
        try{Retry(()=>Directory.Move(program,previous));}catch{TryRemove(fresh);throw;} // the old process may need a moment to release its files
        try{Retry(()=>Directory.Move(fresh,program));}
        catch{Retry(()=>Directory.Move(previous,program));TryRemove(fresh);throw;}
        // The logs move over; the program itself is installed, so a log that is still open stops nothing.
        string oldDiagnostics=Path.Combine(previous,"diagnostics"),newDiagnostics=Path.Combine(program,"diagnostics");
        try{if(Directory.Exists(oldDiagnostics)){Remove(newDiagnostics);Directory.Move(oldDiagnostics,newDiagnostics);}}
        catch(Exception fault) when(fault is IOException or UnauthorizedAccessException){try{Copy(oldDiagnostics,newDiagnostics);}catch(Exception again) when(again is IOException or UnauthorizedAccessException){}}
        string launcher=Path.Combine(staged,"tka-Scribe.exe"),target=Path.Combine(portable,"tka-Scribe.exe");
        if(File.Exists(launcher))try{if(File.Exists(target))File.Copy(target,Path.Combine(previous,"launcher-tka-Scribe.exe"),true);File.Copy(launcher,target,true);}catch(IOException){}catch(UnauthorizedAccessException){} // the old launcher keeps working
        // 0.15.1.1: the manual lives in Portable\Manual and is replaced with the program (generated files only; the app falls back to its embedded copy)
        string manual=Path.Combine(staged,"Manual"),manualTarget=Path.Combine(portable,"Manual");
        if(Directory.Exists(manual))try{if(Directory.Exists(manualTarget))Directory.Delete(manualTarget,true);Copy(manual,manualTarget);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    static void Retry(Action action){for(int i=0;;i++){try{action();return;}catch(Exception) when(i<20){Thread.Sleep(500);}}}
    static void Copy(string from,string to){
        Directory.CreateDirectory(to);
        foreach(string dir in Directory.GetDirectories(from,"*",SearchOption.AllDirectories))Directory.CreateDirectory(Path.Combine(to,Path.GetRelativePath(from,dir)));
        foreach(string file in Directory.GetFiles(from,"*",SearchOption.AllDirectories)){string target=Path.Combine(to,Path.GetRelativePath(from,file));File.Copy(file,target,false);Writable(target);}
    }
    // A write-protected file would refuse the next update.
    static void Writable(string file){var set=File.GetAttributes(file);if((set&FileAttributes.ReadOnly)!=0)File.SetAttributes(file,set&~FileAttributes.ReadOnly);}
    static void Remove(string folder){if(!Directory.Exists(folder))return;foreach(string file in Directory.GetFiles(folder,"*",SearchOption.AllDirectories))Writable(file);Directory.Delete(folder,true);}
    static void TryRemove(string folder){try{Remove(folder);}catch(Exception fault) when(fault is IOException or UnauthorizedAccessException){}}

    // After a successful start of the new version: remove the old Program folder and the download.
    internal static void CleanUpLater(){
        string previous=Path.Combine(PortableRoot,"Program.previous");
        if(!Directory.Exists(previous))return; // only right after an update
        Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_=>{
            foreach(string folder in new[]{previous,StagingRoot})try{Remove(folder);}catch(Exception fault) when(fault is IOException or UnauthorizedAccessException){Faults.Note("update cleanup",fault);}
        },TaskScheduler.Default);
    }
}
