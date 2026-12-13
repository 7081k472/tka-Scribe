namespace TkaScribe;

// The last two minutes of audio of a stream (16 kHz, times in ms since the start of the session), kept by the recognition worker so that a finished paragraph
// can be recognised once more in one piece.
internal sealed class RefineAudio(double keepMs=120000)
{
    readonly Queue<(double StartMs,float[] Samples)> chunks=new();
    public void Add(double startMs,float[] samples){
        if(samples.Length==0)return;chunks.Enqueue((startMs,samples));double newest=startMs+samples.Length/16.0;
        while(chunks.Count>0&&chunks.Peek().StartMs+chunks.Peek().Samples.Length/16.0<newest-keepMs)chunks.Dequeue();
    }
    // Audio from fromMs to toMs, or null when more than 5 % of it is missing (a gap in the capture) or it is longer than a minute.
    public float[]? Cut(double fromMs,double toMs){
        int n=(int)Math.Round((toMs-fromMs)*16);if(n<=0||n>16000*60)return null;var result=new float[n];int covered=0;
        foreach(var (start,samples) in chunks){
            double end=start+samples.Length/16.0;if(end<=fromMs||start>=toMs)continue;
            int to=(int)Math.Round((Math.Max(start,fromMs)-fromMs)*16),source=(int)Math.Round((Math.Max(start,fromMs)-start)*16),count=Math.Min(samples.Length-source,n-to);
            if(count>0&&source>=0&&to>=0){Array.Copy(samples,source,result,to,count);covered+=count;}
        }
        return covered>=n*.95?result:null;
    }
}