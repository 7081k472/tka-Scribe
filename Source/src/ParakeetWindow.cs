namespace TkaScribe;
// Offline TDT inference on bounded overlapping windows. Context contributes to
// recognition, but only words centered in the non-overlapping emit region appear.
internal sealed class ParakeetWindow
{
    readonly Func<float[],List<(double Start,double End,string Text)>> recognize;
    readonly Action<TranscriptEvent> emit;
    readonly Guid session;readonly int stream,window,left,right;readonly double originMs;
    readonly List<float> buffer=new();long basis,cursor,segment;bool finished;
    public ParakeetWindow(Guid session,int stream,double originMs,ParakeetOptions options,Func<float[],List<(double Start,double End,string Text)>> recognize,Action<TranscriptEvent> emit,long firstSegment=0){this.session=session;this.stream=stream;this.originMs=originMs;window=options.WindowSeconds*16000;left=options.LeftContextSeconds*16000;right=(int)(options.RightContextSeconds*16000);this.recognize=recognize;this.emit=emit;segment=firstSegment;}
    public long NextSegment=>segment;
    public void Push(float[] samples){if(finished)throw new InvalidOperationException("Window already finished.");buffer.AddRange(samples);Drain(false);}
    public void Finish(){if(finished)return;Drain(true);finished=true;}
    void Drain(bool final){
        long available=basis+buffer.Count;
        while(cursor<available&&(final||available>=cursor+window+right)){
            long end=Math.Min(cursor+window,available),begin=Math.Max(basis,cursor-left),audioEnd=Math.Min(end+right,available);
            var words=recognize(buffer.GetRange((int)(begin-basis),(int)(audioEnd-begin)).ToArray());
            var selected=words.Where(w=>begin+(w.Start+w.End)*8>=cursor&&begin+(w.Start+w.End)*8<end&&!string.IsNullOrWhiteSpace(w.Text)).ToArray();
            if(selected.Length>0){double startMs=originMs+begin/16.0+selected[0].Start,endMs=originMs+begin/16.0+selected[^1].End;emit(new(1,session,stream,segment++,1,"final",startMs,endMs,string.Join(" ",selected.Select(w=>w.Text)),timestampQuality:"model",words:selected.Select(w=>new WordTime(w.Text,originMs+begin/16.0+w.Start,originMs+begin/16.0+w.End)).ToArray()));}
            cursor=end;long keep=Math.Max(basis,cursor-left);buffer.RemoveRange(0,(int)(keep-basis));basis=keep;
        }
    }
}
