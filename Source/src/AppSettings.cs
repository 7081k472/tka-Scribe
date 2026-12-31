using System.Text.Json;
namespace TkaScribe;
internal sealed class AppSettings
{
    public string Language {get;set;}="auto";
    public string Theme {get;set;}="system";
    // tka design system colour scheme: "classic" = A Orange/Blue (default), "ink" = B Black/Grey, "quiet" = C Teal/Amber.
    public string ColorScheme {get;set;}=AppTheme.DefaultScheme;
    // 0.14.0.0: "Normal" or "Compact" (less spacing, more room for the transcript; MainWindow.Density).
    public string Layout {get;set;}="Normal";
    // Window layout (0.15.5.2): "mosaic" (header and cards, default) or "sheet" (sidebar and one page), see MainWindow.Sheet.
    public string WindowLayout {get;set;}=MainWindow.Mosaic;
    // 0.14.0.0: when the text of screenshots pasted into "Additional information" is read: "AfterRecording" (default; after Stop, before
    // the final summary) or "WhileRecording" (at once).
 public string UiLanguage {get;set;}="English";
    // Written only into the settings file of a new copy: the first start takes the language of Windows (German, otherwise English) and the
    // compact spacing (design spec 1.9.0, 10.1 and 5.1); afterwards only the saved choice counts. A settings file without it is an existing one.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public bool FirstStart {get;set;}
    internal static Func<string> WindowsLanguage=()=>System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    internal AppSettings Begin(){FirstStart=false;Layout="Compact";UiLanguage=WindowsLanguage()=="de"?Localization.German:Localization.English;return this;}
 // 0.15.0.1 (user request 2026-12-12): the "Additional information" card starts folded; it opens again only if it was open when last used.
 public bool AddInfoOpen {get;set;}
    // 0.15.0.2: updates from GitHub Releases. UpdateRepository (owner/name) overrides Updates.DefaultRepository; the automatic check runs once a day.
    public string? UpdateRepository {get;set;}
    public bool CheckForUpdates {get;set;} // off by default since 0.15.4.1 (user decision 2026-12-29); a stored choice is kept
    public DateTimeOffset? LastUpdateCheck {get;set;}
 // Last place of the main window (physical pixels, without the summary column); restored at the next start when that monitor exists.
 public SavedWindow? Window {get;set;}
    public ModelOptions Recognition {get;set;}=new();
    public SummaryOptions Summary {get;set;}=new();
    // Output language and threads of the translation column (the column itself is closed at every start).
    public TranslationOptions Translation {get;set;}=new();
    public string[] GlossaryTerms {get;set;}=[];
    // 0.15.3.3 (user request 2026-12-25): the glossary can be switched off; its terms stay saved. Everything that uses the terms reads ActiveGlossary.
    public bool UseGlossary {get;set;}=true;
    internal string[] ActiveGlossary=>UseGlossary?GlossaryTerms??[]:[];
    public string? MicrophoneId {get;set;}
    public string? PlaybackId {get;set;}
    public bool SaveText {get;set;}=true;
    public bool SaveAudio {get;set;}=true;
    public int RecordingSegmentSeconds {get;set;}=1800;
    public bool StartWithWindows {get;set;}=false;
    public double FontSize {get;set;}=16;
    public bool MicrophoneFilter {get;set;}=false;
    // Level adjustment of the signal that goes to the recognizer (quiet microphones raised, loud sources lowered; saved audio is not changed).
    public bool LevelAdjustment {get;set;}=true;
    // Echo cancellation: what the loudspeakers play (the computer audio) is removed from the microphone before recognition, so it is not
    // transcribed twice. Works only while both sources record; the saved audio is not changed.
    public bool EchoCancellation {get;set;}=true;
    // 0.12.8.9 (user choice 2026-12-06, O3): a call app (Teams, Zoom, Webex, …) that starts using a microphone offers to start a recording; at the end of the call the app offers to stop it.
    public bool MeetingDetection {get;set;}=true;
    // 0.15.3.1: Windows does not go to sleep while a recording or "Transcribe files" runs (KeepAwake).
    public bool KeepAwake {get;set;}=true;
    // Names of known voices (voice-profiles.json) are suggested for new speakers when this is on (default since 2026-11-29). A suggestion is
    // only shown in light grey in the speaker names window; the transcript keeps "Speaker n" until the user confirms it.
    public bool SuggestSpeakerNames {get;set;}=true;
    // Dictation with global shortcuts (Dictation.cs).
    public DictationOptions Dictation {get;set;}=new();
    // "Transcribe files": where the results go (Transcripts, BesideOriginal or Chosen with FileChosenFolder); remembered for the next job.
    public string FileDestination {get;set;}=nameof(TkaScribe.FileDestination.Transcripts);
    public string? FileChosenFolder {get;set;}
    // Settings window: explanations under the options (off = compact, the default).
    public bool SettingsHelp {get;set;}=false;
 // Labels the speakers on the computer audio (Speaker 1, 2, …).
 public bool Speakers {get;set;}=true;
    // Main window view: "Simple" (start, sources, translation, transcript) or "Extended" (all functions). A new installation starts Simple; a settings file written
    // before this option existed keeps the full window (Load sets Extended), so nobody finds the window changed after an update.
    public string UiMode {get;set;}="Simple";
    public string DataFolder {get;set;}="Transcripts";
    public ScreenshotOptions Screenshots {get;set;}=new();
    public int DefaultsVersion {get;set;}=3;
    [System.Text.Json.Serialization.JsonIgnore] public string ArchiveFolder=>PortablePaths.Resolve(DataFolder);
    internal static string SettingsPath=>Path.Combine(PortablePaths.Root,"tka-Scribe.json");
    // Until 0.10.8 the app was called tka-Live2. Its settings file is read when tka-Scribe.json does not exist yet; the next
    // Save() writes tka-Scribe.json and the former file stays untouched (the release deploy moves it to Backups).
    internal const string FormerName="tka-Live2";
    internal static string FormerSettingsPath=>Path.Combine(PortablePaths.Root,FormerName+".json");
    static string LegacySettingsPath=>Path.Combine(PortablePaths.Root,"settings.json");
    static string FallbackPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"tka-Scribe","settings.json");
    static string FormerFallbackPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),FormerName,"settings.json");
    internal static string[] Candidates=>[SettingsPath,FormerSettingsPath,LegacySettingsPath,FallbackPath,FormerFallbackPath];
    public static AppSettings Load(IEnumerable<string>? candidates=null){
        foreach(string path in candidates??Candidates)try{
            string json=File.ReadAllText(path);var settings=JsonSerializer.Deserialize<AppSettings>(json)??new();
            // Settings written before 0.10 could only name the former defaults. Adopt the new
            // defaults once, and only when their weights are installed; every other choice stays.
            bool former,hasViewMode;int storedVersion=0;using(var document=JsonDocument.Parse(json)){hasViewMode=document.RootElement.TryGetProperty(nameof(UiMode),out _);former=!document.RootElement.TryGetProperty(nameof(DefaultsVersion),out var version);if(!former&&version.ValueKind==JsonValueKind.Number)storedVersion=version.GetInt32();}
            if(settings.FirstStart)settings.Begin();settings.Summary??=new();settings.Recognition??=new();if(!hasViewMode)settings.UiMode="Extended";
            if(former)AdoptDefaults(settings,ModelStore.Installed);
            settings.Screenshots??=new();
            // Defaults version 2 (0.10.0.3): the former 10-second screenshot default became 15 seconds. Other intervals are deliberate choices and stay.
            if(storedVersion<2&&settings.Screenshots.IntervalSeconds==10)settings.Screenshots.IntervalSeconds=15;
            // Defaults version 3 (0.11.0.0): name suggestions are on again; they no longer enter the transcript before they are confirmed.
            if(storedVersion<3)settings.SuggestSpeakerNames=true;
            settings.DefaultsVersion=3;settings.Screenshots.Normalize();settings.Dictation??=new();settings.Dictation.Normalize();
            settings.Normalize();settings.RecordingSegmentSeconds=RecordingOptions.Normalize(settings.RecordingSegmentSeconds);settings.Summary.Normalize();if(!Models.Known(settings.Recognition.SelectedModel))settings.Recognition.SelectedModel="parakeet-ultra";settings.Language="auto";settings.GlossaryTerms=Glossary.Parse(string.Join("\n",settings.GlossaryTerms??[]));
            // Migrate the former generated default only; existing recordings stay where they are.
            string priorDefault=Path.GetFullPath(Path.Combine(PortablePaths.Root,"..",FormerName,"data","Sessions"));
            if(!File.Exists(SettingsPath)&&!File.Exists(FormerSettingsPath)&&!File.Exists(LegacySettingsPath)&&(settings.DataFolder.Equals(Path.Combine(PortablePaths.Root,"data","Sessions"),StringComparison.OrdinalIgnoreCase)||settings.DataFolder.Equals(priorDefault,StringComparison.OrdinalIgnoreCase)))settings.DataFolder="Transcripts";
            return settings;
        }catch(Exception ex){
            // A missing file is the normal first start. A file that exists but cannot be used is kept as a copy so the next
            // Save() (which writes defaults) cannot silently destroy the user's settings.
            if(ex is not (FileNotFoundException or DirectoryNotFoundException)&&File.Exists(path))PreserveUnreadable(path);
        }
        var first=new AppSettings();if(candidates==null&&!Candidates.Any(File.Exists)){first.Begin();ProgramLanguage.Set(first.UiLanguage);}return first;
    }
    // Set when a settings file existed but could not be read; MainWindow shows it once in the status line.
    internal static string? LoadWarning {get;set;}
    internal static string? PreserveUnreadable(string path){
        try{
            string folder=Path.GetDirectoryName(Path.GetFullPath(path))!,name=Path.GetFileNameWithoutExtension(path),stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture);
            for(int attempt=0;attempt<100;attempt++){
                string copy=Path.Combine(folder,$"{name}.corrupt-{stamp}{(attempt==0?"":"-"+attempt)}.json");
                try{using var target=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None);using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);source.CopyTo(target);}
                catch(IOException) when(File.Exists(copy)&&attempt<99){continue;}
                LoadWarning=$"Settings file could not be read; a copy was kept as {Path.GetFileName(copy)} and defaults were loaded.";return copy;
            }
        }catch(Exception ex){LoadWarning="Settings file could not be read and no copy could be kept ("+ex.Message+"); defaults were loaded.";}
        return null;
    }
    internal static void AdoptDefaults(AppSettings settings,Func<string,bool> installed){
        if(settings.Recognition.SelectedModel=="parakeet"&&installed("parakeet-ultra"))settings.Recognition.SelectedModel="parakeet-ultra";
    }
    internal void Normalize(){
        Screenshots??=new();Screenshots.Normalize();Translation??=new();Translation.Normalize();
        if(!double.IsFinite(FontSize)||FontSize<10||FontSize>32)FontSize=16;
        if(Theme is not ("system" or "light" or "dark"))Theme="system";ColorScheme=AppTheme.Normalize(ColorScheme);if(Layout is not ("Normal" or "Compact"))Layout="Normal";if(Array.IndexOf(MainWindow.WindowLayouts,WindowLayout)<0)WindowLayout=MainWindow.Mosaic;UiLanguage=ProgramLanguage.Normalize(UiLanguage);ProgramLanguage.Set(UiLanguage);
        if(UiMode is not ("Simple" or "Extended"))UiMode="Simple";
        if(string.IsNullOrWhiteSpace(DataFolder))DataFolder="Transcripts";
        try{_ = PortablePaths.Resolve(DataFolder);}catch(ArgumentException){DataFolder="Transcripts";}catch(NotSupportedException){DataFolder="Transcripts";}
        Recognition??=new();Recognition.Normalize();TinyAsr.Use(Recognition.Tiny.Languages);
    }
    public void Save(){DataFolder=PortablePaths.Store(DataFolder);var options=new JsonSerializerOptions{WriteIndented=true,TypeInfoResolver=new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver{Modifiers={info=>{if(info.Type==typeof(AppSettings)){var prop=info.Properties.FirstOrDefault(p=>p.Name==nameof(GlossaryTerms));if(prop!=null)info.Properties.Remove(prop);}}}}};string json=JsonSerializer.Serialize(this,options);Write(SettingsPath,json);}
    static void Write(string path,string json){Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path+".tmp",json);File.Move(path+".tmp",path,true);}
}


