using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TkaScribe;
internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length>0)try{Console.OutputEncoding=new System.Text.UTF8Encoding(false);}catch(IOException){}
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
        if(args.Length>3 && args[0]=="--apply-update")return Updates.Apply(args); // 0.15.0.2: runs from the downloaded update, before any window or single-instance check
        // 0.15.1.3 design review: --i18n-audit <texts> <out> lists every given English text that stays (partly) English in German
        if(args.Length>2&&args[0]=="--i18n-audit"){Localization.Set(Localization.German);var lines=new List<string>();foreach(string text in File.ReadAllLines(args[1])){Localization.MissingParts.Clear();string de=Localization.T(text);if(de==text)lines.Add("WHOLE\t"+text);else if(Localization.MissingParts.Count>0)lines.Add("PART\t"+string.Join(" | ",Localization.MissingParts)+"\t"+text);}File.WriteAllLines(args[2],lines);return 0;}
        if(args.Length>2&&args[0]==CrashGuard.Argument)return CrashGuard.Run(args); // 0.15.3.1: waits beside a recording and starts the program again after a fault
        try{PortablePaths.SeedInstalledData();}catch(Exception fault) when(fault is IOException or UnauthorizedAccessException){Console.Error.WriteLine("Data folder not prepared: "+fault.Message);} // 0.15.1.1: installed under Program Files
        if(args.Length>0 && args[0]=="--recording-test")return RecordingTests.Run(args[1]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--recording-crash-child")return RecordingTests.CrashChild(args[1]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--worker") {Worker.Run(args[1],args[2],args.Length>3?int.Parse(args[3]):0,args.Length>4?args[4]:"auto",args.Length>5&&args[5]=="drafts",args.Length>6?JsonSerializer.Deserialize<ModelOptions>(args[6]):null);return Environment.ExitCode;}
        if(args.Length>1 && args[0]=="--transcribe-host")return TranscribeHost.Run(args[1..]);
        if(args.Length>1 && args[0]=="--tinyasr-test")return TinyAsrTests.Real(args.Skip(1).ToArray());
        if(args.Length>1 && args[0]=="--cohere-test")return CohereTests.Real(args[1],args.Length>2?args[2]:"cpu",args.Length>3?int.Parse(args[3]):4);
        if(args.Length>0 && args[0]=="--acceleration-probe")return Acceleration.RunProbe(args[1],args[2],int.Parse(args[3]),args.Length>4?int.Parse(args[4]):0,args.Length>5?args[5]:"GPU");
        if(args.Length>1 && args[0]=="--memory-test")return NativeMemory.Check(args[1],args.Length>2?args[2]:"cpu");
        if(args.Length>0 && args[0]=="--diagnose") {Console.WriteLine(JsonSerializer.Serialize(Diagnose(),new JsonSerializerOptions{WriteIndented=true}));return 0;}
        if(args.Length>0 && args[0]=="--whisper-repetition-test")return WhisperSpeechTests.Repetition(args[1],args[2],int.Parse(args[3]),int.Parse(args[4]));
        if(args.Length>0 && args[0]=="--whisper-speech-test")return WhisperSpeechTests.Run(args.Length>1?args[1]:null).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--whisper-translation-test")return WhisperTests.Inference(args[1],args[2],args.Length>3?args[3]:"whisper").GetAwaiter().GetResult();
        if(args.Length==1 && args[0]=="--lifetime-test-child"){Thread.Sleep(Timeout.Infinite);return 0;}
        if(args.Length>0 && args[0]=="--test"){AppClipboard.UsePrivate();return Tests.Run();}
        // Live check of the in-app downloader: fetches one catalog model into a separate folder (network required).
        if(args.Length>2 && args[0]=="--download-test"){Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",Path.GetFullPath(args[2]));var package=ModelStore.Get(args[1]);long resumedFrom=package.Files.Sum(f=>File.Exists(ModelStore.PathOf(f)+".partial")?new FileInfo(ModelStore.PathOf(f)+".partial").Length:0);var watch=Stopwatch.StartNew();try{ModelStore.Fetch(package,default).GetAwaiter().GetResult();}catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,test="live_model_download",model=package.Id,files=package.Files.Select(f=>f.Name).ToArray(),bytes=package.Bytes,resumedFromPartialBytes=resumedFrom,sha256Verified=true,installed=ModelStore.Installed(package.Id),seconds=Math.Round(watch.Elapsed.TotalSeconds,1)}));return ModelStore.Installed(package.Id)?0:1;}
        if(args.Length>0 && args[0]=="--ocr-test")return OcrTests.Run(args[1]);
        if(args.Length>2 && args[0]=="--speaker-test")return SpeakerTests.Voices(args[1],args[2]).GetAwaiter().GetResult();
        if(args.Length>2 && args[0]=="--file-test")return SpeakerTests.Files(args[1],args[2]).GetAwaiter().GetResult();
        if(args.Length>1 && args[0]=="--ocr-images")return OcrTests.Images(args.Skip(1));
        if(args.Length>0 && args[0]=="--screenshot-test")return SummaryTests.ScreenCapture(args[1]);
        if(args.Length>1 && args[0]=="--capture-cpu")return CaptureProbe.Run(int.Parse(args[1]));
        if(args.Length>0 && args[0]=="--video-test")return VideoTests.Run(args[1]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--prompt-test")return SummaryTests.PromptWhileLoading(args.Length>1?args[1]:"Qwen3.5-2B-Q4_K_M.gguf",args.Length>2?int.Parse(args[2]):1000).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--summary-test")return SummaryTests.Inference(args.Length>1?args[1]:"German",args.Length>4?args[2]:null,args.Length>4?args[3]:null,args.Length>4?args[4]:null).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--summary-context-test")return SummaryTests.Contexts().GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--summary-instructions-test")return SummaryTests.Instructions().GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--summary-load-test")return SummaryTests.Load(args[1],args[2],args[3]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--timing-test") return Tests.Timing(args[1],args[2]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--secondpass-test") return Tests.SecondPass(args[1],args[2]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--dual-test") return Tests.Dual(args[1],args[2],args[3]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--asr-test") return Tests.Asr(args[1]);
        if(args.Length>0 && args[0]=="--audio-probe") return Tests.Audio(args.Length>1?args[1]:null);
        if(args.Length>0 && args[0]=="--live-smoke") return Tests.Live(args[1]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--benchmark") return Benchmark.Run(args.Skip(1).ToArray()).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--media-test")return Tests.Media(args[1]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--draft-test")return Tests.Drafts(args[1],args[2]);
        if(args.Length>0 && args[0]=="--session-test")return Tests.Session(args[1],args[2],args[3],args.Length>4&&args[4]=="--filter").GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--filter-test")return Tests.FilterComparison(args[1],args[2]);
        if(args.Length>0 && args[0]=="--glossary-test")return Tests.Session(args[1],args[2],args[3],glossary:["fellow Americans","your country","tka-Scribe"]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--model-test")return Tests.Session(args[1],args[2],args[3],configuration:JsonSerializer.Deserialize<ModelOptions>(File.ReadAllText(args[4]))).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--translation-test")return TranslationTests.Real();
        if(args.Length>=3 && args[0]=="--echo-eval-real")return EchoTests.Real(args[1..]).GetAwaiter().GetResult();
        if(args.Length>=5 && args[0]=="--echo-eval-synthetic")return EchoTests.Synthetic(args[1..]).GetAwaiter().GetResult();
        if(args.Length>1 && args[0]=="--overlay-frame")return DictationTests.FrameCheck(args[1],args.Contains("keep"));
        if(args.Length>1 && args[0]=="--help-eval")return HelpTests.Eval(args[1..]);
        if(args.Length>0 && args[0]=="--quality-test"){QualityTests.Unit(args.Length>1?args[1]:null);return 0;}
        if(args.Length>1 && args[0]=="--dictation-eval")return DictationTests.Eval(args[1],args.Length>2?int.Parse(args[2]):-1);
        if(args.Length>0 && args[0]=="--echo-unit"){EchoTests.Unit();return 0;}
        if(args.Length>=4 && args[0]=="--isolator-eval")return IsolatorTests.Eval(args[1..]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--tray-test"){int code=0;MainWindow.ModeOverride="Extended";var app=new Application();var window=new MainWindow(desktopIntegration:true){ShowInTaskbar=false,ShowActivated=false,Opacity=0};window.Loaded+=async(_,_)=>{try{await window.CheckTray();}catch(Exception ex){Console.Error.WriteLine(ex);code=1;window.RequestQuit();}};app.Run(window);return code;}
        if(args.Length>0 && args[0]=="--startup-test"){int code=0;MainWindow.ModeOverride="Extended";var app=new Application();var window=new MainWindow(desktopIntegration:true);window.PrepareHiddenStart();window.Loaded+=async(_,_)=>{try{await window.CheckHiddenStart();}catch(Exception ex){Console.Error.WriteLine(ex);code=1;window.RequestQuit();}};app.Run(window);return code;}
        if(args.Length>0 && args[0]=="--closing-test"){int code=0;MainWindow.ModeOverride="Extended";var app=new Application();var window=new MainWindow(){ShowInTaskbar=false,ShowActivated=false,Opacity=0};window.Loaded+=async(_,_)=>{try{await window.CheckClosing();}catch(Exception ex){Console.Error.WriteLine(ex);code=1;window.ExitImmediately=()=>{};window.Close();}};app.Run(window);return code;}
        // --lag-report [session.jsonl]: how far recognition fell behind in a session (newest log by default); the text goes to the output
        // --restart-test <model.gguf> <speech.wav>: the recognizer is ended and frozen during a session and must continue (release validation, 0.12.8.9)
        if(args.Length>=3 && args[0]=="--restart-test")return RobustnessTests.Restart(args[1],args[2]).GetAwaiter().GetResult();
        if(args.Length>0 && args[0]=="--lag-report"){Console.Out.Write(LagReport.Run(args.Length>1?args[1]:null));Console.Out.Flush();return 0;}
        if(args.Length>0 && args[0]=="--ui-test")return UiTests.Run(args.Skip(1).ToArray());
        if(args.Length>0 && args[0]=="--ui-preview"){
            string? theme=args.Contains("--light")?"light":args.Contains("--dark")?"dark":null;MainWindow.ModeOverride=args.Contains("--simple")?"Simple":args.Contains("--extended")?"Extended":null;
            var app=new Application();var settings=AppSettings.Load();if(args.Contains("--german"))ProgramLanguage.LanguageOverride=Localization.German;else ProgramLanguage.LanguageOverride=Localization.English;ProgramLanguage.Set(null);AppTheme.Scheme=MainWindow.SchemeOverride=args.Contains("--classic")?"classic":args.Contains("--quiet")?"quiet":args.Contains("--ink")?"ink":settings.ColorScheme;if(Array.IndexOf(args,"--text-size") is var sizeAt&&sizeAt>=0&&sizeAt+1<args.Length&&double.TryParse(args[sizeAt+1],out double percent))TextSize.Forced=percent/100;if(args.Contains("--glossary"))settings.GlossaryTerms=["tka-Scribe","NeMo Speech","Project approval","Quality review"];
            MainWindow.WindowLayoutOverride=args.Contains("--sheet")?MainWindow.Sheet:MainWindow.Mosaic;
            if(args.Contains("--whisper"))settings.Recognition.SelectedModel="whisper";
            if(args.Contains("--parakeet"))settings.Recognition.SelectedModel="parakeet";
            Window window=Array.IndexOf(args,"--diagram") is var diagramAt&&diagramAt>=0&&diagramAt+1<args.Length?ManualDiagrams.Preview(args[diagramAt+1],theme??"light"):args.Contains("--mascot")?HelpTests.MascotSheet(theme??settings.Theme):args.Contains("--help-chat")?HelpTests.Preview(theme??settings.Theme,settings):args.Contains("--dictation")?DictationTests.Preview(theme??settings.Theme,settings,args.Contains("--menu"),args.Contains("--countdown")):args.Contains("--search")?MeetingSearchTests.Preview(theme??settings.Theme):args.Contains("--files")?new FileTranscriptionWindow(settings,theme??settings.Theme):args.Contains("--manual")?new ManualWindow(theme??settings.Theme,args.Contains("--embedded")):args.Contains("--update-window")?new UpdateWindow(theme??settings.Theme,Updates.Preview(),()=>false,_=>{}):args.Contains("--about")?new AboutWindow(theme??settings.Theme,settings):args.Contains("--languages")?new TinyLanguageWindow(theme??settings.Theme,["de","en","fr"]):args.Contains("--model-setup")?new ModelSetupWindow(theme??settings.Theme,ModelStore.All.Where(p=>p.Bundled).ToArray(),settings):args.Contains("--changelog")?new ChangelogWindow(theme??settings.Theme):args.Contains("--settings")?new SettingsWindow(settings,false,theme,args.Contains("--glossary"),simpleView:args.Contains("--simple")):new MainWindow(true,theme);window.ShowInTaskbar=false;window.ShowActivated=false;window.Opacity=0;
            // --tall renders the whole Settings content in one image, --tab <n> selects a Settings tab (documentation and design review only)
            if(window is SettingsWindow settingsPreview){if(Array.IndexOf(args,"--tab") is var tabAt&&tabAt>=0&&tabAt+1<args.Length&&int.TryParse(args[tabAt+1],out int tabNumber))settingsPreview.Loaded+=(_,_)=>settingsPreview.SelectTab(tabNumber);}
            window.Loaded+=async(_,_)=>{if(window is MeetingSearchWindow searchPreview)for(int i=0;i<60&&(i<8||searchPreview.Results.Count==0);i++)await Task.Delay(50);if(Array.IndexOf(args,"--width") is var widthAt&&widthAt>=0&&widthAt+1<args.Length&&double.TryParse(args[widthAt+1],out double previewWidth)){await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.Width=previewWidth;window.UpdateLayout();}if(window is MainWindow stateWindow){if(args.Contains("--update-available")){stateWindow.UpdateSource=_=>Task.FromResult<UpdateInfo?>(Updates.Preview());await stateWindow.CheckForUpdates(false);await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}if(Array.IndexOf(args,"--page") is var pageAt&&pageAt>=0&&pageAt+1<args.Length){stateWindow.AreaButton(args[pageAt+1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Task.Delay(400);await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}if(args.Contains("--helper")){stateWindow.OpenHelp();await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}int fontSize=0;if(Array.IndexOf(args,"--font") is var fontAt&&fontAt>=0&&fontAt+1<args.Length)int.TryParse(args[fontAt+1],out fontSize);stateWindow.PreviewState(fontSize,args.Contains("--recording"),args.Contains("--long"));if(Array.IndexOf(args,"--addinfo") is var infoAt&&infoAt>=0&&infoAt+1<args.Length){await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);stateWindow.PreviewAddInfo(args[infoAt+1]);}}if(args.Contains("--whisper")&&window is MainWindow translated)translated.PreviewWhisper();if(args.Contains("--translation")&&window is MainWindow translationPreview)await translationPreview.PreviewTranslation();if(args.Contains("--summary")&&window is MainWindow main){main.PreviewSummary(args.Contains("--summary-empty"));await Task.Delay(300);}if(args.Contains("--summary-menu")&&window is MainWindow summaryMenuPreview){summaryMenuPreview.PreviewSummaryMenu();await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}if(args.Contains("--model-menu")&&window is MainWindow menuPreview){menuPreview.RecognitionMenu.SetOpen(true);await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);}await window.Dispatcher.InvokeAsync(()=>{window.UpdateLayout();if(args.Contains("--finishing")&&window is MainWindow finishing)finishing.PreviewFinishing();if(args.Contains("--recording-options")&&window is SettingsWindow recordingPreview){recordingPreview.PreviewRecordingSettings();window.UpdateLayout();}if(args.Contains("--summary-options")&&window is SettingsWindow settingsPreview){settingsPreview.PreviewSummarySettings();window.UpdateLayout();}if(args.Contains("--models")&&window is SettingsWindow modelsPreview){modelsPreview.PreviewModels();window.UpdateLayout();}if(args.Contains("--screen-options")&&window is SettingsWindow screenPreview){screenPreview.PreviewScreenSettings();window.UpdateLayout();}Localization.ApplyTree(window);window.UpdateLayout();if(Array.IndexOf(args,"--missing") is var missAt&&missAt>=0&&missAt+1<args.Length)File.AppendAllLines(args[missAt+1],Localization.Missing.Concat(Localization.MissingParts.Select(p=>"part: "+p)));var root=(FrameworkElement)window.Content;if(args.Contains("--tall")&&window is SettingsWindow tallWindow&&tallWindow.CurrentTabContent() is {} tallContent)root=tallContent;var visual=new DrawingVisual();using(var drawing=visual.RenderOpen()){
                    drawing.DrawRectangle(new VisualBrush(root),null,new Rect(0,0,root.ActualWidth,root.ActualHeight));
                    if(args.Contains("--summary-menu")&&window is MainWindow summaryMenuWindow&&summaryMenuWindow.SummaryPicker.Menu.Child is FrameworkElement summaryCard){Localization.ApplyTree(summaryCard);summaryCard.UpdateLayout();var sp=summaryMenuWindow.SummaryPicker;var at=sp.TranslatePoint(new Point(0,sp.ActualHeight),root);at.Offset(sp.Menu.HorizontalOffset,sp.Menu.VerticalOffset);drawing.DrawRectangle(new VisualBrush(summaryCard),null,new Rect(at,new Size(summaryCard.ActualWidth,summaryCard.ActualHeight)));}
                    if(args.Contains("--model-menu")&&window is MainWindow menuWindow&&menuWindow.RecognitionMenu.Menu.Child is FrameworkElement menuCard){Localization.ApplyTree(menuCard);menuCard.UpdateLayout();var picker=menuWindow.RecognitionMenu;var at=picker.TranslatePoint(new Point(0,0),root);at.Offset(picker.Menu.HorizontalOffset,-menuCard.ActualHeight-picker.Menu.VerticalOffset); /* the chip sits in the status bar; its list opens upwards (0.12) */drawing.DrawRectangle(new VisualBrush(menuCard),null,new Rect(at,new Size(menuCard.ActualWidth,menuCard.ActualHeight)));}
                }var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*2),(int)Math.Ceiling(root.ActualHeight*2),192,192,PixelFormats.Pbgra32);bitmap.Render(visual);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var stream=File.Create(args[1]);png.Save(stream);window.Close();},System.Windows.Threading.DispatcherPriority.ApplicationIdle);};
            app.Run(window);return 0;
        }
        bool startup=args.Contains("--startup");using var instance=new DesktopInstance();int control=Array.IndexOf(args,"--control") is var at&&at>=0&&at+1<args.Length?args[at+1] switch{"start"=>1,"pause"=>2,"stop"=>3,"start-transcription"=>4,"start-screens"=>5,"start-summary"=>6,_=>0}:0;
        if(!instance.First){if(control!=0)instance.SendCommand(control);else if(!startup)instance.ShowExisting();return 0;}
        WindowsStartup.RepointAfterMove();var desktop=new Application();var main=new MainWindow(desktopIntegration:true);CrashReport.Install(desktop,main.WindowsSessionEnding);instance.Attach(main,()=>main.RestoreFromTray(),main.WindowsSessionCancelled,main.RemoteControl);desktop.SessionEnding+=(_,_)=>main.WindowsSessionEnding();
        if(args.Length>1&&args[0]==CrashGuard.ResumeArgument&&int.TryParse(args[1],out int sources))main.ResumeAfterCrash(sources,args.Length>2?args[2]:"");
        if(startup)main.PrepareHiddenStart();desktop.Run(main);return 0;
    }
    public static object Diagnose()
    {
        var cpu=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",null);
        var p=Process.GetCurrentProcess();
        return new {utc=DateTimeOffset.UtcNow,os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.OSArchitecture.ToString(),cpu,logicalProcessors=Environment.ProcessorCount,
            isAdmin=new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),timezone=TimeZoneInfo.Local.Id,
            availableMemoryBytes=GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,workingSetBytes=p.WorkingSet64,
            nativeVersion=Marshal.PtrToStringUTF8(N.nemo_speech_asr_version()),nativeCpuThreadsSupported=N.CpuThreadsSupported};
    }
}



