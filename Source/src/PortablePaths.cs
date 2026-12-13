namespace TkaScribe;
// Where the program and the user's data live.
// Portable (ZIP): everything beside tka-Scribe.exe; Root and ProgramRoot are the same folder.
// Installed (0.15.1.1, user decision 2026-12-13, tka Build & Release Spec): Setup installs to C:\Program Files\tka-Scribe (write-protected)
// and puts the marker file tka-Scribe.installed there. Program, manual, runtimes and the factory files stay in ProgramRoot; settings,
// glossary, recordings, voice profiles, models and diagnostics live in %LOCALAPPDATA%\tka-Scribe (Root). SeedInstalledData copies the
// factory files there on start.
internal static class PortablePaths
{
    internal const string InstalledMarker="tka-Scribe.installed";
    public static string ProgramRoot {get;}=new[]{"Program","Programm"}.Contains(Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)),StringComparer.OrdinalIgnoreCase)
        ? Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!.FullName : AppContext.BaseDirectory;
    public static bool Installed {get;}=File.Exists(Path.Combine(ProgramRoot,InstalledMarker));
    // LIVE_TRANSCRIPT_DATA_ROOT lets tests run the installed layout in a scratch folder
    public static string Root {get;}=Installed?Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DATA_ROOT") is {Length:>0} given?Path.GetFullPath(given):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"tka-Scribe"):ProgramRoot;
    public static string Diagnostics=>Installed?Path.Combine(Root,"diagnostics"):Path.Combine(AppContext.BaseDirectory,"diagnostics");
    public static string Resolve(string path)=>Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(Root,path));
    public static string Store(string path)=>Path.GetRelativePath(Root,Resolve(path));
    public static string Model=>Path.Combine(Root,"models","nemotron-3.5-asr-streaming-0.6b.q8_0.gguf");

    // Installed mode: factory settings, empty glossary and the model descriptions (plus the small bundled models) of this version are
    // copied into the data folder. Existing settings and glossary are never replaced; model descriptions follow the program version;
    // downloaded model weights are never touched.
    internal static void SeedInstalledData(){if(Installed)Seed(ProgramRoot,Root);}
    internal static void Seed(string program,string data){
        Directory.CreateDirectory(data);
        foreach(string name in new[]{"tka-Scribe.json","glossary.txt"}){string from=Path.Combine(program,name),to=Path.Combine(data,name);if(File.Exists(from)&&!File.Exists(to))File.Copy(from,to);}
        Directory.CreateDirectory(Path.Combine(data,"Transcripts"));
        string models=Path.Combine(program,"models");if(!Directory.Exists(models))return;
        string target=Path.Combine(data,"models");Directory.CreateDirectory(target);
        foreach(string file in Directory.GetFiles(models)){
            string to=Path.Combine(target,Path.GetFileName(file));var info=new FileInfo(file);
            bool description=info.Extension is ".json" or ".md" or ".txt";
            if(!File.Exists(to)||description&&new FileInfo(to).Length!=info.Length||description&&!File.ReadAllBytes(to).AsSpan().SequenceEqual(File.ReadAllBytes(file)))File.Copy(file,to,true);
        }
    }
}
