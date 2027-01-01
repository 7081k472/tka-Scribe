using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace TkaScribe;
// Stateful windowed-sinc low-pass resampling. 64 taps, 16 kHz output; no block resets.
internal sealed class Resampler
{
    readonly List<float> input = Enumerable.Repeat(0f,32).ToList();
    readonly int rate, gcd;
    readonly double[][] kernels;
    long position=32*16000, received, emitted;
    bool finished;
    public Resampler(int rate)
    {
        if(rate is <8000 or >192000) throw new ArgumentOutOfRangeException(nameof(rate));
        this.rate=rate;int a=rate,b=16000;while(b!=0){int r=a%b;a=b;b=r;}gcd=a;
        int phases=16000/gcd; kernels=new double[phases][];
        double cutoff=Math.Min(1,16000.0/rate)*0.90;
        for(int phase=0;phase<phases;phase++) {
            kernels[phase]=new double[64];double sum=0;
            for(int tap=0;tap<64;tap++) {
                double x=tap-31-phase/(double)phases,v=Math.PI*x*cutoff;
                double w=(Math.Abs(v)<1e-9?cutoff:Math.Sin(v)/(Math.PI*x))*(0.5+0.5*Math.Cos(Math.PI*x/32));
                kernels[phase][tap]=w;sum+=w;
            }
            for(int tap=0;tap<64;tap++)kernels[phase][tap]/=sum;
        }
    }
    public float[] Push(float[] samples)
    {
        if(finished) throw new InvalidOperationException("Resampler bereits abgeschlossen");
        received+=samples.Length;return Process(samples);
    }
    float[] Process(float[] samples)
    {
        input.AddRange(samples); var result=new List<float>();
        while(position/16000+32<input.Count) {
            int center=(int)(position/16000);var weights=kernels[(position%16000)/gcd];double sum=0;
            for(int tap=0;tap<64;tap++)sum+=input[center-31+tap]*weights[tap];
            result.Add((float)sum); position+=rate;
        }
        int remove=Math.Max(0,(int)(position/16000)-32); input.RemoveRange(0,remove); position-=remove*16000L;
        emitted+=result.Count;
        return result.ToArray();
    }
    public float[] Finish()
    {
        if(finished)return [];finished=true;
        int remaining=checked((int)((received*16000+rate-1)/rate-emitted));
        return Process(new float[64]).Take(remaining).ToArray();
    }
}
internal sealed class Capture : IDisposable
{
    // 0.12.8.7 (user report 2026-12-04, "capture queue overflow" at the start of a dictation): the queue held 256 packets, 2.56 s of a device
    // that delivers 10 ms packets, and was emptied by a thread-pool task at normal priority. While the pool or the processor was busy (the
    // transcription model starting, the microphone prepared, other programs transcribing) the task waited longer than that and audio was cut.
    // Now a thread of its own, above normal priority, empties it, and it holds 30 s at 10 ms per packet.
    internal const int QueuePackets=3000;
    readonly System.Collections.Concurrent.BlockingCollection<Packet> packets=new(new System.Collections.Concurrent.ConcurrentQueue<Packet>(),QueuePackets);
    bool TryQueue(Packet packet){try{return packets.TryAdd(packet);}catch(InvalidOperationException){return false;}}
    readonly ManualResetEventSlim stop=new();readonly Action<Frame> send;readonly Action<string> failure;readonly Action<int,float[]>? meter;readonly Action<object>? diagnostics;
    readonly int stream;readonly bool loopback;readonly string? deviceId;Thread? thread,processorThread;Task? processor;bool disposed;long sequence,start,total;Resampler? resampler;readonly List<float> pending=new();
    sealed record Packet(byte[] Bytes,int Frames,long Position,long Qpc,AudioClientBufferFlags Flags,long Arrival,int Epoch,WaveFormat Format,bool Dropped){public TaskCompletionSource? Flushed {get;init;}}
    public Capture(int stream,bool loopback,Action<Frame> send,Action<string> failure,string? deviceId=null,Action<int,float[]>? meter=null,Action<object>? diagnostics=null){
        this.stream=stream;this.loopback=loopback;this.deviceId=deviceId;this.send=send;this.failure=failure;this.meter=meter;this.diagnostics=diagnostics;
    }
    public string Name{get;private set;}="Windows audio device";
    public string? FatalError{get;private set;}
    // 0.12.8.4 (user request 2026-12-04, dictation without a felt delay): called once, on the capture thread, as soon as the device delivers
    // its first packet (before, the dictation only knew it once 0.32 s of audio were collected for the first frame).
    internal Action? FirstAudio;int firstAudio;
    // Dictation: take the device that MicrophonePrep activated ahead (saves the 0.1–0.2 s of looking it up and activating it).
    internal bool UsePrepared;
    // Emits the audio that waits for a full frame (the tail) without closing the device: the dictation keeps an open microphone running.
    internal Task Flush(){var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);if(!TryQueue(new([],0,0,0,0,0,-1,WaveFormat.CreateIeeeFloatWaveFormat(16000,1),false){Flushed=done}))done.TrySetResult();return done.Task;}
    // 0.15.6.1: Windows delivers no computer audio while nothing plays. The last words of a sentence then waited for the next sound, in one case
    // for twenty minutes. After this time without a packet the waiting audio goes on and the recognizer finishes the sentence. Longer than the
    // one second from which PacketClock starts a new timeline anyway, so no sentence is divided that was not divided before.
    internal const int SilenceMs=1200;
    // Tests: a packet as the device would deliver it (16 kHz mono).
    internal void PacketForTest(float[] samples,long position,long qpc100ns){var bytes=new byte[samples.Length*4];Buffer.BlockCopy(samples,0,bytes,0,bytes.Length);TryQueue(new(bytes,samples.Length,position,qpc100ns,0,qpc100ns*100,0,WaveFormat.CreateIeeeFloatWaveFormat(16000,1),false));}
    // Stopwatch time when the device was opened and started (0 until then); the dictation reports it ("device open").
    internal long StartedTicks;
    internal int QueuedPackets=>packets.Count;
    public void Start(){
        var finished=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);processor=finished.Task;
        processorThread=new Thread(()=>{try{Process();finished.TrySetResult();}catch(Exception ex){finished.TrySetException(ex);}}){IsBackground=true,Name=$"tka-Scribe capture processing {stream}",Priority=ThreadPriority.AboveNormal};
        void Process(){
            PacketClock? clock=null;int epoch=-1;bool settled=true;
            while(true){
                if(!packets.TryTake(out var packet,loopback&&!settled?SilenceMs:Timeout.Infinite)){
                    if(packets.IsCompleted)break;settled=true;if(resampler==null)continue;
                    Emit(true);send(new(stream,sequence++,start+(long)(total/16000.0*1e9),[],Pause:true));diagnostics?.Invoke(new{kind="capture_pause",stream,endNs=start+(long)(total/16000.0*1e9)});continue;
                }
                if(packet.Flushed!=null){if(resampler!=null)Emit(true);packet.Flushed.TrySetResult();continue;}
                bool reopened=epoch!=-1&&epoch!=packet.Epoch;
                if(epoch!=packet.Epoch){clock=new(packet.Format.SampleRate);epoch=packet.Epoch;}
                var stamp=clock!.Observe(packet.Position,packet.Frames,packet.Qpc,(packet.Flags&AudioClientBufferFlags.TimestampError)!=0,(packet.Flags&AudioClientBufferFlags.DataDiscontinuity)!=0,packet.Arrival);
                if(resampler==null){resampler=new(packet.Format.SampleRate);start=stamp.StartNs;}
                if(reopened||stamp.Reset||packet.Dropped){
                    FlushPending();long gapStart=start+(long)(total/16000.0*1e9);resampler=new(packet.Format.SampleRate);total=0;start=Math.Max(gapStart,stamp.StartNs);
                    send(new(stream,sequence++,start,[],Reset:true,GapStartNs:gapStart));
                    diagnostics?.Invoke(new{kind="capture_reset",stream,epoch,reopened,dropped=packet.Dropped,startNs=start,gapStartNs=gapStart,clockReset=stamp.Reset,discontinuityFlag=(packet.Flags&AudioClientBufferFlags.DataDiscontinuity)!=0,gapMs=(start-gapStart)/1e6});
                }
                else if(stamp.MissingFrames>0)pending.AddRange(resampler.Push(new float[checked((int)stamp.MissingFrames)]));
                var samples=resampler.Push(Decode(packet.Bytes,packet.Bytes.Length,packet.Format));if(samples.Length>0)meter?.Invoke(stream,Spectrum.Measure(samples));pending.AddRange(samples);Emit(false);settled=false;
            }
            if(resampler!=null)FlushPending();
        }
        processorThread.Start();
        _=processor.ContinueWith(t=>{FatalError=$"Source {stream}: capture processing failed: {t.Exception!.GetBaseException().Message}";failure(FatalError);stop.Set();},TaskContinuationOptions.OnlyOnFaulted);
        thread=new Thread(ReadDevices){IsBackground=true,Name=$"tka-Scribe capture {stream}",Priority=ThreadPriority.Highest};thread.Start();
    }
    // The capture thread only moves packets, but under heavy CPU load (recognition, translation, summary) a normal-priority thread can sleep
    // longer than the device buffer holds; the driver then reports a discontinuity and the timeline is cut. Registering the thread with the
    // Windows multimedia scheduler ("Pro Audio") keeps it running on time.
    [System.Runtime.InteropServices.DllImport("avrt.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]static extern IntPtr AvSetMmThreadCharacteristicsW(string task,ref uint index);
    [System.Runtime.InteropServices.DllImport("avrt.dll",SetLastError=true)]static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);
    // Device buffer: long enough to bridge a scheduling stall of a few hundred milliseconds.
    internal const long DeviceBufferHns=5_000_000;
    void ReadDevices(){
        int epoch=0;long lastNotice=0;bool waiting=false;IntPtr scheduler=IntPtr.Zero;
        try{uint task=0;scheduler=AvSetMmThreadCharacteristicsW("Pro Audio",ref task);}catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException){}
        try{while(!stop.IsSet){
            AudioClient? client=null;MMDevice? device=null;MMDeviceEnumerator? devices=null;
            try{
                var flow=loopback?DataFlow.Render:DataFlow.Capture;
                if(UsePrepared&&!loopback&&epoch==0&&MicrophonePrep.Take(deviceId,out var e,out var d,out var c)){devices=e;device=d;client=c;}
                else{devices=new MMDeviceEnumerator();device=deviceId==null?devices.GetDefaultAudioEndpoint(flow,Role.Multimedia):devices.GetDevice(deviceId);client=device.CreateAudioClient();}
                string id=device.ID;Name=device.FriendlyName;var format=client.MixFormat;
                var flags=AudioClientStreamFlags.AutoConvertPcm|AudioClientStreamFlags.SrcDefaultQuality;if(loopback)flags|=AudioClientStreamFlags.Loopback;
                // 0.12.9.17 (taken over from Handy 0.10.3, #2613): some drivers reject the 500 ms buffer; the device then opens with its default buffer.
                try{client.Initialize(AudioClientShareMode.Shared,flags,DeviceBufferHns,0,format,Guid.Empty);}
                catch(System.Runtime.InteropServices.COMException ex) when(RetryWithDefaultBuffer(ex.HResult)){client.Dispose();client=device.CreateAudioClient();client.Initialize(AudioClientShareMode.Shared,flags,0,0,format,Guid.Empty);diagnostics?.Invoke(new{kind="capture_default_buffer",stream,hresult=ex.HResult});}
                int currentEpoch=epoch++;diagnostics?.Invoke(new{kind="capture_open",stream,epoch=currentEpoch,rate=format.SampleRate,channels=format.Channels,bits=format.BitsPerSample});
                var capture=client.AudioCaptureClient;client.Start();if(StartedTicks==0)StartedTicks=System.Diagnostics.Stopwatch.GetTimestamp();if(waiting){failure($"Source {stream}: audio device reconnected.");waiting=false;}
                long checkAt=Clock.Ns;bool dropped=false;int packetCount=0,flagged=0;
                while(!stop.IsSet){
                    while(capture.GetNextPacketSize()>0){
                        IntPtr data=capture.GetBuffer(out int frames,out var bufferFlags,out long position,out long qpc);byte[] bytes=new byte[frames*format.BlockAlign];
                        if(frames==0){capture.ReleaseBuffer(0);break;}
                        try{if((bufferFlags&AudioClientBufferFlags.Silent)==0)System.Runtime.InteropServices.Marshal.Copy(data,bytes,0,bytes.Length);}finally{capture.ReleaseBuffer(frames);}
                        long arrival=Clock.Ns;packetCount++;if((bufferFlags&AudioClientBufferFlags.DataDiscontinuity)!=0)flagged++;
                        if(packetCount<=8)diagnostics?.Invoke(new{kind="capture_clock",stream,epoch=currentEpoch,position,qpc,frames,flags=(int)bufferFlags,arrivalNs=arrival});
                        dropped=AfterQueue(TryQueue(new(bytes,frames,position,qpc,bufferFlags,arrival,currentEpoch,format,dropped)),dropped,out bool overflow);
                        if(overflow)failure($"Source {stream}: capture queue overflow; an audio gap will be marked.");
                        if(Interlocked.Exchange(ref firstAudio,1)==0)try{FirstAudio?.Invoke();}catch(Exception fault){Faults.Note("first audio",fault);}
                    }
                    if(Clock.Ns-checkAt>=500_000_000){
                        checkAt=Clock.Ns;
                        if(device.State!=DeviceState.Active)break;
                        if(deviceId==null){using var current=devices.GetDefaultAudioEndpoint(flow,Role.Multimedia);if(current.ID!=id)break;}
                    }
                    stop.Wait(5);
                }
                diagnostics?.Invoke(new{kind="capture_closed",stream,epoch=currentEpoch,packets=packetCount,discontinuityFlags=flagged});
            }catch(Exception ex){
                diagnostics?.Invoke(new{kind="capture_device_error",stream,hresult=ex.HResult});
                if(!stop.IsSet&&(lastNotice==0||Clock.Ns-lastNotice>5_000_000_000)){lastNotice=Clock.Ns;failure($"Source {stream}: audio device unavailable; retrying automatically (0x{ex.HResult:X8}).");}
            }finally{try{client?.Stop();}catch{}client?.Dispose();device?.Dispose();devices?.Dispose();}
            if(!stop.IsSet){waiting=true;stop.Wait(1000);}
        }}finally{packets.CompleteAdding();if(scheduler!=IntPtr.Zero)try{AvRevertMmThreadCharacteristics(scheduler);}catch{}}
    }
    void Emit(bool tail){while(pending.Count>=5120||tail&&pending.Count>0){int count=Math.Min(5120,pending.Count);var samples=pending.GetRange(0,count).ToArray();pending.RemoveRange(0,count);send(new(stream,sequence++,start+(long)(total/16000.0*1e9),samples));total+=count;}}
    void FlushPending(){pending.AddRange(resampler!.Finish());Emit(true);}
    public void Dispose(){if(disposed)return;disposed=true;stop.Set();thread?.Join();if(processor!=null)try{processor.GetAwaiter().GetResult();}catch(Exception ex){FatalError=$"Source {stream}: processing stopped: {ex.Message}";failure(FatalError);}stop.Dispose();}
    internal bool HasFirstAudio=>Volatile.Read(ref firstAudio)==1;
    // 0.12.9.11 (user report 2026-12-07, no transcription, "Audio timeline interrupted" and "capture queue overflow" right at the start):
    // since 0.12.8.4 the overflow branch hung as `else` on the first-audio check instead of on the queue attempt, so from the second packet
    // on every packet counted as dropped and the next one carried a gap mark: the live timeline was cut every 10 ms and nothing was
    // recognised. Only a failed queue attempt marks a gap now; the returned value is the new "dropped" state, overflow is true once per gap.
    // AUDCLNT_E_BUFFER_SIZE_ERROR, AUDCLNT_E_INVALID_DEVICE_PERIOD, E_INVALIDARG: errors about the buffer length, not about the device.
    internal static bool RetryWithDefaultBuffer(int hresult)=>hresult is unchecked((int)0x88890016) or unchecked((int)0x88890020) or unchecked((int)0x80070057);
    internal static bool AfterQueue(bool queued,bool dropped,out bool overflow){overflow=!queued&&!dropped;return !queued;}
    internal static float[] Decode(byte[] bytes,int count,WaveFormat f)
    {
        bool ieee=f.Encoding==WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible ex && ex.SubFormat==new Guid("00000003-0000-0010-8000-00aa00389b71");
        int frames=count/f.BlockAlign, width=f.BitsPerSample/8; var mono=new float[frames];
        for(int i=0;i<frames;i++) {
            double sum=0;
            for(int c=0;c<f.Channels;c++) {
                int p=i*f.BlockAlign+c*width;
                sum+=ieee&&width==4 ? BitConverter.ToSingle(bytes,p) : width switch {
                    2=>BitConverter.ToInt16(bytes,p)/32768f,
                    3=>((bytes[p]|bytes[p+1]<<8|bytes[p+2]<<16)<<8>>8)/8388608f,
                    4=>BitConverter.ToInt32(bytes,p)/2147483648f,
                    _=>throw new NotSupportedException($"Audioformat: {f}") };
            }
            mono[i]=(float)(sum/f.Channels);
        }
        return mono;
    }
}


