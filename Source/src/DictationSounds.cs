namespace TkaScribe;
// The two short sounds of a dictation, made in code (no sound files): a bright rising "pling" when recording starts and a lower, falling
// "klong" when it ends and the transcription begins.
internal static class DictationSounds
{
    static byte[]? start,stop;
    internal static byte[] StartWave=>start??=Wave([(880,0,.09),(1320,.07,.16)],.20);
    internal static byte[] StopWave=>stop??=Wave([(660,0,.10),(440,.08,.22)],.26);
    // Tests and a disabled setting play nothing.
    internal static bool Muted;
    internal static void PlayStart(){if(Muted)return;for(int i=0;i<60&&Opening;i++)Thread.Sleep(25);int wait=WakeLead-AwakeMs;if(wait>0)Thread.Sleep(wait);Play(StartWave);}
    // 0.12.9.15 (user report 2026-12-07, start and stop sound sometimes not heard; output here a wireless Poly VFOCUS2 headset): wireless
    // headsets and their dongles put an idle audio link to sleep and swallow the beginning of a stream, and these sounds last only 0.2 s.
    // While a dictation runs, an inaudible stream (±1 of 32767, about -90 dB) keeps the default output awake; it ends a moment after the
    // stop sound. The start sound waits until the stream has run WakeLead ms (the microphone delivers its first 0.3–0.6 s silent anyway).
    internal const int WakeLead=350,SleepAfterMs=1500;
    static NAudio.Wave.WaveOut? awake;static long awakeSince,awakeGeneration;static readonly object awakeGate=new();
    internal static int Wakes; // tests
    // 0.12.9.20 (measured 2026-12-08: the dictation window came 1.1–2.3 s after the shortcut instead of about 0.2 s): opening the output of a
    // wireless headset takes about a second, and Wake ran on the UI thread before the window could be drawn. The stream is now opened on a
    // worker thread; the start sound waits for it (at most 1.5 s). OpenedOnThread tells the tests which thread opened it.
    static bool opening,dropWhenOpen;internal static int OpenedOnThread {get;private set;}
    static bool Opening{get{lock(awakeGate)return opening;}}
    internal static bool Awake{get{lock(awakeGate)return awake!=null||opening||Muted&&awakeSince!=0;}}
    static int AwakeMs{get{lock(awakeGate)return awakeSince==0?WakeLead:(int)System.Diagnostics.Stopwatch.GetElapsedTime(awakeSince).TotalMilliseconds;}}
    internal static void Wake(){
        lock(awakeGate){
            awakeGeneration++;dropWhenOpen=false;if(awake!=null||opening||Muted&&awakeSince!=0)return;Wakes++;
            if(Muted){awakeSince=System.Diagnostics.Stopwatch.GetTimestamp();return;}
            opening=true;
        }
        _=Task.Run(()=>{
            NAudio.Wave.WaveOut? output=null;OpenedOnThread=Environment.CurrentManagedThreadId;
            try{output=new NAudio.Wave.WaveOut{NumberOfBuffers=2,BufferMilliseconds=100};output.Init(new Hush());output.Play();}catch(Exception fault){Faults.Note("sound output",fault);try{output?.Dispose();}catch(Exception){}output=null;}
            bool drop;lock(awakeGate){opening=false;drop=dropWhenOpen;dropWhenOpen=false;if(output!=null&&!drop){awake=output;awakeSince=System.Diagnostics.Stopwatch.GetTimestamp();}}
            if(drop&&output!=null)try{output.Stop();output.Dispose();}catch(Exception){}
        });
    }
    internal static void Sleep(int afterMs=SleepAfterMs){
        long generation;lock(awakeGate)generation=awakeGeneration;
        _=Task.Run(async()=>{
            if(afterMs>0)await Task.Delay(afterMs);NAudio.Wave.WaveOut? output;
            lock(awakeGate){if(generation!=awakeGeneration)return;if(opening)dropWhenOpen=true;output=awake;awake=null;awakeSince=0;}
            if(output!=null)try{output.Stop();output.Dispose();}catch(Exception){}
        });
    }
    sealed class Hush : NAudio.Wave.IWaveProvider
    {
        public NAudio.Wave.WaveFormat WaveFormat{get;}=new(44100,16,1);bool up;
        public int Read(Span<byte> buffer){int count=buffer.Length;for(int i=0;i+1<count;i+=2){short v=(short)((up=!up)?1:-1);buffer[i]=(byte)v;buffer[i+1]=(byte)(v>>8);}return count&~1;}
    }
    internal static void PlayStop(){if(!Muted)Play(StopWave);}
    // A soft tick per second of the countdown before a prompt result is pasted.
    static byte[]? tick;
    // A short, clearly audible double click (2026-12-02: the former 25 ms tick was too faint to notice).
    internal static byte[] TickWave=>tick??=Wave([(1300,0,.05),(2600,0,.03)],.08,2.2);
    internal static void PlayTick(){if(!Muted)Play(TickWave);}
    // 0.12.2: played through its own audio output that stays referenced until the sound has finished. SoundPlayer handed Windows a buffer
    // that was only pinned during the call, and a later sound or the garbage collection (heavy at the end of a dictation, when the audio
    // is copied) could cut it off: the end sound was sometimes missing. Several sounds can now overlap.
    static readonly HashSet<NAudio.Wave.WaveOut> playing=[];
    internal static int Playing{get{lock(playing)return playing.Count;}}
    static void Play(byte[] wave){
        try{
            var reader=new NAudio.Wave.WaveFileReader(new MemoryStream(wave));var output=new NAudio.Wave.WaveOut{NumberOfBuffers=2,BufferMilliseconds=60};
            output.PlaybackStopped+=(_,_)=>{lock(playing)playing.Remove(output);try{output.Dispose();reader.Dispose();}catch(Exception){}};
            output.Init(reader);lock(playing)playing.Add(output);output.Play();
        }catch(Exception fault){Faults.Note("dictation sound",fault);}
    }
    // Sine tones with a soft attack and an exponential decay, 16-bit mono 44.1 kHz.
    internal static byte[] Wave((double Hz,double At,double Length)[] tones,double seconds,double gain=1){
        const int rate=44100;int n=(int)(rate*seconds);var samples=new double[n];
        foreach(var (hz,at,length) in tones){int from=(int)(at*rate),count=(int)(length*rate);for(int i=0;i<count&&from+i<n;i++){double t=i/(double)rate;double envelope=Math.Min(1,t/.006)*Math.Exp(-t*5/length);samples[from+i]+=Math.Sin(2*Math.PI*hz*t)*envelope*.28*gain;}}
        using var memory=new MemoryStream();using var w=new BinaryWriter(memory);
        w.Write("RIFF"u8);w.Write(36+n*2);w.Write("WAVEfmt "u8);w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);w.Write("data"u8);w.Write(n*2);
        foreach(double s in samples)w.Write((short)Math.Round(Math.Clamp(s,-1,1)*32767));w.Flush();return memory.ToArray();
    }
}
