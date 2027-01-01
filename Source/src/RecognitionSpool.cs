using System.Text;

namespace TkaScribe;
internal interface IFrameQueue : IDisposable
{
    bool IsEmpty {get;}
    int BufferedSamples {get;}
    FrameQueue.Loss? Enqueue(Frame frame);
    bool TryDequeue(out Frame? frame);
}

// Slow offline translation must not discard a meeting merely because inference
// falls behind. Store pending frames on the user's local temporary disk, with
// bounded frame-sized RAM. Windows removes the file even after Cancel & exit.
internal sealed class RecognitionSpool : IFrameQueue
{
    readonly object sync=new();readonly FileStream file;readonly BinaryReader reader;readonly BinaryWriter writer;
    long read,write;int samples;bool disposed;
    internal string FileName=>file.Name;
    internal RecognitionSpool(){
        file=new FileStream(Path.Combine(Path.GetTempPath(),"tka-Scribe-recognition-"+Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
        reader=new BinaryReader(file,Encoding.UTF8,true);writer=new BinaryWriter(file,Encoding.UTF8,true);
    }
    public bool IsEmpty {get{lock(sync)return read>=write;}}
    public int BufferedSamples {get{lock(sync)return samples;}}
    public FrameQueue.Loss? Enqueue(Frame frame){
        if(frame.Samples.Length>16000)throw new InvalidDataException("Audio frame exceeds spool capacity");
        lock(sync){
            ObjectDisposedException.ThrowIf(disposed,this);file.Position=write;
            writer.Write(frame.Stream);writer.Write(frame.Sequence);writer.Write(frame.StartNs);writer.Write(frame.Reset);writer.Write(frame.Finish);writer.Write(frame.Pause);writer.Write(frame.GapStartNs.HasValue);if(frame.GapStartNs.HasValue)writer.Write(frame.GapStartNs.Value);
            writer.Write(frame.Samples.Length);writer.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(frame.Samples.AsSpan()));writer.Flush();write=file.Position;samples=checked(samples+frame.Samples.Length);return null;
        }
    }
    public bool TryDequeue(out Frame? frame){
        lock(sync){
            if(read>=write){frame=null;return false;}file.Position=read;
            int stream=reader.ReadInt32();long sequence=reader.ReadInt64(),start=reader.ReadInt64();bool reset=reader.ReadBoolean(),finish=reader.ReadBoolean(),pause=reader.ReadBoolean();long? gap=reader.ReadBoolean()?reader.ReadInt64():null;int count=reader.ReadInt32();
            if(count<0||count>16000)throw new InvalidDataException("Invalid recognition spool frame");var audio=new float[count];file.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(audio.AsSpan()));frame=new(stream,sequence,start,audio,reset,finish,gap,pause);read=file.Position;samples-=count;
            if(read==write){file.SetLength(0);read=write=0;}return true;
        }
    }
    public void Dispose(){lock(sync){if(disposed)return;disposed=true;reader.Dispose();writer.Dispose();file.Dispose();samples=0;}}
}
