using System.Text.RegularExpressions;
namespace TkaScribe;
internal sealed class DraftWindow(Action<TranscriptEvent> emit,Recognizer recognizer,string language)
{
    readonly List<TranscriptEvent> pending=new();readonly List<float> audio=new();
    double audioStart;bool initialized;
    double lastCheckEnd=double.NegativeInfinity;
    public void Audio(float[] samples,double startMs)
    {
        if(!initialized){audioStart=startMs;initialized=true;}audio.AddRange(samples);
        int remove=Math.Max(0,audio.Count-12*16000);if(remove>0){audio.RemoveRange(0,remove);audioStart+=remove/16.0;}
    }
    static bool Suspect(string text)=>Regex.IsMatch(text,@"[\u0900-\u097f]");
    public void Complete(TranscriptEvent e)
    {
        if(string.IsNullOrWhiteSpace(e.text)){emit(e);return;}
        var draft=e with{kind="partial"};pending.Add(draft);emit(draft);
        // Auto-mode is re-decoded with auto, never forced into the language of
        // the following sentence. Keep original-language automatic decoding.
        double audioEnd=audioStart+audio.Count/16.0;bool latinContext=Regex.IsMatch(e.text,@"[A-Za-z]{2}");
        if(pending.Any(p=>Suspect(p.text)&&p.startMs>=audioStart)&&(latinContext||audio.Count>=4*16000&&audioEnd-lastCheckEnd>=8000)) {
            lastCheckEnd=audioEnd;
            try {
                var words=recognizer.Refine(audio.ToArray(),language);
                for(int i=0;i<pending.Count;i++) {
                    var p=pending[i];if(!Suspect(p.text)||p.startMs<audioStart)continue;
                    string updated=string.Join(" ",words.Where(w=>audioStart+(w.Start+w.End)/2>=p.startMs&&audioStart+(w.Start+w.End)/2<p.endMs).Select(w=>w.Text));
                    if(updated.Length>0&&!Suspect(updated)&&updated!=p.text){pending[i]=p with{text=updated,revision=p.revision+1,languageTag=null};emit(pending[i]);}
                }
            }catch(Exception){emit(e with{kind="status",text="Context review failed; original text retained.",errorCode="REFINEMENT_FAILED"});}
        }
        while(pending.Count>5){emit(pending[0] with{kind="final",revision=pending[0].revision+1});pending.RemoveAt(0);}
    }
    public void Flush(){foreach(var p in pending)emit(p with{kind="final",revision=p.revision+1});pending.Clear();}
}
