using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
namespace TkaScribe;

// 0.15.0.2: updates from GitHub Releases and Cohere Transcribe 2 Nano. GitHub is replaced by a fake handler; nothing leaves the PC.
internal static class UpdateTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

    sealed class FakeGitHub(Func<HttpRequestMessage,HttpResponseMessage> answer):HttpMessageHandler{
        internal int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Requests++;return Task.FromResult(answer(request));}
    }
    internal static byte[] Package(string version,bool withDll=true){
        using var memory=new MemoryStream();
        using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true)){
            void Add(string name,string text){using var w=new StreamWriter(zip.CreateEntry(name).Open());w.Write(text);}
            // 0.15.1.0: the update is the downloadable Portable ZIP: Portable (with factory settings, glossary and model list) and Manual
            Add("Portable/Program/version.json","{\"version\":\""+version+"\"}");Add("Portable/Program/tka-Scribe.exe","new exe");if(withDll)Add("Portable/Program/tka-Scribe.dll","new dll");Add("Portable/Program/assets/a.txt","new asset");Add("Portable/tka-Scribe.exe","new launcher");
            Add("Portable/tka-Scribe.json","{factory}");Add("Portable/glossary.txt","");Add("Portable/models/manifest.json","{}");Add("Portable/Manual/index.html","new manual");
        }
        return memory.ToArray();
    }
    static readonly byte[] SetupBytes=Encoding.UTF8.GetBytes("new setup");
    static string Sha(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    internal static string Release(string version,byte[] zip,bool digest=true,string? shaFile=null)=>
        "{\"tag_name\":\"v"+version+"\",\"html_url\":\"https://github.com/o/r/releases/v"+version+"\",\"body\":\"- New thing\\n- Fixed thing\",\"assets\":["+
        "{\"name\":\"tka-Scribe-v"+version+"-Setup-x64.exe\",\"size\":300000000,\"browser_download_url\":\"https://example.invalid/setup.exe\",\"digest\":\"sha256:"+Sha(SetupBytes)+"\"},"+
        "{\"name\":\"tka-Scribe-v"+version+"-20270101-1200-CET-Update.zip\",\"size\":1,\"browser_download_url\":\"https://example.invalid/old-update.zip\",\"digest\":\"sha256:"+new string('2',64)+"\"},"+
        "{\"name\":\"tka-Scribe-v"+version+"-Portable-x64.zip\",\"size\":"+zip.Length+",\"browser_download_url\":\"https://example.invalid/portable.zip\""+(digest?",\"digest\":\"sha256:"+Sha(zip)+"\"":"")+"}"+
        (shaFile!=null?",{\"name\":\"tka-Scribe-v"+version+"-Portable-x64.zip.sha256\",\"size\":64,\"browser_download_url\":\"https://example.invalid/portable.zip.sha256\"}":"")+"]}";
    static HttpResponseMessage Ok(string text)=>new(HttpStatusCode.OK){Content=new StringContent(text,Encoding.UTF8)};
    static HttpResponseMessage Ok(byte[] data)=>new(HttpStatusCode.OK){Content=new ByteArrayContent(data)};

    internal static async Task Unit(){
        var factory=Updates.ClientFactory;var publisher=Updates.RequiredPublisher;
        // the fake packages below are unsigned; the signature rule has its own checks further down
        Updates.RequiredPublisher=()=>null;
        try{
            // Cohere Transcribe 2 Nano: a model of its own on the Cohere runtime, with pinned weights and its own parameters
            Check(Models.Known("cohere-nano")&&Models.IsCohere("cohere-nano")&&Models.IsChunked("cohere-nano")&&!Models.Translates("cohere-nano")&&ModelCatalog.Get("cohere-nano").Output=="Original language","Cohere Transcribe 2 Nano is a chunked model in the original language");
            var nano=ModelStore.Get("cohere-nano");
            Check(!nano.Bundled&&nano.License=="Apache-2.0"&&nano.Files[0].Name=="cohere-transcribe-2.0-nano-Q8_0.gguf"&&nano.Files[0].Bytes==527797280&&nano.Files[0].Sha256=="2afb16bce03e75f2c25aefc3dbc0eaba8734a98a6ddb3bba50147d6b6fcbcd89"&&nano.Files[0].Url.Contains("/resolve/e964315c3683c5c767418452ccce0819f455ac11/")&&Models.IdFor(Models.PathFor("cohere-nano"))=="cohere-nano"&&ModelCodes.Of("cohere-nano")=="CohereNano","Cohere Nano download is pinned (revision, size, SHA-256) and has its own file code");
            var options=new ModelOptions{SelectedModel="cohere-nano"};options.Validate();options.CohereNano.WindowSeconds=6;
            Check(ReferenceEquals(options.TranslationOptions,options.CohereNano)&&options.Cohere.WindowSeconds==10,"Cohere Nano keeps its own window and silence settings");
            var loaded=System.Text.Json.JsonSerializer.Deserialize<ModelOptions>("{\"SelectedModel\":\"cohere-nano\"}")!;loaded.Normalize();Check(loaded.CohereNano.WindowSeconds==10&&loaded.SelectedModel=="cohere-nano","Settings without Nano parameters get the defaults");

            // version comparison and update source
            Check(Updates.Newer("v0.15.0.3","0.15.0.2")&&Updates.Newer("0.16","0.15.9.9")&&!Updates.Newer("0.15.0.2","0.15.0.2")&&!Updates.Newer("0.15.0.1","0.15.0.2")&&!Updates.Newer("latest","0.1"),"Only a higher version number is an update");
            Check(Updates.Repository(new AppSettings())==Updates.DefaultRepository.Trim()&&Updates.Repository(new AppSettings{UpdateRepository=" owner/tka-Scribe/ "})=="owner/tka-Scribe"&&Updates.Repository(new AppSettings{UpdateRepository="https://evil/x?y"})==Updates.DefaultRepository.Trim(),"The update source is a plain owner/name; anything else is ignored");
            Check(!new AppSettings().CheckForUpdates&&System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"CheckForUpdates\":true}")!.CheckForUpdates,"0.15.4.1: the daily update check is off by default; a stored choice is kept");
            // the text of a GitHub release: only its changes, without table, links and Markdown characters
            string page="## Download\r\n\r\n| | |\r\n|---|---|\r\n| **[Installer](https://example.org/a.exe)** | Installs to C:\\\\Program Files |\r\n\r\nWindows 11 x64. Use **Check for updates**.\r\n\r\n## Changes\r\n\r\n- New: **Search** with `Ctrl+F`\r\n- Fix: [Notes](https://example.org) * 2\r\n";
            Check(Updates.WhatsNew(page)=="- New: Search with Ctrl+F\n- Fix: Notes * 2","0.15.4.1: the update window shows only the changes of a release, as plain lines: "+Updates.WhatsNew(page));
            Check(Updates.WhatsNew("Text with **bold**\n| a | b |\n- One")=="Text with bold\n- One"&&Updates.WhatsNew("")=="","A release text without the section is shown without Markdown characters");
            {var shown=ChangelogWindow.Format(Updates.WhatsNew(page)).Blocks.ToArray();Check(shown.Length==1&&shown[0] is System.Windows.Documents.List list&&list.ListItems.Count==2,"The changes are one bulleted list");}

            // release JSON: the Portable ZIP of exactly this version is chosen (not the installer or an older update package), with GitHub's checksum
            byte[] zip=Package("99.0.0.1");
            var info=Updates.Parse(Release("99.0.0.1",zip))!;
            Check(info.Version=="99.0.0.1"&&info.AssetName=="tka-Scribe-v99.0.0.1-Portable-x64.zip"&&info.Bytes==zip.Length&&info.Sha256==Sha(zip)&&info.Notes.Contains("New thing"),"The update package and its checksum are taken from the release");
            Check(Updates.Parse("{\"tag_name\":\"v99.0.0.1\",\"assets\":[{\"name\":\"tka-Scribe-v99.0.0.1-x.zip\",\"size\":1,\"browser_download_url\":\"u\"},{\"name\":\"tka-Scribe-v99.0.0.0-Portable-x64.zip\",\"size\":1,\"browser_download_url\":\"u\"}]}")==null,"A release without the Portable ZIP of its own version offers no update");

            // latest release through the GitHub API (fake): newer is offered, same or none is not, the request carries no personal data
            string? asked=null;string? agent=null;
            var github=new FakeGitHub(r=>{asked=(asked==null?"":asked+" ")+r.RequestUri!;agent=r.Headers.UserAgent.ToString();return r.RequestUri!.AbsolutePath.EndsWith("/releases/latest")?Ok(Release("99.0.0.1",zip)):Ok(zip);});
            Updates.ClientFactory=()=>new HttpClient(github,false);
            var latest=await Updates.Latest("owner/tka-Scribe",default);
            Check(latest?.Version=="99.0.0.1"&&asked=="https://api.github.com/repos/owner/tka-Scribe/releases/latest https://api.github.com/repos/owner/tka-Scribe/releases?per_page=50"&&agent=="tka-Scribe-update-check"&&latest!.Notes==info.Notes,"The check asks only for the releases of the repository; an unreadable list leaves the notes of the newest version ("+asked+")");
            // 0.15.4.2: skipped versions
            string One(string version,string body,string more="")=>"{\"tag_name\":\"v"+version+"\",\"body\":\""+body+"\""+more+"}";
            string all="["+One("99.0.0.1","ignored")+","+One("98.2.0.0","## Changes\\n\\n- **Middle**")+","+One("98.10.0.0","- Later")+","+One("98.0.0.0","- Draft",",\"draft\":true")+","+One("97.9.0.0","- Test",",\"prerelease\":true")+","+One("97.0.0.0","- Installed")+","+One("99.1.0.0","- Future")+",{\"tag_name\":\"nightly\"}]";
            string combined=Updates.Combine(all,info,"97.0.0.0");
            Check(combined=="v99.0.0.1\n\n"+info.Notes+"\n\nv98.10.0.0\n\n- Later\n\nv98.2.0.0\n\n- Middle","Every published version since the installed one is listed, newest first; drafts, tests and the installed one are not: "+combined);
            Check(ChangelogWindow.Format(combined).Blocks.OfType<System.Windows.Documents.Paragraph>().Count(p=>p.FontWeight==FontWeights.SemiBold)==3,"Each version is a heading of its own");
            Check(Updates.Combine(all,info,"98.10.0.0")==info.Notes,"With a single new version there is no heading");
            Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(_=>Ok(Release(BuildInfo.Version,zip))),false);Check(await Updates.Latest("o/r",default)==null,"The same version is not offered");
            Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(_=>new HttpResponseMessage(HttpStatusCode.NotFound)),false);Check(await Updates.Latest("o/r",default)==null,"No published release is no update");

            // download: checksum, version and contents are checked before anything is kept
            Updates.ClientFactory=()=>new HttpClient(github,false);
            string staged=await Updates.Prepare(info,null,default);
            Check(File.ReadAllText(Path.Combine(staged,"Program","tka-Scribe.dll"))=="new dll"&&File.Exists(Path.Combine(staged,"tka-Scribe.exe"))&&!Directory.GetFiles(Updates.StagingRoot,"*.zip").Any(),"A checked update is extracted and the download removed");
            async Task Refused(UpdateInfo candidate,byte[] served,string message){
                Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(r=>r.RequestUri!.AbsolutePath.EndsWith(".sha256")?Ok("0000"):Ok(served)),false);
                try{await Updates.Prepare(candidate,null,default);throw new Exception(message);}catch(InvalidDataException){}
                Check(!Directory.Exists(Path.Combine(Updates.StagingRoot,candidate.Version)),message+" (nothing is kept)");
            }
            await Refused(info,Package("99.0.0.1").Concat(new byte[]{1}).ToArray(),"A download that does not match its checksum is refused");
            await Refused(Updates.Parse(Release("99.0.0.2",zip,digest:false))!,zip,"An update without a published checksum is refused");
            byte[] other=Package("98.0.0.0");await Refused(Updates.Parse(Release("99.0.0.3",other))!,other,"A package that holds another version is refused");
            byte[] partial=Package("99.0.0.4",withDll:false);await Refused(Updates.Parse(Release("99.0.0.4",partial))!,partial,"An incomplete package is refused");
            byte[] viaFile=Package("99.0.0.5");var withFile=Updates.Parse(Release("99.0.0.5",viaFile,digest:false,shaFile:""))!;
            Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(r=>r.RequestUri!.AbsolutePath.EndsWith(".sha256")?Ok(Sha(viaFile)+"  update.zip\n"):Ok(viaFile)),false);
            string stagedFile=await Updates.Prepare(withFile,null,default);Check(File.Exists(Path.Combine(stagedFile,"Program","version.json")),"A <asset>.sha256 file is accepted as the checksum");

            // install: Program is swapped, diagnostics and everything outside Program stay, the old folder is kept for the cleanup
            Updates.ClientFactory=()=>new HttpClient(github,false);staged=await Updates.Prepare(info,null,default); // the refused tries above removed the staged copy of this version
            string portable=Path.Combine(Path.GetTempPath(),"tka-update-test-"+Guid.NewGuid());
            try{
                Directory.CreateDirectory(Path.Combine(portable,"Program","diagnostics"));Directory.CreateDirectory(Path.Combine(portable,"models"));
                File.WriteAllText(Path.Combine(portable,"Program","old.dll"),"old");File.WriteAllText(Path.Combine(portable,"Program","diagnostics","faults.log"),"log");
                File.WriteAllText(Path.Combine(portable,"tka-Scribe.json"),"{settings}");File.WriteAllText(Path.Combine(portable,"glossary.txt"),"terms");File.WriteAllText(Path.Combine(portable,"models","m.gguf"),"weights");File.WriteAllText(Path.Combine(portable,"tka-Scribe.exe"),"old launcher");Directory.CreateDirectory(Path.Combine(portable,"Manual"));File.WriteAllText(Path.Combine(portable,"Manual","index.html"),"old manual");File.WriteAllText(Path.Combine(portable,"Manual","stale.png"),"x");
                Updates.ApplyFiles(staged,portable);
                Check(File.ReadAllText(Path.Combine(portable,"Program","tka-Scribe.dll"))=="new dll"&&!File.Exists(Path.Combine(portable,"Program","old.dll"))&&File.ReadAllText(Path.Combine(portable,"Program","diagnostics","faults.log"))=="log","The Program folder is replaced; diagnostics move over");
                Check(File.ReadAllText(Path.Combine(portable,"tka-Scribe.json"))=="{settings}"&&File.ReadAllText(Path.Combine(portable,"glossary.txt"))=="terms"&&File.ReadAllText(Path.Combine(portable,"models","m.gguf"))=="weights"&&File.ReadAllText(Path.Combine(portable,"tka-Scribe.exe"))=="new launcher","Settings, glossary and models stay; the launcher is updated");
                Check(File.ReadAllText(Path.Combine(portable,"Manual","index.html"))=="new manual"&&!File.Exists(Path.Combine(portable,"Manual","stale.png")),"The manual in Portable\\Manual is replaced with the program");
                Check(File.ReadAllText(Path.Combine(portable,"Program.previous","old.dll"))=="old","The previous Program folder is kept until the new version runs");
                string broken=Path.Combine(Path.GetTempPath(),"tka-update-broken-"+Guid.NewGuid());Directory.CreateDirectory(broken);
                try{Updates.ApplyFiles(broken,portable);throw new Exception("A package without Program was installed");}catch(InvalidDataException){}finally{Directory.Delete(broken,true);}
                Check(File.ReadAllText(Path.Combine(portable,"Program","tka-Scribe.dll"))=="new dll","A broken package leaves the installed program as it is");
                // 0.15.3.1: the copy fails half way (a file is held, as by a virus scanner) and a file already copied is write-protected
                string half=Path.Combine(Path.GetTempPath(),"tka-update-half-"+Guid.NewGuid());Directory.CreateDirectory(Path.Combine(half,"Program"));
                try{
                    File.WriteAllText(Path.Combine(half,"Program","a.dll"),"newer");File.SetAttributes(Path.Combine(half,"Program","a.dll"),FileAttributes.ReadOnly);File.WriteAllText(Path.Combine(half,"Program","tka-Scribe.dll"),"newer");
                    using(new FileStream(Path.Combine(half,"Program","tka-Scribe.dll"),FileMode.Open,FileAccess.Read,FileShare.None))
                        try{Updates.ApplyFiles(half,portable);throw new Exception("An update that could not be copied was installed");}catch(IOException){}
                    Check(File.ReadAllText(Path.Combine(portable,"Program","tka-Scribe.dll"))=="new dll"&&File.Exists(Path.Combine(portable,"Program","diagnostics","faults.log"))&&!Directory.Exists(Path.Combine(portable,"Program.new")),"An update that fails while it is copied leaves the installed program untouched");
                    Updates.ApplyFiles(half,portable);
                    Check(File.ReadAllText(Path.Combine(portable,"Program","tka-Scribe.dll"))=="newer"&&(File.GetAttributes(Path.Combine(portable,"Program","a.dll"))&FileAttributes.ReadOnly)==0&&File.ReadAllText(Path.Combine(portable,"Program","diagnostics","faults.log"))=="log","The next try installs it; no file stays write-protected");
                }finally{File.SetAttributes(Path.Combine(half,"Program","a.dll"),FileAttributes.Normal);Directory.Delete(half,true);}
            }finally{try{Directory.Delete(portable,true);}catch(IOException){}}
            // 0.15.1.1: an installed copy (Program Files) downloads the checked Setup instead and runs it after the app has ended
            Check(info.SetupName=="tka-Scribe-v99.0.0.1-Setup-x64.exe"&&info.SetupUrl=="https://example.invalid/setup.exe"&&info.SetupSha256==Sha(SetupBytes),"The installer of the release and its checksum are known");
            Updates.InstalledMode=true;
            try{
                Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(r=>r.RequestUri!.AbsolutePath.EndsWith("setup.exe")?Ok(SetupBytes):Ok(zip)),false);
                string setup=await Updates.Prepare(info,null,default);
                Check(Path.GetFileName(setup)=="tka-Scribe-v99.0.0.1-Setup-x64.exe"&&File.ReadAllBytes(setup).SequenceEqual(SetupBytes),"An installed copy downloads the checked Setup");
                var helper=Updates.SetupHelper(setup,12345,Path.GetTempPath());
                Check(helper.FileName=="powershell.exe"&&helper.ArgumentList.Contains("/CURRENTUSER")&&helper.ArgumentList.Contains("12345")&&File.ReadAllText(Path.Combine(Path.GetDirectoryName(setup)!,"run-setup.ps1")).Contains("/SILENT"),"The Setup runs silently after the app has ended, then the app starts again");
                Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(_=>Ok(Encoding.UTF8.GetBytes("tampered"))),false);
                try{await Updates.Prepare(info,null,default);throw new Exception("A tampered Setup was accepted");}catch(InvalidDataException){}
                Check(!Directory.Exists(Path.Combine(Updates.StagingRoot,"99.0.0.1")),"A Setup that does not match its checksum is refused and removed");
                try{await Updates.Prepare(info with{SetupUrl=null},null,default);throw new Exception("A release without installer was accepted");}catch(InvalidDataException){}
                // spec 1.3: a signed program refuses an unsigned Setup, even with a matching checksum
                Updates.RequiredPublisher=()=>"SignPath Foundation";
                Updates.ClientFactory=()=>new HttpClient(new FakeGitHub(r=>r.RequestUri!.AbsolutePath.EndsWith("setup.exe")?Ok(SetupBytes):Ok(zip)),false);
                try{await Updates.Prepare(info,null,default);throw new Exception("An unsigned Setup was accepted by a signed program");}catch(InvalidDataException){}
                Check(!Directory.Exists(Path.Combine(Updates.StagingRoot,"99.0.0.1")),"An unsigned Setup is removed");
            }finally{Updates.InstalledMode=false;Updates.RequiredPublisher=()=>null;}
            // spec 1.3: code signature of the update. Signed program: only files signed by the same publisher; unsigned program: checksum only.
            Updates.RequiredPublisher=()=>"SignPath Foundation";
            Updates.ClientFactory=()=>new HttpClient(github,false);
            try{await Updates.Prepare(info,null,default);throw new Exception("An unsigned update was accepted by a signed program");}catch(InvalidDataException){}
            Check(!Directory.Exists(Path.Combine(Updates.StagingRoot,"99.0.0.1")),"An unsigned update is refused by a signed program and nothing is kept");
            Updates.RequiredPublisher=()=>null;
            Check(Directory.Exists(await Updates.Prepare(info,null,default)),"An unsigned program accepts the update on its checksum alone");
            string unsigned=Path.Combine(Path.GetTempPath(),"tka-unsigned-"+Guid.NewGuid()+".dll");File.WriteAllText(unsigned,"MZ not signed");
            try{Check(Updates.Signer(unsigned)==null,"An unsigned file has no publisher");}finally{File.Delete(unsigned);}
            Check(Updates.Signer(typeof(object).Assembly.Location)==".NET","A validly signed file names its publisher (the .NET runtime, signed by Microsoft as \".NET\")");
            // installed data folder: factory files are added, the user's own files are kept, model descriptions follow the program
            string program=Path.Combine(Path.GetTempPath(),"tka-seed-program-"+Guid.NewGuid()),data=Path.Combine(Path.GetTempPath(),"tka-seed-data-"+Guid.NewGuid());
            try{
                Directory.CreateDirectory(Path.Combine(program,"models"));Directory.CreateDirectory(Path.Combine(data,"models"));
                File.WriteAllText(Path.Combine(program,"tka-Scribe.json"),"{factory}");File.WriteAllText(Path.Combine(program,"glossary.txt"),"");
                File.WriteAllText(Path.Combine(program,"models","a.manifest.json"),"{new}");File.WriteAllText(Path.Combine(program,"models","vad.bin"),"vad");
                File.WriteAllText(Path.Combine(data,"tka-Scribe.json"),"{mine}");File.WriteAllText(Path.Combine(data,"models","a.manifest.json"),"{old}");File.WriteAllText(Path.Combine(data,"models","w.gguf"),"weights");
                PortablePaths.Seed(program,data);
                Check(File.ReadAllText(Path.Combine(data,"tka-Scribe.json"))=="{mine}"&&File.Exists(Path.Combine(data,"glossary.txt"))&&File.ReadAllText(Path.Combine(data,"models","a.manifest.json"))=="{new}"&&File.ReadAllText(Path.Combine(data,"models","vad.bin"))=="vad"&&File.ReadAllText(Path.Combine(data,"models","w.gguf"))=="weights"&&Directory.Exists(Path.Combine(data,"Transcripts")),"Installed: settings and models of the user stay, factory files and model descriptions are added");
            }finally{foreach(string d in new[]{program,data})try{Directory.Delete(d,true);}catch(IOException){}}
            foreach(string v in new[]{"99.0.0.1","99.0.0.5"})try{Directory.Delete(Path.Combine(Updates.StagingRoot,v),true);}catch(IOException){}
        }finally{Updates.ClientFactory=factory;Updates.InstalledMode=PortablePaths.Installed;Updates.RequiredPublisher=publisher;}
        Console.WriteLine("PASS: Cohere Transcribe 2 Nano option; updates: version check, GitHub release and checksum, code signature (signed program: same publisher only), refused downloads, Program swap keeps settings, models and diagnostics");
    }

    // UI: the update button beside the version, its states and the update window.
    internal static async Task CheckUi(MainWindow window){
        async Task Idle()=>await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        await Idle();
        var button=window.UpdateButton;var version=(Button)LogicalTreeHelper.FindLogicalNode(window,"VersionChangelog");
        Check(button.IsVisible&&button.Cursor==Cursors.Hand&&((TextBlock)button.Content).Text=="Check for updates"&&button.Parent is StackPanel row&&row.Children.IndexOf(button)==row.Children.IndexOf(version)-1,"\"Check for updates\" stands right before the version, with the hand cursor");
        double gap=version.TranslatePoint(new Point(0,0),window).X-button.TranslatePoint(new Point(button.ActualWidth,0),window).X;
        Check(Math.Abs(button.TranslatePoint(new Point(0,button.ActualHeight),window).Y-version.TranslatePoint(new Point(0,version.ActualHeight),window).Y)<1&&gap>=0&&gap<2,"Update button and version share one line");
        window.UpdateSource=_=>Task.FromResult<UpdateInfo?>(null);await window.CheckForUpdates(true);await Idle();
        Check(((TextBlock)button.Content).Text=="Check for updates"&&!(bool)button.Tag&&window.StatusText.Contains("up to date"),$"No newer release: the status says so ({((TextBlock)button.Content).Text} / {button.Tag} / {window.StatusText})");
        window.UpdateSource=_=>throw new HttpRequestException("offline");await window.CheckForUpdates(true);await Idle();
        Check(((TextBlock)button.Content).Text=="Check for updates"&&window.StatusText.Contains("did not work"),"A failed check says so and does not block anything");
        var info=Updates.Parse(Release("99.0.0.1",Package("99.0.0.1")))!;
        window.UpdateSource=_=>Task.FromResult<UpdateInfo?>(info);await window.CheckForUpdates(false);await Idle();
        Check(((TextBlock)button.Content).Text=="Update v99.0.0.1 available"&&(bool)button.Tag&&button.Foreground is System.Windows.Media.SolidColorBrush f&&f.Color==((System.Windows.Media.SolidColorBrush)window.FindResource("AccentLabel")).Color,"A newer release is shown highlighted beside the version");
        UpdateWindow? shown=null;window.UpdateWindowShown=w=>shown=w;
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Idle();
        Check(shown!=null,"A click on the available update opens the update window");
        shown!.Opacity=0;shown.ShowInTaskbar=false;shown.ShowActivated=false;shown.Show();await Idle();
        Check(shown.InstallButton.IsEnabled&&(string)shown.InstallButton.Content=="Download and install"&&shown.Title.Contains("Update"),"The update window offers Download and install");
        shown.Close();
        // 0.15.0.3: without models (the GitHub package) the first start offers the included ones; with them nothing is shown.
        string? before=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT");string empty=Path.Combine(Path.GetTempPath(),"tka-nomodels-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(empty);
        ModelSetupWindow? setup=null;window.ModelSetupShown=w=>setup=w;
        try{
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",empty);window.OfferModelSetup();
            Check(setup!=null&&ModelSetupWindow.Missing().Select(p=>p.Id).SequenceEqual(ModelStore.All.Where(p=>p.Bundled).Select(p=>p.Id)),"Without models the first start offers every included model");
            setup!.Opacity=0;setup.ShowInTaskbar=false;setup.ShowActivated=false;setup.Show();await Idle();
            Check(setup.DownloadButton.IsEnabled&&(string)setup.DownloadButton.Content=="Download now"&&setup.StateText.Contains("Settings"),"The model window offers Download now and names Settings › Models");
            // 0.15.5.2: Parakeet Ultra or TinyASR for the transcription
            Check(setup.Choices.Count==2&&setup.Transcription=="parakeet-ultra"&&setup.Wanted.Contains("parakeet-ultra")&&!setup.Wanted.Contains(TinyAsr.Id),"The first start offers two transcription models, Parakeet Ultra chosen");
            setup.Choices[TinyAsr.Id].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Check(setup.Transcription==TinyAsr.Id&&setup.Wanted.Contains(TinyAsr.Id)&&!setup.Wanted.Contains("parakeet-ultra")&&setup.Wanted.Count==ModelStore.All.Count(p=>p.Bundled),"With TinyASR chosen Parakeet Ultra is not downloaded");
            setup.Close();setup=null;
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",before);
            if(ModelSetupWindow.Missing().Length==0){window.OfferModelSetup();Check(setup==null,"With the models present nothing is offered");}
        }finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",before);window.ModelSetupShown=null;Directory.Delete(empty,true);}
        Console.WriteLine("PASS: first start without models offers the included ones");
        Console.WriteLine("PASS: update check beside the version (hand cursor, up to date, update available highlighted, update window, failed check)");
    }
}
