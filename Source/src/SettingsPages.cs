using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using static TkaScribe.SettingsUi;
namespace TkaScribe;
// The pages of the settings window that have their own rules (0.14.0.7: until then all of them were one method of SettingsWindow). Each page
// adds its controls to a panel, reads its settings from the controls and marks the defaults. Read and Check throw before anything is stored.
internal static class SettingsUi
{
    // tka 1.6.21: 14 = section title (semibold), 13 = label of an option (14, regular), 12 = secondary text.
    internal static TextBlock Label(string text,int size=14){var t=new TextBlock{Text=text,FontSize=size>=13?14:12,FontWeight=size>=14?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};AppTheme.Bind(t,TextBlock.ForegroundProperty,size>=13?"Ink":"Muted");return size>=14?Titles.Mark(t):t;}
    internal static ComboBox Choice(Panel panel,string caption,object[] values,int selected,bool enabled){panel.Children.Add(Label(caption,13));var choice=new ComboBox{FontFamily=AppTheme.UiFont,ItemsSource=values,SelectedIndex=Math.Max(0,selected),Height=32,Margin=new Thickness(0,0,0,8),IsEnabled=enabled};panel.Children.Add(choice);return choice;}
    internal static Button Defaults(Panel panel,string name,bool enabled,Action reset){var button=new Button{Content="Reset to defaults",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,4),IsEnabled=enabled,ToolTip="Restore only this model's parameters. Click Apply to save."};System.Windows.Automation.AutomationProperties.SetName(button,name+" · Reset to defaults");button.Click+=(_,_)=>reset();panel.Children.Add(button);return button;}
    internal static Border ParameterCard(UIElement child,Thickness margin){var card=new Border{Child=child,Padding=new Thickness(16),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Margin=margin};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");return card;}
    // Check boxes name their default.
    internal static void Default(CheckBox box,bool on){if(box.Content is string text&&!text.Contains("default"))box.Content=text+(on?" (default: on)":" (default: off)");}
}
// Settings › Models › Transcription: the model, its parameters, the processor and the memory reservation.
internal sealed class RecognitionSettings
{
    internal string[] ModelIds {get;}
    internal ComboBox ModelChoice {get;}
    // The chosen options; throws if they cannot be used (InvalidDataException).
    internal Func<ModelOptions> Read {get;}
    internal Action MarkDefaults {get;}
    internal RecognitionSettings(StackPanel general,AppSettings settings,bool active,bool simpleView){
        ComboBox Choice(Panel panel,string caption,object[] values,int selected)=>SettingsUi.Choice(panel,caption,values,selected,!active);
        Button Defaults(Panel panel,string name,Action reset)=>SettingsUi.Defaults(panel,name,!active,reset);
        var recognition=settings.Recognition??new();recognition.Nemotron??=new();recognition.Parakeet??=new();recognition.Whisper??=new();recognition.WhisperBase??=new(){WindowSeconds=4,EndpointSilenceMs=600};
        general.Children.Add(Label("Acceleration: Auto by default for all models; the Processor choice for transcription, summary and translation is set below. First use of Auto runs an offline synthetic speech check before recording starts; this may take a few minutes. The fastest verified CPU/GPU option is reused on this PC. Summary and translation run at lower priority.",12));
        general.Children.Add(Label("Transcription model"));string[] modelIds=ModelIds=["parakeet-ultra","nemotron","parakeet","whisper","whisper-base","whisper-large-v3","qwen3-asr","cohere-2","cohere-nano",TinyAsr.Id];
        var modelChoice=ModelChoice=new ComboBox{Name="RecognitionModelChoice",ItemsSource=modelIds.Select(id=>Models.Name(id)+(ModelStore.Installed(id)?"":" · not installed")).ToArray(),SelectedIndex=Math.Max(0,Array.IndexOf(modelIds,recognition.SelectedModel)),Height=32,Margin=new Thickness(0,0,0,8),IsEnabled=!active};general.Children.Add(modelChoice);
        var modelInfo=Label("",12);general.Children.Add(modelInfo);StackPanel nemoPanel=new(),paraPanel=new(),whisperPanel=new();var parameterBody=new StackPanel();var parameterHeading=Label("",14);AppTheme.Bind(parameterHeading,TextBlock.ForegroundProperty,"Ink");parameterHeading.FontWeight=FontWeights.SemiBold;parameterBody.Children.Add(parameterHeading);var parameterGrid=new Grid();parameterGrid.Children.Add(nemoPanel);parameterGrid.Children.Add(paraPanel);parameterGrid.Children.Add(whisperPanel);parameterBody.Children.Add(parameterGrid);general.Children.Add(ParameterCard(parameterBody,new Thickness(0,4,0,16)));
        var recognitionBackend=Choice(general,"Processor for transcription (CPU / GPU)",Compute.Backends.Cast<object>().ToArray(),Array.IndexOf(Compute.Backends,Compute.Backend(recognition.Backend)));recognitionBackend.Name="RecognitionBackend";general.Children.Add(Label("Applies to the selected transcription model. Auto (default) measures CPU and GPU once on this PC and keeps the faster one; CPU keeps the GPU free; GPU uses the graphics processor if it works and otherwise the CPU. TinyASR always runs on the CPU.",12));
        var schedulerNodes=Choice(general,"Memory reservation (calculation steps)",NativeMemory.Choices.Select(x=>(object)(x.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+" steps"+(x==NativeMemory.DefaultNodes?" (default)":x==NativeMemory.Choices[0]?" · least memory":x==NativeMemory.RuntimeNodes?" · most memory":""))).ToArray(),Math.Max(0,Array.IndexOf(NativeMemory.Choices,recognition.SchedulerNodes)));schedulerNodes.Name="SchedulerNodes";schedulerNodes.IsEnabled=!active;general.Children.Add(Label("Applies to Parakeet and Nemotron from the next recording or dictation. Fewer steps reserve less memory; the recognized text stays the same. Choose more steps only if the transcription model does not start.",12));
        int[] contexts=[0,1,3,6,13],endpoints=[400,800,1200,2000],windows=[2,4,6,8],lefts=[0,1,2];double[] rights=[0,.5,1];
        var context=Choice(nemoPanel,"Native right context / encoder step",contexts.Select(x=>(object)$"R={x} · {(x+1)*80} ms encoder step").ToArray(),Array.IndexOf(contexts,recognition.Nemotron.RightContextFrames));
        nemoPanel.Children.Add(Label("More right context lets the model hear further ahead; it may improve recognition but delays updates. These are encoder steps, not guaranteed display latency. Glossary hints are supported.",12));
        var endpoint=Choice(nemoPanel,"Silence before completing a paragraph",endpoints.Select(x=>(object)$"{x} ms").ToArray(),Array.IndexOf(endpoints,recognition.Nemotron.EndpointSilenceMs));
        nemoPanel.Children.Add(Label("A shorter silence threshold completes paragraphs sooner; a longer threshold keeps pauses within the same paragraph. Draft corrections can still follow.",12));
        var window=Choice(paraPanel,"Recognition window (updates within a paragraph)",windows.Select(x=>(object)$"{x} seconds").ToArray(),Array.IndexOf(windows,recognition.Parakeet.WindowSeconds));
        var left=Choice(paraPanel,"Previous audio context",lefts.Select(x=>(object)$"{x} seconds").ToArray(),Array.IndexOf(lefts,recognition.Parakeet.LeftContextSeconds));
        var right=Choice(paraPanel,"Future audio context",rights.Select(x=>(object)$"{x:0.0} seconds").ToArray(),Array.IndexOf(rights,recognition.Parakeet.RightContextSeconds));
        var secondPass=new CheckBox{Name="ParakeetSecondPass",Content="Second pass after each paragraph (default: off)",IsChecked=recognition.Parakeet.SecondPass,IsEnabled=!active,Margin=new Thickness(0,0,0,8),ToolTip="After a paragraph is complete it is transcribed once more in one piece; the better text replaces the live text. It needs a little more processor time and shows the final text a few seconds later."};paraPanel.Children.Add(secondPass);
        object[] accuracyNames=[RecognitionAccuracy.Fast,RecognitionAccuracy.Balanced,RecognitionAccuracy.Accurate,RecognitionAccuracy.Custom];int AccuracyIndex(ParakeetOptions o)=>Array.IndexOf(accuracyNames,RecognitionAccuracy.Level(o));
        var accuracy=Choice(paraPanel,"Transcription accuracy",accuracyNames,AccuracyIndex(recognition.Parakeet));accuracy.Name="RecognitionAccuracy";accuracy.ToolTip="Fast: short windows, early text. Balanced: the proven middle (default). Accurate: long window and a second pass. Custom: your own values below.";
        bool syncing=false;
        void ShowAccuracy(){syncing=true;accuracy.SelectedIndex=AccuracyIndex(new ParakeetOptions{WindowSeconds=windows[Math.Max(0,window.SelectedIndex)],LeftContextSeconds=lefts[Math.Max(0,left.SelectedIndex)],RightContextSeconds=rights[Math.Max(0,right.SelectedIndex)],SecondPass=secondPass.IsChecked==true});syncing=false;}
        accuracy.SelectionChanged+=(_,_)=>{if(syncing||accuracy.SelectedIndex<0||accuracy.SelectedIndex>=RecognitionAccuracy.Levels.Length)return;var preset=RecognitionAccuracy.Of(RecognitionAccuracy.Levels[accuracy.SelectedIndex]);syncing=true;window.SelectedIndex=Array.IndexOf(windows,preset.Window);left.SelectedIndex=Array.IndexOf(lefts,preset.Left);right.SelectedIndex=Array.IndexOf(rights,preset.Right);secondPass.IsChecked=preset.SecondPass;syncing=false;};
        window.SelectionChanged+=(_,_)=>{if(!syncing)ShowAccuracy();};left.SelectionChanged+=(_,_)=>{if(!syncing)ShowAccuracy();};right.SelectionChanged+=(_,_)=>{if(!syncing)ShowAccuracy();};secondPass.Click+=(_,_)=>ShowAccuracy();
        // the accuracy choice stands first in the Parakeet card and is offered from the extended view only (the settings of the simple view leave it out)
        var accuracyParts=paraPanel.Children.Cast<UIElement>().TakeLast(2).ToArray();foreach(var part in accuracyParts)paraPanel.Children.Remove(part);
        if(!simpleView){paraPanel.Children.Insert(0,accuracyParts[0]);paraPanel.Children.Insert(1,accuracyParts[1]);}else paraPanel.Children.Remove(secondPass);
        var paraInfo=Label("",12);paraPanel.Children.Add(paraInfo);
        Defaults(nemoPanel,"Nemotron",()=>{var value=new NemotronOptions();context.SelectedIndex=Array.IndexOf(contexts,value.RightContextFrames);endpoint.SelectedIndex=Array.IndexOf(endpoints,value.EndpointSilenceMs);});
        Defaults(paraPanel,"Parakeet",()=>{var value=new ParakeetOptions();window.SelectedIndex=Array.IndexOf(windows,value.WindowSeconds);left.SelectedIndex=Array.IndexOf(lefts,value.LeftContextSeconds);right.SelectedIndex=Array.IndexOf(rights,value.RightContextSeconds);secondPass.IsChecked=value.SecondPass;ShowAccuracy();});
        int[] whisperWindows=[4,6,8,10,15,20,30],whisperSilences=[600,1000,1600],whisperThreads=[0,2,4,6,8];
        var whisperWindow=Choice(whisperPanel,"Maximum speech window",whisperWindows.Select(x=>(object)$"{x} seconds").ToArray(),Array.IndexOf(whisperWindows,recognition.Whisper.WindowSeconds));
        whisperWindow.Name="WhisperWindow";
        var whisperSilence=Choice(whisperPanel,"Complete a speech chunk after silence",whisperSilences.Select(x=>(object)$"{x} ms").ToArray(),Array.IndexOf(whisperSilences,recognition.Whisper.EndpointSilenceMs));
        var whisperCpu=Choice(whisperPanel,"CPU threads",whisperThreads.Select(x=>(object)(x==0?"Automatic (measured on this PC)":x.ToString())).ToArray(),Array.IndexOf(whisperThreads,recognition.Whisper.CpuThreads));
        whisperPanel.Children.Add(Label("Automatically compares the bundled Vulkan GPU runtime with CPU processing on first use. Results are cached per PC, driver and model; failed acceleration falls back to CPU. Silero VAD checks for real speech before translation, reducing invented text during silence and noise. Repetitive or implausibly long decoder output is checked once more with beam search; unresolved failures are withheld. This can omit uncertain speech and cannot guarantee error-free recognition. Always translates detected speech into English, entirely offline. Waits for a pause (after at least 3 seconds) or the maximum window, then processes the chunk. Longer windows provide more audio context but delay output. Medium can be slower than real time, especially with both sources active; a local temporary disk queue retains pending audio instead of dropping it when the model falls behind. CPU threads share resources with Meeting Summary. No glossary hints or cross-source text context are applied.",12));
        var whisperValues=new Dictionary<string,WhisperOptions>{{"whisper",new(){WindowSeconds=recognition.Whisper.WindowSeconds,EndpointSilenceMs=recognition.Whisper.EndpointSilenceMs,CpuThreads=recognition.Whisper.CpuThreads}},{"whisper-base",new(){WindowSeconds=recognition.WhisperBase.WindowSeconds,EndpointSilenceMs=recognition.WhisperBase.EndpointSilenceMs,CpuThreads=recognition.WhisperBase.CpuThreads}},{"qwen3-asr",new(){WindowSeconds=recognition.QwenAsr.WindowSeconds,EndpointSilenceMs=recognition.QwenAsr.EndpointSilenceMs,CpuThreads=recognition.QwenAsr.CpuThreads}},{"whisper-large-v3",new(){WindowSeconds=recognition.WhisperLarge.WindowSeconds,EndpointSilenceMs=recognition.WhisperLarge.EndpointSilenceMs,CpuThreads=recognition.WhisperLarge.CpuThreads}},{"cohere-2",new(){WindowSeconds=recognition.Cohere.WindowSeconds,EndpointSilenceMs=recognition.Cohere.EndpointSilenceMs,CpuThreads=recognition.Cohere.CpuThreads}},{"cohere-nano",new(){WindowSeconds=recognition.CohereNano.WindowSeconds,EndpointSilenceMs=recognition.CohereNano.EndpointSilenceMs,CpuThreads=recognition.CohereNano.CpuThreads}},{TinyAsr.Id,new(){WindowSeconds=recognition.Tiny.WindowSeconds,EndpointSilenceMs=recognition.Tiny.EndpointSilenceMs,CpuThreads=recognition.Tiny.CpuThreads}}};string shownWhisper="whisper";
        void StoreWhisper(){whisperValues[shownWhisper]=new(){WindowSeconds=whisperWindows[Math.Max(0,whisperWindow.SelectedIndex)],EndpointSilenceMs=whisperSilences[Math.Max(0,whisperSilence.SelectedIndex)],CpuThreads=whisperThreads[Math.Max(0,whisperCpu.SelectedIndex)]};}
        Defaults(whisperPanel,"Whisper translation",()=>{var v=shownWhisper==TinyAsr.Id?new TinyAsrOptions():shownWhisper=="whisper-base"?new WhisperOptions{WindowSeconds=4,EndpointSilenceMs=600}:shownWhisper is "qwen3-asr" or "whisper-large-v3" or "cohere-2" or "cohere-nano"?new WhisperOptions{WindowSeconds=10,EndpointSilenceMs=1000}:new WhisperOptions();whisperWindow.SelectedIndex=Array.IndexOf(whisperWindows,v.WindowSeconds);whisperSilence.SelectedIndex=Array.IndexOf(whisperSilences,v.EndpointSilenceMs);whisperCpu.SelectedIndex=Array.IndexOf(whisperThreads,v.CpuThreads);});
        void ModelInfo(){string shownId=modelIds[Math.Max(0,modelChoice.SelectedIndex)];bool para=Models.IsParakeet(shownId),whisper=Models.IsChunked(shownId);if(whisper&&modelIds[modelChoice.SelectedIndex]!=shownWhisper){StoreWhisper();shownWhisper=modelIds[modelChoice.SelectedIndex];var selected=whisperValues[shownWhisper];whisperWindow.SelectedIndex=Array.IndexOf(whisperWindows,selected.WindowSeconds);whisperSilence.SelectedIndex=Array.IndexOf(whisperSilences,selected.EndpointSilenceMs);whisperCpu.SelectedIndex=Array.IndexOf(whisperThreads,selected.CpuThreads);whisperWindow.Items.Refresh();whisperSilence.Items.Refresh();}
        whisperPanel.Visibility=whisper?Visibility.Visible:Visibility.Collapsed;parameterHeading.Text=(Models.Name(modelIds[Math.Max(0,modelChoice.SelectedIndex)])+" settings");AppTheme.Section(parameterHeading);nemoPanel.Visibility=para||whisper?Visibility.Collapsed:Visibility.Visible;paraPanel.Visibility=para?Visibility.Visible:Visibility.Collapsed;modelInfo.Text=(whisper?shownWhisper==TinyAsr.Id?"TinyASR (INT4), 74 languages in small packages of about 30 to 40 MB; output stays in the original language. Only the packages of the languages you choose are downloaded, and a package is loaded into memory when its language is heard for the first time. With several languages the spoken one is detected again for every section. Runs on the CPU, chunk by chunk, with word times. Published accuracy is lower than that of the larger models.":shownWhisper=="qwen3-asr"?"Qwen3-ASR 1.7B Q8_0 with audio projector, 30 languages with automatic language detection; output stays in the original language. Runs in the llama.cpp runtime of the summary on the CPU or the GPU, chunk by chunk (no word times, so a chunk with several speakers is not split inside). Checked with the real weights on short German and English samples (about 3x faster than real time on the CPU); long meetings are not measured.":shownWhisper=="cohere-2"?"Cohere Transcribe 2 (2.1B, Q8_0), 14 languages with automatic language detection: English, German, French, Italian, Spanish, Portuguese, Greek, Dutch, Polish, Chinese, Japanese, Korean, Vietnamese and Arabic; output stays in the original language. Runs in transcribe.cpp on the CPU or GPU, chunk by chunk, with word times. Not for Russian or Ukrainian.":shownWhisper=="cohere-nano"?"Cohere Transcribe 2 Nano (450M, Q8_0), the small model of Cohere Transcribe 2 with the same 14 languages and automatic language detection; output stays in the original language. Runs in transcribe.cpp on the CPU or GPU, chunk by chunk, with word times; about a quarter of the size of Cohere 2, so it loads faster and needs less memory. Not for Russian or Ukrainian.":shownWhisper=="whisper-large-v3"?"Whisper Large v3 Q5_0 (official whisper.cpp conversion), 99 languages with automatic language detection; output stays in the original language. The largest and slowest model here: on the CPU usually slower than real time, a GPU (Vulkan) helps; pending audio waits in a temporary disk queue. Automatic CPU/GPU acceleration.":(shownWhisper=="whisper-base"?"Whisper Base Q5_1 (multilingual, faster; reduced accuracy). ":"Whisper Medium Q4_1 (Handy model variant). ")+"Automatic source language detection; output is ALWAYS an English translation. Automatic CPU/GPU acceleration; updates depend on hardware and window length.":para?"25 European languages, including English and German. Local window-based recognition; this runtime cannot stream Parakeet natively. Glossary hints are not applied.":"Multilingual native streaming recognition with automatic language detection.")+(shownId=="parakeet-ultra"?" Parakeet Ultra is Moondream's post-trained Parakeet v3 and shares these window settings with Parakeet TDT v3.":"")+(!ModelStore.Installed(shownId)?" Not installed: download it in the list above or from the Transcription chip in the status bar.":"");modelInfo.Text+="\n"+ModelCatalog.Get(modelIds[Math.Max(0,modelChoice.SelectedIndex)]).ExactName+" · "+ModelCatalog.Get(modelIds[Math.Max(0,modelChoice.SelectedIndex)]).GlossaryLabel;paraInfo.Text=$"Recognition updates arrive about every {windows[Math.Max(0,window.SelectedIndex)]} s within a growing paragraph. The first update needs {windows[Math.Max(0,window.SelectedIndex)]+rights[Math.Max(0,right.SelectedIndex)]:0.0} s of audio plus processing time. Shorter blocks update sooner but repeat context more often. More context may improve boundary recognition and increases CPU work. Overlap is excluded from copied/saved text. No manual language selection.";}
        modelChoice.SelectionChanged+=(_,_)=>ModelInfo();window.SelectionChanged+=(_,_)=>ModelInfo();right.SelectionChanged+=(_,_)=>ModelInfo();ModelInfo();
        MarkDefaults=()=>{
            var defaultParakeet=new ParakeetOptions();DefaultMark.Index(window,Array.IndexOf(windows,defaultParakeet.WindowSeconds));DefaultMark.Index(left,Array.IndexOf(lefts,defaultParakeet.LeftContextSeconds));DefaultMark.Index(right,Array.IndexOf(rights,defaultParakeet.RightContextSeconds));
            var defaultNemotron=new NemotronOptions();DefaultMark.Index(context,Array.IndexOf(contexts,defaultNemotron.RightContextFrames));DefaultMark.Index(endpoint,Array.IndexOf(endpoints,defaultNemotron.EndpointSilenceMs));
            DefaultMark.Index(accuracy,Array.IndexOf(accuracyNames,RecognitionAccuracy.Balanced));
            DefaultMark.Apply(modelChoice,x=>x?.ToString()?.StartsWith(Models.Name(new ModelOptions().SelectedModel))==true);
            DefaultMark.Index(recognitionBackend,Array.IndexOf(Compute.Backends,new ModelOptions().Backend));
            WhisperOptions WhisperDefaults()=>shownWhisper==TinyAsr.Id?new TinyAsrOptions():shownWhisper=="whisper-base"?new WhisperOptions{WindowSeconds=4,EndpointSilenceMs=600}:shownWhisper is "qwen3-asr" or "whisper-large-v3" or "cohere-2" or "cohere-nano"?new WhisperOptions{WindowSeconds=10,EndpointSilenceMs=1000}:new WhisperOptions();
            DefaultMark.Apply(whisperWindow,x=>x?.ToString()==$"{WhisperDefaults().WindowSeconds} seconds");DefaultMark.Apply(whisperSilence,x=>x?.ToString()==$"{WhisperDefaults().EndpointSilenceMs} ms");DefaultMark.Apply(whisperCpu,x=>x?.ToString()?.StartsWith("Automatic")==true);
        };
        Read=()=>{
            StoreWhisper();var selectedOptions=new ModelOptions{SelectedModel=modelIds[modelChoice.SelectedIndex],Nemotron=new(){RightContextFrames=contexts[context.SelectedIndex],EndpointSilenceMs=endpoints[endpoint.SelectedIndex]},Parakeet=new(){WindowSeconds=windows[window.SelectedIndex],LeftContextSeconds=lefts[left.SelectedIndex],RightContextSeconds=rights[right.SelectedIndex],SecondPass=secondPass.IsChecked==true},Whisper=whisperValues["whisper"],WhisperBase=whisperValues["whisper-base"],QwenAsr=whisperValues["qwen3-asr"],WhisperLarge=whisperValues["whisper-large-v3"],Cohere=whisperValues["cohere-2"],CohereNano=whisperValues["cohere-nano"],Tiny=new(){WindowSeconds=whisperValues[TinyAsr.Id].WindowSeconds,EndpointSilenceMs=whisperValues[TinyAsr.Id].EndpointSilenceMs,CpuThreads=whisperValues[TinyAsr.Id].CpuThreads,Languages=[..recognition.Tiny.Languages]},Backend=Compute.Backends[Math.Max(0,recognitionBackend.SelectedIndex)],SchedulerNodes=NativeMemory.Choices[Math.Max(0,schedulerNodes.SelectedIndex)]};
            selectedOptions.Validate();
            if(selectedOptions.SelectedModel!=settings.Recognition?.SelectedModel&&!ModelStore.Installed(selectedOptions.SelectedModel))throw new InvalidDataException(Models.Name(selectedOptions.SelectedModel)+" is not installed. Download it in Settings › Models first.");
            return selectedOptions;
        };
    }
}
// Settings › Screens: screen images, the video of them and the text read from them.
internal sealed class ScreenSettings
{
    internal Action Store {get;}
    internal Action MarkDefaults {get;}
    internal ScreenSettings(StackPanel general,AppSettings settings,bool active){
        ComboBox Choice(Panel panel,string caption,object[] values,int selected)=>SettingsUi.Choice(panel,caption,values,selected,!active);
        var screenHeading=Label("Screens");general.Children.Add(screenHeading);var shots=settings.Screenshots??new();shots.Normalize();
        general.Children.Add(Label("Switch on with the monitor symbols in the main window (one per display, at most four). While recording, every chosen display is saved as a full-resolution JPEG in a folder named like the transcript file. Unchanged displays are not saved again. Nothing leaves this PC.",12));
        var shotInterval=Choice(general,"Save a screen image of every display every",ScreenshotOptions.Intervals.Select(x=>(object)ScreenshotOptions.IntervalLabel(x)).ToArray(),Array.IndexOf(ScreenshotOptions.Intervals,shots.IntervalSeconds));shotInterval.Name="ScreenshotInterval";shotInterval.IsEnabled=true;
        var shotQuality=Choice(general,"JPEG quality",ScreenshotOptions.Qualities.Select(x=>(object)ScreenshotOptions.QualityLabel(x)).ToArray(),Array.IndexOf(ScreenshotOptions.Qualities,shots.JpegQuality));shotQuality.IsEnabled=true;
        var shotVideo=new CheckBox{Name="ScreenVideo",Content="Also save an H.265 video of the screen images when a recording ends",IsChecked=shots.Video,Margin=new Thickness(0,4,0,8),ToolTip="One MP4 per transcript part, named like the transcript, in the shared folder. All displays share one picture at full resolution. The screen image folder is kept; the video is much smaller. Needs the video encoder in Program/Video."};System.Windows.Automation.AutomationProperties.SetName(shotVideo,"Save H.265 video of the screen images");general.Children.Add(shotVideo);
        var deleteShots=new CheckBox{Name="DeleteScreenshots",Content="Delete the screen image folder after the video was created",IsChecked=shots.DeleteAfterVideo,Margin=new Thickness(0,0,0,8),ToolTip="Off by default. When a part's video exists and the text of its images has been read, the screen images of that part are deleted (the video and the screen text file stay). The video cannot be rebuilt from single images afterwards. Nothing is deleted if the video fails."};System.Windows.Automation.AutomationProperties.SetName(deleteShots,"Delete screen images after the video");general.Children.Add(deleteShots);
        var videoQuality=Choice(general,"Video quality (CRF, lower is sharper)",ScreenVideo.Qualities.Select(x=>(object)ScreenVideo.QualityLabel(x)).ToArray(),Array.IndexOf(ScreenVideo.Qualities,shots.VideoQuality));videoQuality.Name="VideoQuality";
        var shotOcr=new CheckBox{Name="ScreenOcr",Content="Read the text on the screen images (OCR) and save it as a text file",IsChecked=shots.Ocr,Margin=new Thickness(0,4,0,8),ToolTip="Local text recognition (PP-OCR, German and English among other Latin languages). The text goes to <transcript name>.screen-ocr.txt beside the transcript; only new lines per display are written."};System.Windows.Automation.AutomationProperties.SetName(shotOcr,"Read screen image text with OCR");general.Children.Add(shotOcr);
        var shotSummaryText=new CheckBox{Name="ScreenTextSummary",Content="Use the screen text in Meeting Summaries",IsChecked=shots.SummaryText,Margin=new Thickness(0,0,0,8),ToolTip="New screen text of each interval is added as supporting information (names, terms, figures, titles). It is never treated as speech."};System.Windows.Automation.AutomationProperties.SetName(shotSummaryText,"Use screen text in summaries");general.Children.Add(shotSummaryText);
        var shotSummary=Choice(general,"Screen text per summary interval (characters)",ScreenshotOptions.TextBudgets.Select(x=>(object)x.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)).ToArray(),Array.IndexOf(ScreenshotOptions.TextBudgets,shots.SummaryTextChars));shotSummary.Name="ScreenTextBudget";shotSummary.IsEnabled=true;
        general.Children.Add(Label("Reading screen images needs a Qwen3-VL summary model and runs on the CPU: each image can add a minute or more to a summary (about 100 seconds per Full-HD image on the development PC). Default: 1, the most recent image of the interval; more images are spread evenly across it; the others stay on disk for your own tools.",12));
        MarkDefaults=()=>{
            var defaultShots=new ScreenshotOptions();DefaultMark.Index(shotInterval,Array.IndexOf(ScreenshotOptions.Intervals,defaultShots.IntervalSeconds));DefaultMark.Index(shotQuality,Array.IndexOf(ScreenshotOptions.Qualities,defaultShots.JpegQuality));DefaultMark.Index(videoQuality,Array.IndexOf(ScreenVideo.Qualities,defaultShots.VideoQuality));DefaultMark.Index(shotSummary,Array.IndexOf(ScreenshotOptions.TextBudgets,defaultShots.SummaryTextChars));
            Default(shotVideo,defaultShots.Video);Default(deleteShots,defaultShots.DeleteAfterVideo);Default(shotOcr,defaultShots.Ocr);Default(shotSummaryText,defaultShots.SummaryText);
        };
        Store=()=>{
            settings.Screenshots??=new();
            settings.Screenshots.IntervalSeconds=ScreenshotOptions.Intervals[Math.Max(0,shotInterval.SelectedIndex)];
            settings.Screenshots.JpegQuality=ScreenshotOptions.Qualities[Math.Max(0,shotQuality.SelectedIndex)];
            settings.Screenshots.Ocr=shotOcr.IsChecked==true;
            settings.Screenshots.SummaryText=shotSummaryText.IsChecked==true;
            settings.Screenshots.SummaryTextChars=ScreenshotOptions.TextBudgets[Math.Max(0,shotSummary.SelectedIndex)];
            settings.Screenshots.Video=shotVideo.IsChecked==true;
            settings.Screenshots.DeleteAfterVideo=deleteShots.IsChecked==true&&shotVideo.IsChecked==true;
            settings.Screenshots.VideoQuality=ScreenVideo.Qualities[Math.Max(0,videoQuality.SelectedIndex)];
        };
    }
}
// Settings › Models › Summary and Settings › Meeting Summary: the summary model with its parameters, and how summaries are written.
internal sealed class SummarySettings
{
    internal Border Card {get;}
    internal ModelPackage[] Packages {get;}
    internal ComboBox ModelChoice {get;}
    // Throws if the chosen model is not installed.
    internal Action Check {get;}
    internal Action Store {get;}
    internal Action StoreInstructions {get;}
    internal Action MarkDefaults {get;}
    internal SummarySettings(StackPanel general,AppSettings settings,bool active,bool summaryBusy){
        ComboBox Choice(Panel panel,string caption,object[] values,int selected)=>SettingsUi.Choice(panel,caption,values,selected,!active);
        Button Defaults(Panel panel,string name,Action reset)=>SettingsUi.Defaults(panel,name,!active,reset);
        general.Children.Add(Label("Meeting Summary"));general.Children.Add(Label("Auto is off by default. Enable it beside the Summary button at any time; overdue content is processed from the beginning. Choose language and interval at the top of the left Summary pane. Rebuild all replaces earlier summary sections using the entire transcript so far.",12));
        var summaryOptions=settings.Summary;var summaryParameters=new StackPanel();summaryParameters.Children.Add(Label("Summary model"));var summaryPackages=Packages=ModelStore.Of(ModelStore.Summary).ToArray();var summaryModel=ModelChoice=Choice(summaryParameters,"Local summary model",summaryPackages.Select(x=>(object)(x.Title+(ModelStore.Installed(x.Id)?"":" · not installed"))).ToArray(),Array.FindIndex(summaryPackages,x=>x.Files[0].Name==summaryOptions.Model));summaryModel.Name="SummaryModelChoice";summaryParameters.Children.Add(Label("Three levels: fast, balanced (default, included) and high quality. Optional models are downloaded and removed in the list above. Text on the screen is read separately by the OCR engine.",12));summaryParameters.Children.Add(Label("Local CPU processing · Selectable context window. More CPU threads may compete with recognition; more internal-review tokens add processing time and may improve consistency.",12));
        int[] contextValues=[8192,16384,32768];var summaryContext=Choice(summaryParameters,"Context window",contextValues.Select(x=>(object)$"{x:N0} tokens").ToArray(),Array.IndexOf(contextValues,summaryOptions.ContextTokens));summaryParameters.Children.Add(Label("Larger context fits more transcript in each pass, but needs more RAM and may take longer. Default: 8,192 tokens. The ~4 GB memory target may be exceeded.",12));
        // Where the model runs, how much CPU it may use, and whether it thinks first (defaults: Auto, Medium, off).
        var summaryBackend=Choice(summaryParameters,"Processor (CPU / GPU)",Compute.Backends.Cast<object>().ToArray(),Array.IndexOf(Compute.Backends,summaryOptions.Backend));summaryBackend.Name="SummaryBackend";summaryParameters.Children.Add(Label("Auto (default) measures CPU and GPU once per model on this PC and uses the faster one. On the GPU as much of the model as fits goes into its memory and the rest stays on the CPU. GPU reports an error if there is none.",12));
        var summaryIntensity=Choice(summaryParameters,"Processing intensity (CPU share)",Compute.Levels.Select(x=>(object)(x+" · "+Compute.Threads(x)+" threads")).ToArray(),Array.IndexOf(Compute.Levels,summaryOptions.Intensity));summaryIntensity.Name="SummaryIntensity";summaryParameters.Children.Add(Label("How many CPU threads the model may use. Medium is the default; High finishes sooner but takes more processor time from recognition. Little effect when the GPU does the work.",12));
        var summaryThinking=new CheckBox{Name="SummaryThinking",Content="Thinking (the model reasons before it writes)",IsChecked=summaryOptions.Thinking,Margin=new Thickness(0,0,0,4),IsEnabled=!active};summaryParameters.Children.Add(summaryThinking);summaryParameters.Children.Add(Label("Off by default. Thinking can improve consistency but adds processing time to every summary.",12));
        Defaults(summaryParameters,"Summary model",()=>{var value=new SummaryOptions();summaryContext.SelectedIndex=Array.IndexOf(contextValues,value.ContextTokens);summaryBackend.SelectedIndex=Array.IndexOf(Compute.Backends,value.Backend);summaryIntensity.SelectedIndex=Array.IndexOf(Compute.Levels,value.Intensity);summaryThinking.IsChecked=value.Thinking;});
        general.Children.Add(Card=ParameterCard(summaryParameters,new Thickness(0,4,0,12)));
        var overall=new CheckBox{Content="Add an overall summary after Stop",IsChecked=summaryOptions.OverallOnStop,IsEnabled=!active,Margin=new Thickness(0,0,0,12),ToolTip="Off by default. Stop normally only completes the remaining interval."};general.Children.Add(overall);
        general.Children.Add(Label("Global summary writing instructions"));general.Children.Add(Label("Applies to upcoming summaries and optional overall summaries. Use Rebuild all to apply it to the entire meeting so far. Leave empty for plain, continuous prose without separate categories or highlighting.",12));
        var instructions=new TextBox{Text=summaryOptions.Instructions,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=125,MaxLength=4000,Padding=new Thickness(8),IsReadOnly=summaryBusy,Margin=new Thickness(0,0,0,8),ToolTip="Examples:\n• Use bullet points only.\n• Write prose only.\n• Show open questions only.\n• Use an informal tone.\n• Highlight unresolved misunderstandings.\nWriting instructions change the format, not the facts."};System.Windows.Automation.AutomationProperties.SetName(instructions,"Global summary writing instructions");general.Children.Add(instructions);
        var instructionsNote=Label(summaryBusy?"A summary is being generated. Reopen Settings afterward to edit these instructions.":"Examples: bullet points only · prose only · open questions only · informal tone · highlight unresolved misunderstandings",11);if(summaryBusy)instructionsNote.Tag="keep";general.Children.Add(instructionsNote);
        MarkDefaults=()=>{
            var defaultSummary=new SummaryOptions();DefaultMark.Index(summaryModel,Array.FindIndex(summaryPackages,x=>x.Files[0].Name==ModelStore.DefaultSummary));DefaultMark.Index(summaryContext,Array.IndexOf(contextValues,defaultSummary.ContextTokens));DefaultMark.Index(summaryBackend,Array.IndexOf(Compute.Backends,defaultSummary.Backend));DefaultMark.Index(summaryIntensity,Array.IndexOf(Compute.Levels,defaultSummary.Intensity));
            Default(summaryThinking,defaultSummary.Thinking);Default(overall,defaultSummary.OverallOnStop);
        };
        ModelPackage Chosen()=>summaryPackages[Math.Max(0,summaryModel.SelectedIndex)];
        Check=()=>{var chosenSummary=Chosen();if(chosenSummary.Files[0].Name!=settings.Summary.Model&&!ModelStore.Installed(chosenSummary.Id))throw new InvalidDataException(chosenSummary.Title+" is not installed. Download it in Settings › Models first.");};
        StoreInstructions=()=>{if(!summaryBusy)summaryOptions.Instructions=instructions.Text.Trim();};
        Store=()=>{
            summaryOptions.Model=Chosen().Files[0].Name;summaryOptions.ContextTokens=contextValues[summaryContext.SelectedIndex];
            summaryOptions.OverallOnStop=overall.IsChecked==true;
            summaryOptions.Backend=Compute.Backends[Math.Max(0,summaryBackend.SelectedIndex)];
            summaryOptions.Intensity=Compute.Levels[Math.Max(0,summaryIntensity.SelectedIndex)];
            summaryOptions.Thinking=summaryThinking.IsChecked==true;
        };
    }
}
// Settings › Models › Translation: where the translation model runs.
internal sealed class TranslationSettings
{
    internal Action Store {get;}
    internal Action MarkDefaults {get;}
    internal TranslationSettings(StackPanel general,AppSettings settings,bool active){
        ComboBox Choice(Panel panel,string caption,object[] values,int selected)=>SettingsUi.Choice(panel,caption,values,selected,!active);
        Button Defaults(Panel panel,string name,Action reset)=>SettingsUi.Defaults(panel,name,!active,reset);
        general.Children.Add(Label("Translation model"));var translationParameters=new StackPanel();settings.Translation??=new();settings.Translation.Normalize();
        translationParameters.Children.Add(Label("TranslateGemma 4B translates the transcript in the second column (translation button above the transcript). The output language is chosen there.",12));
        var translationBackend=Choice(translationParameters,"Processor (CPU / GPU)",Compute.Backends.Cast<object>().ToArray(),Array.IndexOf(Compute.Backends,settings.Translation.Backend));translationBackend.Name="TranslationBackend";translationParameters.Children.Add(Label("Auto (default) measures CPU and GPU once per model on this PC, uses the faster one and falls back to the CPU if the GPU does not start.",12));
        var translationIntensity=Choice(translationParameters,"Processing intensity (CPU share)",Compute.Levels.Select(x=>(object)(x+" · "+Compute.Threads(x)+" threads")).ToArray(),Array.IndexOf(Compute.Levels,settings.Translation.Intensity));translationIntensity.Name="TranslationIntensity";translationParameters.Children.Add(Label("How many CPU threads the model may use. Medium is the default.",12));
        Defaults(translationParameters,"Translation model",()=>{var value=new TranslationOptions();translationBackend.SelectedIndex=Array.IndexOf(Compute.Backends,value.Backend);translationIntensity.SelectedIndex=Array.IndexOf(Compute.Levels,value.Intensity);});
        general.Children.Add(ParameterCard(translationParameters,new Thickness(0,4,0,12)));
        MarkDefaults=()=>{
            var defaultTranslation=new TranslationOptions();DefaultMark.Index(translationBackend,Array.IndexOf(Compute.Backends,defaultTranslation.Backend));DefaultMark.Index(translationIntensity,Array.IndexOf(Compute.Levels,defaultTranslation.Intensity));
        };
        Store=()=>{settings.Translation.Backend=Compute.Backends[Math.Max(0,translationBackend.SelectedIndex)];settings.Translation.Intensity=Compute.Levels[Math.Max(0,translationIntensity.SelectedIndex)];};
    }
}
// One model list per tab of Settings › Models (0.12): the same cards as in the main window; "Use" chooses (saved with Apply), Download/Pause, Delete.
internal static class ModelList
{
    internal static void Add(SettingsWindow window,StackPanel page,int at,string kind,Func<string> chosen,Action<string>? choose,bool active,bool busy,Action showDisk){
        var list=new StackPanel{Name="ModelList_"+kind,Margin=new Thickness(0,0,0,14)};var refreshers=new List<Action>();
        // The same order as in the menus: the downloaded models, a line, then the rest (ModelCards.MenuOrder).
        var entries=new List<(string Id,Border Frame)>();
        string? orderKey=null;
        void Sort(){
            var (have,missing)=ModelCards.MenuOrder(entries.Select(e=>e.Id),id=>ModelStore.Installed(id)&&!ModelStore.Downloading(id),chosen());string key=string.Join(",",have)+"|"+string.Join(",",missing);
            if(key==orderKey)return;orderKey=key;list.Children.Clear();foreach(string id in have)list.Children.Add(entries.First(e=>e.Id==id).Frame);if(have.Length>0&&missing.Length>0)list.Children.Add(ModelCards.MenuLine());foreach(string id in missing)list.Children.Add(entries.First(e=>e.Id==id).Frame);
        }
        foreach(var package in ModelStore.Of(kind)){
            string id=package.Id,key=id.Replace('-','_').Replace('.','_');var card=new ModelCards.Card(ModelCards.Of(id),false);card.State.Name="State_"+key;
            var row=new DockPanel();var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);row.Children.Add(card.Root);
            var use=new Button{Name="Use_"+key,Content="Use",Margin=new Thickness(0,0,8,0)};var download=new Button{Name="Download_"+key,Content="Download",Margin=new Thickness(0,0,8,0)};var remove=new Button{Name="Delete_"+key,Content="Delete"};
            // 0.15.6.0: TinyASR downloads only what the chosen languages need; the choice is saved at once, like a download.
            Button? languages=null;if(id==TinyAsr.Id){languages=new Button{Name="Languages_"+key,Content="Languages …",Margin=new Thickness(0,0,8,0),IsEnabled=!active,ToolTip="Choose the languages spoken in your meetings. Only their packages are downloaded."};languages.Click+=(_,_)=>{if(window.ChooseLanguages()){foreach(var r in refreshers)r();Sort();showDisk();}};actions.Children.Add(languages);}
            foreach(var b in new[]{use,download,remove})actions.Children.Add(b);System.Windows.Automation.AutomationProperties.SetName(use,"Use "+package.Title);System.Windows.Automation.AutomationProperties.SetName(download,"Download "+package.Title);System.Windows.Automation.AutomationProperties.SetName(remove,"Delete "+package.Title);ToolTipService.SetShowOnDisabled(remove,true);
            var frame=new Border{Child=row,Padding=new Thickness(12,10,12,10),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,0,6)};
            void Refresh(){
                bool installed=ModelStore.Installed(id),loading=ModelStore.Downloading(id);var progress=ModelStore.Progress(id);bool selected=chosen()==id;
                card.Mark(selected,installed&&!loading);card.ShowState(installed&&!loading);
                AppTheme.Bind(frame,Border.BackgroundProperty,ModelCards.RowBackground(selected,installed&&!loading,"Card"));AppTheme.Bind(frame,Border.BorderBrushProperty,selected?"Accent":"Line");
                use.Visibility=choose!=null&&installed&&!loading&&!selected?Visibility.Visible:Visibility.Collapsed;use.IsEnabled=!active;
                download.Content=loading?"Pause":progress?.Error!=null?"Resume":"Download";download.Visibility=installed&&!loading?Visibility.Collapsed:Visibility.Visible;
                bool permanent=kind==ModelStore.Recognition&&package.Bundled;remove.Visibility=installed&&!loading&&!permanent?Visibility.Visible:Visibility.Collapsed;bool keep=kind==ModelStore.Recognition&&selected;remove.IsEnabled=!keep&&!busy; // as before: only the transcription model in use is protected
                remove.ToolTip=keep?"This model is in use. Choose another one first.":busy?"Finish the recording or summary first.":"Remove the weights from the models folder ("+package.Size+")";
            }
            use.Click+=(_,_)=>{choose?.Invoke(id);foreach(var r in refreshers)r();Sort();};
            download.Click+=(_,_)=>{if(ModelStore.Downloading(id))ModelStore.Cancel(id);else if(id==TinyAsr.Id&&ModelStore.Progress(id)==null)window.ChooseLanguages();else _=ModelStore.Download(id);Refresh();};
            remove.Click+=(_,_)=>{if(!window.ConfirmDelete("Delete "+package.Title+" ("+ModelStore.Get(id).Size+") from the models folder?\n\nYou can download it again later."))return;try{ModelStore.Delete(id);}catch(Exception ex){NoticeWindow.Show(window,ex.Message,"Models");}Refresh();Sort();showDisk();};
            refreshers.Add(Refresh);Refresh();entries.Add((id,frame));
        }
        Sort();Action changed=()=>window.Dispatcher.BeginInvoke(new Action(()=>{foreach(var r in refreshers)r();Sort();showDisk();}));ModelStore.Changed+=changed;window.Closed+=(_,_)=>ModelStore.Changed-=changed;
        page.Children.Insert(Math.Min(at,page.Children.Count),list);
    }
}
