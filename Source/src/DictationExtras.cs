using System.Text.RegularExpressions;
namespace TkaScribe;

// Small helpers for dictation taken over from the open-source app Handy (0.12.4, user decision 2026-12-02): hesitation sounds removed
// from the text, a notice when the microphone only delivers silence, and the loudspeakers muted while you speak.
internal static class DictationFillers
{
    // Only pure hesitation sounds in German and English, never real words: "äh", "ähm", "öhm", "ehm", "hm", "uh", "uhm", "umm", "erm".
    // Words such as "also", "um" (German: around), "er" (German: he) or "eh" (German: anyway) are left alone.
    // A comma before the sound goes with it ("wir sollten, äh, morgen" → "wir sollten morgen"); a full stop after it stays.
    static readonly Regex Filler=new(@"(?:,[ \t]*)?(?<![\p{L}\p{N}])(?:ä+h+m*|ö+h+m*|e+h+m+|h+m+|u+h+m*|u+m{2,}|e+r+m+)(?![\p{L}\p{N}])(?:[ \t]*[,…])*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string Remove(string text){
        if(string.IsNullOrWhiteSpace(text))return text;
        // A capitalized sound started a sentence: the word after it takes over the capital ("Gut. Äh, wir" → "Gut. Wir").
        string result=Filler.Replace(text,m=>m.Value.TrimStart(',',' ','\t').Length>0&&char.IsUpper(m.Value.TrimStart(',',' ','\t')[0])?"\u0001":"");
        result=Regex.Replace(result,"\u0001([ \\t.,…]*)(\\p{Ll})",m=>m.Groups[1].Value+m.Groups[2].Value.ToUpperInvariant()).Replace("\u0001","");
        result=Regex.Replace(result,@"[ \t]{2,}"," ");result=Regex.Replace(result,@"([.!?]) +\.","$1");result=Regex.Replace(result,@" +([,.;:!?])","$1");result=Regex.Replace(result,@"^[ ,;:.…]+","");
        return result.Trim();
    }
}

internal static class DictationSilence
{
    // Below about -80 dBFS: a muted or disconnected microphone delivers digital silence, real rooms are always louder.
    internal const float Threshold=1e-4f;
    internal static float Peak(IReadOnlyList<float> samples,int from=0){float peak=0;for(int i=from;i<samples.Count;i++){float a=Math.Abs(samples[i]);if(a>peak)peak=a;}return peak;}
    // True when at least one second was recorded and none of it rose above the threshold.
    internal static bool Only(IReadOnlyList<float> samples)=>samples.Count>=16000&&Peak(samples)<Threshold;
    // Live notice: after this much audio with no sound at all (see DictationController.Heard).
    internal const int NoticeAfter=16000*6;
    // true = show the notice now, false = take it back (sound arrived), null = no change.
    internal static bool? NoticeChange(bool shown,int heard,float peak)=>!shown&&heard>=NoticeAfter&&peak<Threshold?true:shown&&peak>=Threshold?false:null;
    // 0.12.9.17 (taken over from Handy 0.10.1, #2434): a result of only punctuation (".", "…") is treated as nothing recognized, not pasted.
    internal static bool HasWords(string text)=>text.Any(char.IsLetterOrDigit);
    internal const string Notice="The microphone sends only silence · check that it is connected, not muted and chosen in Windows";
}

// Mutes the default loudspeaker while a dictation records and restores it afterwards; a loudspeaker that was already muted stays as it was.
internal static class OutputMute
{
    static string? mutedId;
    // Tests replace the system call: true = muted now, false = restored.
    internal static Action<bool>? ForTest;
    internal static bool Active=>mutedId!=null;
    internal static void Mute(){
        if(ForTest!=null){mutedId="test";ForTest(true);return;}
        try{
            using var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator();var device=devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render,NAudio.CoreAudioApi.Role.Multimedia);
            if(device.AudioEndpointVolume.Mute)return;device.AudioEndpointVolume.Mute=true;mutedId=device.ID;
        }catch(Exception){mutedId=null;}
    }
    internal static void Restore(){
        string? id=mutedId;mutedId=null;if(id==null)return;
        if(ForTest!=null){ForTest(false);return;}
        try{using var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator();var device=devices.GetDevice(id);device.AudioEndpointVolume.Mute=false;}catch(Exception fault){Faults.Note("switching the computer sound back on",fault);}
    }
}
