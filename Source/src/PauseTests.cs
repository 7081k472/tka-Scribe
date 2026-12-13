namespace TkaScribe;

internal static class PauseTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    // Part of --test: notes for sleep, lock and missing audio, and what is not worth a note.
    internal static void Unit(){
        var t0=new DateTimeOffset(2026,11,20,8,40,0,TimeSpan.Zero);DateTimeOffset At(double minutes)=>t0.AddMinutes(minutes);
        // Locked, the PC went to sleep, woke up 2 h 14 min later; the microphone gap is reported when the audio returns.
        var p=new RecordingPauses();p.Lock(At(1));p.Suspend(At(2));p.Resume(At(136));
        Check(p.Take(At(136.05)).Count==0,"A note waits until the phase has settled (the audio gap follows the wake-up)");
        p.Gap(0,At(2),At(136.1),At(136.1));p.Gap(1,At(2.2),At(136.1),At(136.1));p.Unlock(At(137));
        var sleep=p.Take(At(140));Check(sleep.Count==1&&sleep[0].From==At(1)&&sleep[0].To==At(137),"Lock, sleep and the gaps of both sources make one note covering the whole phase");
        Check(sleep[0].Text.StartsWith("Recording note · PC was in sleep mode ")&&sleep[0].Text.Contains("(2 h 14 min)")&&sleep[0].Text.Contains("locked")&&sleep[0].Text.Contains("no microphone audio")&&sleep[0].Text.EndsWith("The recording continued afterwards."),"The note names sleep mode, the lock, the missing audio and their times: "+sleep[0].Text);
        // Locked for 27 minutes while the audio went on: the lock is noted, the recording continued.
        p=new();p.Lock(At(10));p.Unlock(At(37));var locked=p.Take(At(40));
        Check(locked.Count==1&&locked[0].Text=="Recording note · PC was locked "+RecordingPauses.Range((At(10),At(37)))+". The recording continued.","A lock of 27 minutes without an audio gap is noted");
        // Not worth a note: a short lock, computer-audio silence (nothing played), a short microphone gap.
        p=new();p.Lock(At(1));p.Unlock(At(1.5));p.Gap(1,At(3),At(5),At(5));p.Gap(0,At(6),At(6.3),At(6.3));
        Check(p.Take(At(10)).Count==0,"A short lock, computer-audio silence and a gap under 30 s give no note");
        // A microphone gap of 5 minutes on its own (device problem) is noted; a lock still open at Stop ends at Stop.
        p=new();p.Gap(0,At(1),At(6),At(6));var gap=p.Take(At(7));Check(gap.Count==1&&gap[0].Text.StartsWith("Recording note · no microphone audio ")&&gap[0].Text.Contains("(5 min)"),"A long microphone gap is noted on its own");
        p=new();p.Lock(At(1));var open=p.Take(At(30));Check(open.Count==0&&p.Open,"An open lock is not noted yet");
        var atStop=p.Take(At(30),all:true);Check(atStop.Count==1&&atStop[0].To==At(30),"At Stop a lock that is still open ends with the recording");
        Check(RecordingPauses.Duration(TimeSpan.FromSeconds(42))=="42 s"&&RecordingPauses.Duration(TimeSpan.FromMinutes(59.6))=="1 h 0 min"&&RecordingPauses.Duration(TimeSpan.FromMinutes(134))=="2 h 14 min","Durations are written in s, min and h");
        Console.WriteLine("PASS: recording notes for sleep, lock and missing audio; short locks and computer-audio silence give none");
    }
}
