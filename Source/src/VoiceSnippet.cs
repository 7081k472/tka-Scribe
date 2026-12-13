using NAudio.Wave;
namespace TkaScribe;

// A short speech sample of a speaker (a few seconds of clear speech) so a voice can be recognised by ear when it is named. Samples are cut from the
// recorded audio, kept in memory during a meeting and stored as small 16 kHz mono WAV files (Portable/voice-samples) once a person has a profile.
internal static class VoiceSnippet
{
    internal const int Rate=16000;
    internal const double MaxSeconds=8,MinSeconds=2;
    // The clearest stretch of up to eight seconds: the start and end of a segment are trimmed (breath, clipped words) and, when the segment is longer, the
    // eight seconds with the most energy are taken. Returns null for segments that are too short or too quiet; the score prefers long, clear clips.
    internal static (float[] Clip,double Score)? Choose(ReadOnlySpan<float> samples){
        if(samples.Length<MinSeconds*Rate*1.15)return null;
        int trim=(int)(.15*Rate);var s=samples[trim..^trim];int block=Rate/2,blocks=Math.Max(1,s.Length/block);var rms=new double[blocks];
        for(int b=0;b<blocks;b++){double sum=0;int from=b*block,to=Math.Min(s.Length,from+block);for(int i=from;i<to;i++)sum+=s[i]*s[i];rms[b]=Math.Sqrt(sum/Math.Max(1,to-from));}
        int length=Math.Min(s.Length,(int)(MaxSeconds*Rate)),window=Math.Max(1,length/block),start=0;
        if(s.Length>length){double best=-1;for(int b=0;b+window<=blocks;b++){double sum=0;for(int k=0;k<window;k++)sum+=rms[b+k];if(sum>best){best=sum;start=b;}}}
        int offset=Math.Min(start*block,s.Length-length);double mean=0;for(int b=offset/block;b<Math.Min(blocks,offset/block+window);b++)mean+=rms[b];mean/=window;
        if(mean<.004||length<MinSeconds*Rate)return null;
        return (s.Slice(offset,length).ToArray(),Math.Min(MaxSeconds,length/(double)Rate)*Math.Clamp(mean/.05,.2,1));
    }
    internal static byte[] Wav(float[] clip){
        using var stream=new MemoryStream();
        using(var writer=new WaveFileWriter(stream,new WaveFormat(Rate,16,1)))writer.WriteSamples(clip,0,clip.Length);
        return stream.ToArray();
    }
    // Stored samples are MP3 (mono, about 48 kbit/s: 8 seconds are roughly 50 KB). The recording tools of the program already use the Windows MP3 encoder.
    internal static void EncodeMp3(float[] clip,string target){
        NAudio.MediaFoundation.MediaFoundationApi.Startup();
        var pcm=new byte[clip.Length*2];for(int i=0;i<clip.Length;i++)BitConverter.TryWriteBytes(pcm.AsSpan(i*2,2),(short)Math.Clamp(clip[i]*32767f,-32768f,32767f));
        using var source=new RawSourceWaveStream(new MemoryStream(pcm),new WaveFormat(Rate,16,1));using var resample=new MediaFoundationResampler(source,new WaveFormat(44100,16,1));
        MediaFoundationEncoder.EncodeToMp3(resample,target,48000);
    }
    // One sample at a time is played; a new one replaces the running one.
    static WaveOut? output;static IDisposable? playing;
    static void Start(WaveStream stream){
        Stop();try{var device=new WaveOut();playing=stream;output=device;device.Init(stream);device.PlaybackStopped+=(_,_)=>{if(ReferenceEquals(output,device))Stop();};device.Play();}catch{Stop();}
    }
    internal static void PlayClip(float[] clip){var pcm=new byte[clip.Length*2];for(int i=0;i<clip.Length;i++)BitConverter.TryWriteBytes(pcm.AsSpan(i*2,2),(short)Math.Clamp(clip[i]*32767f,-32768f,32767f));Start(new RawSourceWaveStream(new MemoryStream(pcm),new WaveFormat(Rate,16,1)));}
    // 0.12.4: Media Foundation instead of the old ACM MP3 decoder, which could end the program with an access violation that no catch stops.
    internal static void PlayFile(string path){try{NAudio.MediaFoundation.MediaFoundationApi.Startup();Start(new MediaFoundationReader(path));}catch{Stop();}}
    internal static void Stop(){var device=output;var stream=playing;output=null;playing=null;try{device?.Stop();}catch{}try{device?.Dispose();}catch{}try{stream?.Dispose();}catch{}}
}