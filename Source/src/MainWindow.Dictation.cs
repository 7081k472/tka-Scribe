using System.Windows;
namespace TkaScribe;
// Dictation with global shortcuts (DictationController) and its history window. Since 0.11.3 a dictation also works while a recording runs:
// it loads a second recognition engine, and the recording takes silence from the microphone while the dictation records (variant A, user
// decision 2026-12-02); a recording note marks that span. A recording cannot start while a dictation runs.
internal sealed partial class MainWindow
{
    DictationController? dictation;DictationHistoryWindow? historyWindow;
    internal DictationController? Dictation=>dictation;
    internal bool DictationActive=>dictation?.Active??false;
    void SetUpDictation(){
        if(dictation!=null)return;
        try{dictation=new DictationController(settings,()=>ending||fileJob,SetStatus,Dispatcher){MeetingRunning=()=>engine!=null};dictation.ActiveChanged+=on=>Dispatcher.InvokeAsync(()=>ShowDictationIcon(on));dictation.MicrophoneInUse+=on=>Dispatcher.InvokeAsync(()=>DictationMicrophone(on));dictation.Apply();}
        catch(Exception ex){SetStatus("Dictation is unavailable: "+ex.Message);}
        Closed+=async(_,_)=>{var d=dictation;dictation=null;meetingDetector?.Dispose();meetingDetector=null;MeetingPrompt.Close();if(d!=null)try{await d.DisposeAsync();}catch(Exception fault){Faults.Note("closing dictation",fault);}};
        ApplyMeetingDetection();
    }
    // While a dictation runs the program icon (window, taskbar, tray) is shown completely in the focus colour of the scheme, with the orange
    // recording dot at the lower right (0.12.9.18).
    internal bool DictationIconShown {get;private set;}
    internal void ShowDictationIcon(bool on){
        DictationIconShown=on;
        try{
            if(on){var logo=Iconography.Logo(AppTheme.Scheme,dictating:true,dark:AppTheme.TaskbarDark);Icon=WithDot(Iconography.Bitmap(logo,256));tray?.ShowDictation(WithDot(Iconography.Bitmap(logo,32)));}
            else{Icon=capturing?RecordingIcon():SchemeIcon();tray?.ShowDictation(null);}
        }catch(Exception fault){Faults.Note("dictation icon",fault);}
    }
    // The microphone of a running recording is muted while a dictation records from it; afterwards a note says so in the transcript.
    DateTimeOffset? dictationMutedSince;
    internal void DictationMicrophone(bool on){
        var running=engine;
        if(on){if(running==null||mic.IsChecked!=true)return;running.MuteMicrophone=true;dictationMutedSince=DateTimeOffset.UtcNow;SetStatus("Dictation · the microphone of the recording is paused meanwhile");return;}
        if(running!=null)running.MuteMicrophone=false;if(dictationMutedSince is not {} from)return;dictationMutedSince=null;
        var to=DateTimeOffset.UtcNow;var epoch=epochs.GetValueOrDefault(pauseSession,currentStart);
        Apply(new TranscriptEvent(1,pauseSession,NoteStream,++noteId,1,"final",Math.Max(0,(from-epoch).TotalMilliseconds),Math.Max(0,(to-epoch).TotalMilliseconds),$"Recording note · dictation, not part of the meeting: microphone paused {from.ToLocalTime():HH:mm:ss}–{to.ToLocalTime():HH:mm:ss}. The computer audio was recorded on.",timestampQuality:"model"));
    }
    // Settings › Apply: the shortcuts may have changed.
    void DictationSettingsChanged(){try{dictation?.Apply();}catch(Exception ex){SetStatus("Dictation: "+ex.Message);}if(dictation!=null)ApplyMeetingDetection();}
    internal void OpenDictationHistory(){
        // In the sheet as a page of its own; from the open settings as a window, so nothing typed there is lost.
        if(SheetLayout&&IsVisible&&WindowState!=WindowState.Minimized&&settingsWindow==null){OpenDictationPage();Activate();return;}
        if(historyWindow is {IsVisible:true}){historyWindow.Reload();historyWindow.Activate();return;}
        var d=dictation;
        historyWindow=new DictationHistoryWindow(settings,AppTheme.Mode(this),d==null?null:(p,t,partial)=>d.RewriteText(p,t,partial));
        if(IsVisible){historyWindow.Owner=this;WindowPlacement.PlaceNear(historyWindow,this);}else historyWindow.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        historyWindow.Closed+=(_,_)=>historyWindow=null;historyWindow.Show();historyWindow.Activate();
    }
}
