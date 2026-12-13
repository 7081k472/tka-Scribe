namespace TkaScribe;
// Call detection (0.12.8.9, MeetingDetection.cs): offers to start a recording when a call app starts using a microphone and to stop it when the call ends.
internal sealed partial class MainWindow
{
    MeetingDetector? meetingDetector;readonly MeetingWatch meetingWatch=new();
    internal MeetingWatch MeetingWatchForTest=>meetingWatch;
    // Started and stopped with the setting (Settings › Recording); only in the desktop app, not in previews and tests.
    void ApplyMeetingDetection(){
        if(settings.MeetingDetection&&!closing){meetingDetector??=new MeetingDetector(app=>Dispatcher.BeginInvoke(()=>MeetingSeen(app,DateTime.UtcNow)));return;}
        meetingDetector?.Dispose();meetingDetector=null;MeetingPrompt.Close();
    }
    bool RecordingForMeeting=>capturing||paused||engine!=null;
    internal void MeetingSeen(string? app,DateTime now){
        var cue=meetingWatch.Feed(app,RecordingForMeeting,now);string name=meetingWatch.App??"A call app";
        switch(cue){
            case MeetingCue.OfferStart:
                if(closing||fileJob||ending||DictationActive)return;
                MeetingPrompt.Show(cue,AppTheme.Mode(this),"Call detected",$"{name} is using the microphone. Record this call with tka-Scribe? Let the others know that you record.","Start recording","Not now",()=>RemoteControl(4));
                break;
            case MeetingCue.OfferStop:
                if(closing||!RecordingForMeeting)return;
                MeetingPrompt.Show(cue,AppTheme.Mode(this),"Call ended?",$"{name} no longer uses the microphone. Stop the recording?","Stop recording","Keep recording",()=>RemoteControl(3));
                break;
            case MeetingCue.Ended:
                if(MeetingPrompt.Kind==MeetingCue.OfferStart)MeetingPrompt.Close();
                break;
        }
    }
}
