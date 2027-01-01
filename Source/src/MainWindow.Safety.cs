using System.Runtime.InteropServices;
using System.Windows.Controls;
namespace TkaScribe;
// 0.15.3.1 (review 2026-12-24): what protects a running recording. The PC stays awake (KeepAwake), a guard starts the program again after a fault
// (CrashGuard), a notice says when no transcript arrives although audio waits (2026-12-18: four hours without text, the window still said "Live"),
// and another one when the drive is nearly full.
internal sealed partial class MainWindow
{
    // The recognizer is started again after 45 s without an answer (Engine.HangLimit), which takes a few seconds more; only then it is worth a notice.
    // Models that recognize whole sections answer less often.
    internal const double NoAnswerLimit=90,NoAnswerLimitSections=300;internal const long LowSpace=1_000_000_000;
    const string NoTranscript="● No transcript";
    bool safety,transcriptWarning,spaceWarning,checkingSpace;int safetySeconds;
    void SetUpSafety(){
        safety=true;flow.Changed+=ProtectRecording;Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerSource;
        Closed+=(_,_)=>{Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerSource;safety=false;KeepAwake.Hold("recording",false);CrashGuard.Stop();};
    }
    static void OnPowerSource(object? sender,Microsoft.Win32.PowerModeChangedEventArgs e){if(e.Mode==Microsoft.Win32.PowerModes.StatusChange)KeepAwake.PowerChanged();}
    // After every step of the recording and once a second (a changed setting applies at once).
    void ProtectRecording(){
        if(!flow.Live)transcriptWarning=false;if(!flow.Live&&MeetingPrompt.Kind==MeetingCue.NoTranscript)MeetingPrompt.Close();
        if(!safety)return;
        KeepAwake.Hold("recording",settings.KeepAwake&&(flow.Loading||flow.Live||flow.Finishing));
        bool guarded=flow.Live;if(guarded&&!CrashGuard.Running)CrashGuard.Start((mic.IsChecked==true?1:0)|(loop.IsChecked==true?2:0),topic.Text);else if(!guarded&&CrashGuard.Running)CrashGuard.Stop();
    }
    // Once a second.
    void WatchSafety(){
        // 0.15.6.1: the drive is checked from the moment Start is pressed, while the models are still loading.
        ProtectRecording();if(!capturing&&!flow.Loading){safetySeconds=0;spaceWarning=false;return;}
        if(capturing&&engine is {} e)WarnWithoutTranscript(e.AudioOnly,e.SecondsWithoutAnswer);
        if(safetySeconds++%30==0&&RecordingDrive(files?.Folder is {Length:>0} open?open:settings.ArchiveFolder) is {} folder&&!checkingSpace){
            checkingSpace=true; // a network drive can take long to answer
            Task.Run(()=>FreeSpace(folder)).ContinueWith(t=>Dispatcher.BeginInvoke(()=>{checkingSpace=false;if((capturing||flow.Loading)&&t.IsCompletedSuccessfully)WarnAboutSpace(t.Result);}));
        }
    }
    internal void WarnWithoutTranscript(bool stopped,double seconds){
        if(!stopped&&seconds<(Models.IsChunked(settings.Recognition.SelectedModel)?NoAnswerLimitSections:NoAnswerLimit)){
            if(!transcriptWarning||seconds>5)return; // the answers are back
            transcriptWarning=false;if(MeetingPrompt.Kind==MeetingCue.NoTranscript)MeetingPrompt.Close();
            if(state.Text==NoTranscript){state.Text="● Live";state.ToolTip=null;AppTheme.Bind(state,TextBlock.ForegroundProperty,"AttentionText");}
            SetStatus("The recognition answers again · the transcript continues");return;
        }
        if(!stopped&&state.Text!=NoTranscript){state.Text=NoTranscript;state.ToolTip="The recognition does not answer; the audio is still recorded";AppTheme.Bind(state,TextBlock.ForegroundProperty,"ErrorText");}
        if(transcriptWarning)return;transcriptWarning=true;Diagnostics.Mark("no_transcript",stopped?"stopped":"no answer");
        MeetingPrompt.Show(MeetingCue.NoTranscript,AppTheme.Mode(this),"No transcript at the moment",stopped?"The recognition has stopped. The audio is still being recorded.":"The recognition has not answered for some time. The audio is still being recorded.","Restart recognition","Later",()=>_=RenewRecognition(),keepOpen:true);
    }
    // As Pause and Resume: a new recognizer, the same recording.
    internal async Task RenewRecognition(){
        if(!capturing||busy||ending||closeRequested)return;SetStatus("Restarting the recognition …");
        await End(true);if(paused&&!closeRequested)await Begin(true);
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool GetDiskFreeSpaceExW(string folder,out ulong available,out ulong total,out ulong free);
    // Free bytes for this user (also on a network share); null when Windows does not say.
    internal static long? FreeSpace(string folder)=>GetDiskFreeSpaceExW(folder,out ulong available,out _,out _)?(long)Math.Min(available,long.MaxValue):null;
    // The folder itself, or while it does not exist yet the nearest one above it (null for an unknown drive).
    internal static string? RecordingDrive(string folder){for(string? f=folder;!string.IsNullOrEmpty(f);f=Path.GetDirectoryName(f))if(Directory.Exists(f))return f;return null;}
    internal void WarnAboutSpace(long? free){
        if(free is not {} bytes)return;if(bytes>=LowSpace){if(bytes>=LowSpace*3/2)spaceWarning=false;return;}
        if(spaceWarning)return;spaceWarning=true;Diagnostics.Mark("low_disk_space",ModelStore.Size(bytes));
        SetStatus("Little disk space for the recording · "+ModelStore.Size(bytes)+" free");
        if(MeetingPrompt.Kind!=MeetingCue.NoTranscript)MeetingPrompt.Show(MeetingCue.Notice,AppTheme.Mode(this),"Little disk space",$"Only {ModelStore.Size(bytes)} are free on the drive of the transcript folder. When it is full, the recording can no longer be saved. Please free some space.","OK",null,()=>{},keepOpen:true);
    }
    // --ui-test: the notices of a running recording.
    internal async Task CheckSafety(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        string before=state.Text;string? Shown()=>MeetingPrompt.Current is {} w&&w.IsVisible?w.Title:null;
        flow.Force(live:true);
        try{
            state.Text="● Live";WarnWithoutTranscript(false,40);Require(Shown()==null&&state.Text=="● Live","A recognizer that is started again after a hang gives no notice yet");
            WarnWithoutTranscript(false,NoAnswerLimitSections+1);await Task.Delay(200);Require(Shown()=="No Transcript at the Moment"&&state.Text==NoTranscript&&!MeetingPrompt.Current!.IsActive,"Without an answer the window no longer says Live, and a notice says that no transcript arrives");
            MeetingPrompt.Close();WarnWithoutTranscript(false,NoAnswerLimitSections+2);Require(Shown()==null,"A notice that was closed does not come back every second");
            WarnWithoutTranscript(false,0);Require(state.Text=="● Live","When the answers are back the window says Live again");
            WarnWithoutTranscript(true,0);await Task.Delay(100);Require(Shown()=="No Transcript at the Moment","The notice also comes when the recognition has stopped for good");
            flow.Force(live:false);ProtectRecording();Require(Shown()==null,"The notice goes with the recording");
            flow.Force(live:true);WarnAboutSpace(LowSpace*2);Require(Shown()==null,"Enough disk space needs no notice");
            WarnAboutSpace(LowSpace/2);await Task.Delay(100);Require(Shown()=="Little Disk Space","A nearly full drive is announced");MeetingPrompt.Close();WarnAboutSpace(LowSpace/2);Require(Shown()==null,"The space notice comes once");
        }finally{flow.Force(live:false);transcriptWarning=spaceWarning=false;state.Text=before;MeetingPrompt.Close();}
    }
    // Started by the guard after a fault: the former recording is recovered first, then a new one starts with the same sources.
    internal Task ResumedForTest=Task.CompletedTask;
    internal void ResumeAfterCrash(int sources,string suffix){CrashGuard.Resumed=true;ShowActivated=false;Loaded+=(_,_)=>ResumedForTest=ResumeRecording(sources,suffix);}
    async Task ResumeRecording(int sources,string suffix){
        mic.IsChecked=(sources&1)!=0;loop.IsChecked=(sources&2)!=0;topic.Text=SessionFiles.CleanTopic(suffix);await Begin();if(closing)return;
        MeetingPrompt.Show(MeetingCue.Notice,AppTheme.Mode(this),"tka-Scribe was restarted",capturing?"The program ended unexpectedly. The recording up to then is saved, and a new recording is running.":"The program ended unexpectedly. The recording up to then is saved. A new recording could not be started.","OK",null,()=>{},keepOpen:true);
    }
}