// 0.12.8.4 (user request 2026-12-04, dictation without a felt delay): looking up the microphone and activating its audio client takes
// 0.1–0.2 s (measured on a Bluetooth headset: 130–210 ms of 260–450 ms until the first packet). This is done ahead, in the background, for
// the next dictation; the microphone is not opened by it (no recording, no privacy indicator). Take hands it over once, if it still matches
// the chosen device (or the current default device) and is active; otherwise the capture looks it up itself as before.
internal static class MicrophonePrep
{
    static readonly object gate=new();static (string? Key,MMDeviceEnumerator Devices,MMDevice Device,AudioClient Client)? ready;static int warming;
    internal static int Prepared,Taken; // tests
    internal static bool Ready{get{lock(gate)return ready!=null;}}
    internal static void Warm(string? deviceId){
        lock(gate)if(ready is {} r&&r.Key==deviceId)return;
        if(Interlocked.Exchange(ref warming,1)==1)return;
        _=Task.Run(()=>{
            try{
                var devices=new MMDeviceEnumerator();MMDevice? device=null;
                try{device=deviceId==null?devices.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia):devices.GetDevice(deviceId);var client=device.CreateAudioClient();_=client.MixFormat;
                    lock(gate){Drop();ready=(deviceId,devices,device,client);Prepared++;}}
                catch(Exception){device?.Dispose();devices.Dispose();}
            }catch(Exception fault){Faults.Note("microphone preparation",fault);}
            finally{Interlocked.Exchange(ref warming,0);}
        });
    }
    internal static bool Take(string? deviceId,out MMDeviceEnumerator devices,out MMDevice device,out AudioClient client){
        devices=null!;device=null!;client=null!;
        (string? Key,MMDeviceEnumerator Devices,MMDevice Device,AudioClient Client) r;
        lock(gate){if(ready==null)return false;r=ready.Value;ready=null;}
        try{
            bool fits=r.Key==deviceId&&r.Device.State==DeviceState.Active;
            if(fits&&deviceId==null){using var now=r.Devices.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia);fits=now.ID==r.Device.ID;}
            if(fits){devices=r.Devices;device=r.Device;client=r.Client;Taken++;return true;}
        }catch(Exception fault){Faults.Note("prepared microphone",fault);}
        Dispose(r);return false;
    }
    internal static void Drop(){lock(gate){if(ready is {} r)Dispose(r);ready=null;}}
    static void Dispose((string? Key,MMDeviceEnumerator Devices,MMDevice Device,AudioClient Client) r){try{r.Client.Dispose();}catch{}try{r.Device.Dispose();}catch{}try{r.Devices.Dispose();}catch{}}
}