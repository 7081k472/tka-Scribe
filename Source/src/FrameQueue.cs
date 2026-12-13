namespace TkaScribe;
internal sealed class FrameQueue(int maximumSamples=160000,int maximumFrames=64) : IFrameQueue
{
    internal record Loss(long StartNs,long EndNs);
    readonly object sync=new();readonly Queue<Frame> frames=new();
    int samples;bool reset;
    public bool IsEmpty {get{lock(sync)return frames.Count==0;}}
    public int BufferedSamples {get{lock(sync)return samples;}}
    public Loss? Enqueue(Frame f)
    {
        if(f.Samples.Length>maximumSamples)throw new InvalidDataException("Audio frame exceeds queue capacity");
        lock(sync){
            Loss? loss=null;
            if(samples+f.Samples.Length>maximumSamples||frames.Count>=maximumFrames){
                loss=new(frames.Peek().StartNs,f.StartNs);frames.Clear();samples=0;reset=true;
            }
            frames.Enqueue(f);samples+=f.Samples.Length;return loss;
        }
    }
    public bool TryDequeue(out Frame? f)
    {
        lock(sync){
            if(!frames.TryDequeue(out f))return false;samples-=f.Samples.Length;
            if(reset){f=f with{Reset=true};reset=false;}return true;
        }
    }
    public void Dispose(){}

}
