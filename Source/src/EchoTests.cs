using System.Diagnostics;
using System.Text.Json;
using NAudio.Wave;
namespace TkaScribe;

internal static class EchoTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    const int Rate=EchoCanceller.Rate;
    // Speech-like test signal: noise shaped by a slowly changing envelope with pauses.
    internal static float[] Babble(int n,int seed,double level){
        var r=new Random(seed);var x=new float[n];double lp=0,env=0;
        for(int i=0;i<n;i++){double w=r.NextDouble()*2-1;lp=.7*lp+.3*w;double target=Math.Sin(i*2*Math.PI/(Rate*.37)+seed)>-.2?1:0;env=.999*env+.001*target;x[i]=(float)(level*env*lp);}
        return x;
    }
    // Room echo: delay, a short decaying impulse response and a gain.
    internal static float[] Echo(float[] reference,int delay,double gain,int seed){
        var r=new Random(seed);int length=1600;var ir=new double[length];ir[0]=1;for(int i=1;i<length;i++)ir[i]=(r.NextDouble()*2-1)*.5*Math.Exp(-6.9*i/length);
        var y=new float[reference.Length];
        for(int i=0;i<y.Length;i++){double s=0;for(int j=0;j<length;j+=4){int at=i-delay-j;if(at<0)break;s+=ir[j]*reference[at];}y[i]=(float)(gain*s);}
        return y;
    }
    static double Energy(ReadOnlySpan<float> x){double s=0;foreach(float v in x)s+=v*(double)v;return s;}
    static float[] Run(EchoStage stage,float[] mic,float[] reference,int frame=320){
        var output=new float[mic.Length];
        for(int start=0;start<mic.Length;start+=frame){int n=Math.Min(frame,mic.Length-start);stage.AddReference(start,reference.AsSpan(start,n));var o=stage.Process(start,mic[start..(start+n)]);o.CopyTo(output,start);}
        return output;
    }
    // Part of --test: convergence, delay estimate, no change without reference, near-end speech kept during double talk.
    internal static void Unit(){
        int n=Rate*14,delay=640;var reference=Babble(n,1,.3);var echo=Echo(reference,delay,.5,2);
        var stage=new EchoStage();var cleaned=Run(stage,echo,reference);
        Check(stage.DelaySamples is int found&&Math.Abs(found+DelayEstimator.Margin-delay)<=32,$"The bulk delay of the echo is found (40 ms, found {stage.DelaySamples})");
        int from=Rate*9,to=Rate*14,lag=EchoCanceller.Block;double before=Energy(echo.AsSpan(from-lag,to-from)),after=Energy(cleaned.AsSpan(from,to-from));
        double erle=10*Math.Log10(before/Math.Max(1e-12,after));Check(erle>20,$"The echo is reduced by more than 20 dB after convergence ({erle:0.0} dB)");
        // A long delay (Bluetooth loudspeaker, 220 ms) is outside the filter: the reference is shifted by the found delay.
        {
            var far=Babble(Rate*16,21,.3);var late=Echo(far,3520,.5,22);var s=new EchoStage();var o=Run(s,late,far);
            double b=Energy(late.AsSpan(Rate*12-lag,Rate*4)),a=Energy(o.AsSpan(Rate*12,Rate*4));double longErle=10*Math.Log10(b/Math.Max(1e-12,a));
            Check(s.AppliedDelay>EchoStage.BulkThreshold&&longErle>15,$"A long echo delay (220 ms) is found and cancelled (applied {s.AppliedDelay}, {longErle:0.0} dB)");
            // A short delay needs no shift, so the filter is never reset after it converged.
            var quick=new EchoStage();var q=Run(quick,echo[..(Rate*6)],reference[..(Rate*6)]);
            double qb=Energy(echo.AsSpan(Rate*4-lag,Rate*2)),qa=Energy(q.AsSpan(Rate*4,Rate*2));
            Check(quick.AppliedDelay==0&&10*Math.Log10(qb/Math.Max(1e-12,qa))>15,"A short delay is covered by the filter: the echo is gone after four seconds without a reset");
        }
        // Without reference the microphone passes unchanged (one block later).
        var near=Babble(Rate*3,5,.2);var silent=new float[near.Length];var plain=Run(new EchoStage(),near,silent);
        double diff=0;for(int i=lag;i<near.Length;i++)diff=Math.Max(diff,Math.Abs(plain[i]-near[i-lag]));Check(diff<1e-6,"Without computer audio the microphone is not changed");
        // Double talk: a converged canceller keeps the near-end speech and removes the echo.
        var talk=Babble(n,9,.25);for(int i=0;i<Rate*8;i++)talk[i]=0;var mic=new float[n];for(int i=0;i<n;i++)mic[i]=echo[i]+talk[i];
        var both=Run(new EchoStage(),mic,reference);
        double residual=0,speech=0,error=0;for(int i=Rate*9;i<n;i++){double t=talk[i-lag];double e=both[i]-t;error+=e*e;speech+=t*t;residual+=echo[i-lag]*(double)echo[i-lag];}
        double kept=10*Math.Log10(speech/Math.Max(1e-12,error)),raw=10*Math.Log10(speech/Math.Max(1e-12,residual));
        Check(kept>raw+12,$"During double talk the near-end speech is kept and the echo removed (speech-to-rest {raw:0.0} dB before, {kept:0.0} dB after)");
        // Engine path: microphone frames wait for their reference, are cleaned before they go to the recognizer, none is lost, and the
        // end of the recording releases the rest. Frames of 10 ms like WASAPI packets; the computer audio arrives 30 ms after the microphone.
        {
            var engine=new Engine(_=>{},_=>{});long origin=Clock.Ns-(long)(n/16000.0*1e9)-1_000_000_000L;engine.UseEchoForTest(origin);
            var outMic=new List<float>();long seq=0;int frame=160;
            long Ns(int sample)=>origin+(long)(sample/16000.0*1e9);
            void Drain(){while(engine.TakeForTest(0,out var f))outMic.AddRange(f!.Samples);while(engine.TakeForTest(1,out _)){}} // the queues are bounded
            for(int start=0;start<n;start+=frame){
                engine.Enqueue(new(0,seq,Ns(start),echo[start..(start+frame)]));
                if(start>=480)engine.Enqueue(new(1,seq,Ns(start-480),reference[(start-480)..(start-480+frame)]));seq++;Drain();
            }
            engine.Enqueue(new(1,seq,Ns(n-480),reference[(n-480)..n]));
            engine.Enqueue(new(0,seq+1,Clock.Ns,[],Finish:true));Drain();
            double tail=Energy(outMic.ToArray().AsSpan(Rate*10,Rate*3)),original=Energy(echo.AsSpan(Rate*10,Rate*3));
            Check(outMic.Count==n,$"Every microphone sample reaches the recognizer ({outMic.Count} of {n})");
            Check(10*Math.Log10(original/Math.Max(1e-12,tail))>15,"In the engine the microphone echo is removed before recognition");
        }
        Console.WriteLine($"PASS: echo cancellation finds the delay, removes {erle:0} dB of echo, leaves the microphone alone without computer audio and keeps near-end speech during double talk");
    }

    // --echo-eval-real <stereo recording> <output folder> [start seconds] [duration seconds]: a recording of the app (microphone left,
    // computer audio right) is cleaned; delay, confidence and echo reduction are reported, both microphone versions and the computer audio
    // are transcribed and the share of microphone word triples that also occur in the computer-audio transcript (repeated echo) is compared.
    internal static async Task<int> Real(string[] args){
        string file=args[0],folder=Path.GetFullPath(args[1]);Directory.CreateDirectory(folder);double offset=args.Length>2?double.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0,duration=args.Length>3?double.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture):600;
        var (mic,computer)=DecodeStereo(file,offset,duration);
        var stage=new EchoStage();var delays=new List<object>();var cleaned=new float[mic.Length];var watch=Stopwatch.StartNew();
        for(int start=0;start<mic.Length;start+=320){int n=Math.Min(320,mic.Length-start);stage.AddReference(start,computer.AsSpan(start,n));stage.Process(start,mic[start..(start+n)]).CopyTo(cleaned,start);
            if(start%(Rate*10)==0)delays.Add(new{second=start/Rate,delayMs=stage.DelaySamples is int d?(d+DelayEstimator.Margin)/16.0:(double?)null,confidence=Math.Round(stage.Canceller.Delay.LastConfidence,1),erleDb=Math.Round(stage.Canceller.RecentErleDb,1)});}
        double seconds=watch.Elapsed.TotalSeconds;
        var settings=new AppSettings{DataFolder=Path.Combine(folder,"transcripts"),SaveAudio=false,Speakers=false};settings.Summary.Enabled=false;settings.Normalize();
        async Task<string> Transcribe(string name,float[] audio){string wav=Path.Combine(folder,name+".wav");using(var w=new WaveFileWriter(wav,WaveFormat.CreateIeeeFloatWaveFormat(Rate,1)))w.WriteSamples(audio,0,audio.Length);
            try{var result=await new FileTranscriber(settings,_=>{}).Run(wav,new(false,false),_=>{},CancellationToken.None);return IsolatorTests.TranscriptText(File.ReadAllText(result.TranscriptPath));}catch(InvalidDataException){return "";}} // no speech in this channel
        string rawText=await Transcribe("microphone",mic),cleanText=await Transcribe("microphone-echo-cancelled",cleaned),computerText=await Transcribe("computer-audio",computer);
        var report=new{file=Path.GetFileName(file),offset,duration=mic.Length/(double)Rate,processingSeconds=Math.Round(seconds,1),delays,
            microphoneWords=IsolatorTests.Words(rawText).Length,cleanedWords=IsolatorTests.Words(cleanText).Length,computerWords=IsolatorTests.Words(computerText).Length,
            repeatedEchoBefore=Math.Round(Shared(rawText,computerText),3),repeatedEchoAfter=Math.Round(Shared(cleanText,computerText),3)};
        File.WriteAllText(Path.Combine(folder,"echo-eval.json"),JsonSerializer.Serialize(new{report,rawText,cleanText,computerText},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine(JsonSerializer.Serialize(report));return 0;
    }
    // --echo-eval-synthetic <near.wav> <near.txt> <far.wav> <output folder>: a known meeting situation. The far end (played by the loudspeakers)
    // runs all the time; the near-end speaker talks from second 8 on (double talk). The microphone gets the near end plus the loudspeaker
    // echo (80 ms delay, room response, echo as loud as the near end) and a little noise. Word error rate of the microphone transcript against
    // the near-end text, with and without echo cancellation; far-end words in the microphone transcript count as insertions.
    internal static async Task<int> Synthetic(string[] args){
        string folder=Path.GetFullPath(args[3]);Directory.CreateDirectory(folder);string nearText=File.ReadAllText(args[1]);
        var near=Mono16k(args[0]);var farOnce=Mono16k(args[2]);int lead=Rate*8,n=lead+near.Length+Rate;
        var far=new float[n];for(int i=0;i<n;i++)far[i]=farOnce[i%farOnce.Length];
        double nearRms=Math.Sqrt(Energy(near)/near.Length),farRms=Math.Sqrt(Energy(farOnce)/farOnce.Length);
        var echo=Echo(far,1280,1.0,3);double echoRms=Math.Sqrt(Energy(echo)/echo.Length);for(int i=0;i<n;i++)echo[i]=(float)(echo[i]*nearRms/Math.Max(1e-9,echoRms));
        var noise=Babble(n,17,nearRms*.03);var mic=new float[n];for(int i=0;i<n;i++)mic[i]=(i>=lead&&i-lead<near.Length?near[i-lead]:0)+echo[i]+noise[i];
        var cleaned=Run(new EchoStage(),mic,far);
        var settings=new AppSettings{DataFolder=Path.Combine(folder,"transcripts"),SaveAudio=false,Speakers=false};settings.Summary.Enabled=false;settings.Normalize();
        async Task<string> Transcribe(string name,float[] audio){string wav=Path.Combine(folder,name+".wav");using(var w=new WaveFileWriter(wav,WaveFormat.CreateIeeeFloatWaveFormat(Rate,1)))w.WriteSamples(audio,0,audio.Length);var result=await new FileTranscriber(settings,_=>{}).Run(wav,new(false,false),_=>{},CancellationToken.None);return IsolatorTests.TranscriptText(File.ReadAllText(result.TranscriptPath));}
        var nearOnly=new float[n];for(int i=0;i<near.Length;i++)nearOnly[lead+i]=near[i]+noise[lead+i];
        string reference=await Transcribe("near-end only",nearOnly),raw=await Transcribe("microphone with echo",mic),clean=await Transcribe("microphone echo-cancelled",cleaned);
        var report=new{near=Path.GetFileName(args[0]),far=Path.GetFileName(args[2]),werNearOnly=Math.Round(IsolatorTests.WordErrorRate(nearText,reference),4),werWithEcho=Math.Round(IsolatorTests.WordErrorRate(nearText,raw),4),werEchoCancelled=Math.Round(IsolatorTests.WordErrorRate(nearText,clean),4),raw,clean};
        File.WriteAllText(Path.Combine(folder,"echo-eval-synthetic.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine(JsonSerializer.Serialize(new{report.near,report.far,report.werNearOnly,report.werWithEcho,report.werEchoCancelled}));return 0;
    }
    static float[] Mono16k(string file){
        string ffmpeg=ScreenVideo.FindEncoder()??throw new FileNotFoundException("ffmpeg");
        var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string a in new[]{"-hide_banner","-nostdin","-i",file,"-vn","-ac","1","-ar",Rate.ToString(),"-f","f32le","pipe:1"})info.ArgumentList.Add(a);
        using var p=Process.Start(info)!;p.ErrorDataReceived+=(_,_)=>{};p.BeginErrorReadLine();using var memory=new MemoryStream();p.StandardOutput.BaseStream.CopyTo(memory);p.WaitForExit();
        var bytes=memory.ToArray();var x=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,x,0,x.Length*4);return x;
    }
    // Share of word triples of the microphone transcript that also occur in the computer-audio transcript.
    internal static double Shared(string microphone,string computer){
        static HashSet<string> Triples(string t){var w=IsolatorTests.Words(t);var s=new HashSet<string>();for(int i=0;i+2<w.Length;i++)s.Add(w[i]+" "+w[i+1]+" "+w[i+2]);return s;}
        var m=Triples(microphone);if(m.Count==0)return 0;var c=Triples(computer);return m.Count(c.Contains)/(double)m.Count;
    }
    static (float[] Mic,float[] Computer) DecodeStereo(string file,double offset,double duration){
        string ffmpeg=ScreenVideo.FindEncoder()??throw new FileNotFoundException("ffmpeg");
        var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string a in new[]{"-hide_banner","-nostdin","-ss",offset.ToString(System.Globalization.CultureInfo.InvariantCulture),"-t",duration.ToString(System.Globalization.CultureInfo.InvariantCulture),"-i",file,"-vn","-ac","2","-ar",Rate.ToString(),"-f","f32le","pipe:1"})info.ArgumentList.Add(a);
        using var p=Process.Start(info)!;p.ErrorDataReceived+=(_,_)=>{};p.BeginErrorReadLine();using var memory=new MemoryStream();p.StandardOutput.BaseStream.CopyTo(memory);p.WaitForExit();
        var bytes=memory.ToArray();int frames=bytes.Length/8;var mic=new float[frames];var computer=new float[frames];
        for(int i=0;i<frames;i++){mic[i]=BitConverter.ToSingle(bytes,i*8);computer[i]=BitConverter.ToSingle(bytes,i*8+4);}
        return (mic,computer);
    }
}
