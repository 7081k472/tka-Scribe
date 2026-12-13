using Microsoft.Win32;
namespace TkaScribe;
// Recording notes about lock, sleep and missing audio (RecordingPauses.cs) as entries of their own in the transcript: stream 2, labelled
// "Recording note", placed at the time the phase began, saved with the transcript and the translation file, never translated, never
// given a speaker. The recording goes on through these phases; this only says what happened.
internal sealed partial class MainWindow
{
    internal const int NoteStream=2;
    RecordingPauses? pauses;Guid pauseSession;long noteId;bool pausesHooked;
    internal RecordingPauses? Pauses=>pauses;
    void SetUpPauses(){
        if(pausesHooked)return;pausesHooked=true;
        SystemEvents.SessionSwitch+=OnPauseSession;SystemEvents.PowerModeChanged+=OnPausePower;
        Closed+=(_,_)=>{SystemEvents.SessionSwitch-=OnPauseSession;SystemEvents.PowerModeChanged-=OnPausePower;};
    }
    void OnPauseSession(object? sender,SessionSwitchEventArgs e){var at=DateTimeOffset.UtcNow;Dispatcher.BeginInvoke(()=>{if(pauses==null)return;if(e.Reason==SessionSwitchReason.SessionLock)pauses.Lock(at);else if(e.Reason==SessionSwitchReason.SessionUnlock)pauses.Unlock(at);});}
    void OnPausePower(object? sender,PowerModeChangedEventArgs e){var at=DateTimeOffset.UtcNow;Dispatcher.BeginInvoke(()=>{if(pauses==null)return;if(e.Mode==PowerModes.Suspend)pauses.Suspend(at);else if(e.Mode==PowerModes.Resume)pauses.Resume(at);});}
    // Every recording session (start, or resume after Pause) has its own log.
    internal void BeginPauses(Guid session){pauses=new();pauseSession=session;}
    void NotePauseGap(TranscriptEvent e){
        if(pauses==null||e.sessionId!=pauseSession||e.errorCode!="CAPTURE_DISCONTINUITY")return;
        var epoch=epochs.GetValueOrDefault(e.sessionId,currentStart);pauses.Gap(e.streamId,epoch.AddMilliseconds(e.startMs),epoch.AddMilliseconds(e.endMs),DateTimeOffset.UtcNow);
    }
    // Once a second (settled notes) and at Stop or Pause (all=true: a phase still open ends now).
    internal void FlushPauses(bool all,DateTimeOffset? at=null){
        if(pauses==null)return;var epoch=epochs.GetValueOrDefault(pauseSession,currentStart);
        foreach(var n in pauses.Take(at??DateTimeOffset.UtcNow,all))
            Apply(new TranscriptEvent(1,pauseSession,NoteStream,++noteId,1,"final",Math.Max(0,(n.From-epoch).TotalMilliseconds),Math.Max(0,(n.To-epoch).TotalMilliseconds),n.Text,timestampQuality:"model"));
        if(all)pauses=null;
    }
}
