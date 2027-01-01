namespace TkaScribe;
// Offline TDT inference on bounded overlapping windows. Context contributes to
// recognition, but only words centered in the non-overlapping emit region appear.
internal sealed class ParakeetWindow
{
    readonly Func<float[],List<(double Start,double End,string Text)>> recognize;
    readonly Action<TranscriptEvent> emit;
    readonly Guid session;readonly int stream,window,left,right;readonly double originMs;
    readonly List<float> buffer=new();long basis,cursor,segment;bool finished;
    // 0.15.2.1 (user report 2026-12-23, words doubled): two windows place the same word mostly up to 0.1 s, at most 0.24 s apart (three steps of 80 ms). At the seam one saw it just before
    // and the other just after, so it appeared twice (or not at all). last = the last word written, ahead = the first word the window before
    // left to this one; times in ms from the start of this window sequence. Words really said twice start much further apart (0.7 s and more).
    internal const double SeamMs=250,LostMs=400;(double Start,double End,string Text)? last,ahead;
    static double Middle((double Start,double End,string Text) w)=>(w.Start+w.End)/2;
    static string Letters(string text)=>string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
    static bool Same((double Start,double End,string Text) a,(double Start,double End,string Text) b)=>Letters(a.Text) is {Length:>0} t&&t==Letters(b.Text);
    public ParakeetWindow(Guid session,int stream,double originMs,ParakeetOptions options,Func<float[],List<(double Start,double End,string Text)>> recognize,Action<TranscriptEvent> emit,long firstSegment=0){this.session=session;this.stream=stream;this.originMs=originMs;window=options.WindowSeconds*16000;left=options.LeftContextSeconds*16000;right=(int)(options.RightContextSeconds*16000);this.recognize=recognize;this.emit=emit;segment=firstSegment;}
    public long NextSegment=>segment;public bool Finished=>finished;
    public void Push(float[] samples){if(finished)throw new InvalidOperationException("Window already finished.");buffer.AddRange(samples);Drain(false);}
    public void Finish(){if(finished)return;Drain(true);finished=true;}
    void Drain(bool final){
        long available=basis+buffer.Count;
        while(cursor<available&&(final||available>=cursor+window+right)){
            long end=Math.Min(cursor+window,available),begin=Math.Max(basis,cursor-left),audioEnd=Math.Min(end+right,available);
            double at=begin/16.0,from=cursor/16.0,to=end/16.0;
            var words=recognize(buffer.GetRange((int)(begin-basis),(int)(audioEnd-begin)).ToArray()).Where(w=>!string.IsNullOrWhiteSpace(w.Text)).Select(w=>(Start:at+w.Start,End:at+w.End,w.Text)).ToList();
            var selected=words.Where(w=>Middle(w)>=from&&Middle(w)<to).ToList();
            if(selected.Count>0&&last is {} l&&Same(selected[0],l)&&Math.Abs(selected[0].Start-l.Start)<SeamMs)selected.RemoveAt(0);
            else if(ahead is {} a&&words.FindLastIndex(w=>Middle(w)<from) is >=0 and int i&&words[i] is var b&&Same(a,b)&&Math.Abs(Middle(a)-Middle(b))<LostMs&&!(last is {} p&&Same(p,b)&&Math.Abs(p.Start-b.Start)<SeamMs)&&!(selected.Count>0&&Same(selected[0],a)))
                selected.Insert(0,(Math.Max(b.Start,last?.End??b.Start),Math.Max(b.End,last?.End??b.End),b.Text));
            if(selected.Count>0){last=selected[^1];emit(new(1,session,stream,segment++,1,"final",originMs+selected[0].Start,originMs+selected[^1].End,string.Join(" ",selected.Select(w=>w.Text)),timestampQuality:"model",words:selected.Select(w=>new WordTime(w.Text,originMs+w.Start,originMs+w.End)).ToArray()));}
            int next=words.FindIndex(w=>Middle(w)>=to);ahead=next<0?null:words[next];
            cursor=end;long keep=Math.Max(basis,cursor-left);buffer.RemoveRange(0,(int)(keep-basis));basis=keep;
        }
    }
}
