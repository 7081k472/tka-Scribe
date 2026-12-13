namespace TkaScribe;

// Acoustic echo cancellation for the microphone channel: what the loudspeakers play (the computer-audio channel, captured as loopback)
// reaches the microphone again and was recognised a second time as microphone speech. The reference is the loopback signal at the
// same time stamps. Three parts:
//  - DelayEstimator: GCC-PHAT between microphone and reference once a second finds the bulk delay (render buffer, Bluetooth, room);
//    a new delay is taken over only after three agreeing estimates.
//  - two partitioned frequency-domain adaptive filters (block NLMS, 16 ms blocks, 16 partitions = 256 ms echo tail after the bulk delay):
//    a background filter adapts all the time, the foreground filter produces the output and takes over the background coefficients
//    only while they cancel better; when the background diverges (someone speaks during playback) it is reset to the foreground.
//    This two-filter scheme (as in Speex MDF) needs no double-talk detector and never removes speech that is not in the reference.
//  - no non-linear residual suppression: it distorts speech and recognition (see the voice isolator measurement in DEVELOPMENT.md).
// 16 kHz mono floats. Not thread-safe: one instance per recording.
internal sealed class EchoCanceller
{
    internal const int Block=256,Fft=512,Partitions=16,Rate=16000;
    // Step size of the background filter. The normalisation uses the reference power of all partitions together, so the effective step per
    // partition is Mu/Partitions; tests may change it (LIVE_TRANSCRIPT_ECHO_MU) to compare convergence.
    internal static double Mu=double.TryParse(Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_ECHO_MU"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double mu)&&mu>0&&mu<2?mu:.8; // 0.8: measured 2026-11-22 faster than 0.35 and stable (EchoTests)
    const double Epsilon=1e-6,ActiveReference=1e-6;
    readonly double[][] fgRe=Matrix(),fgIm=Matrix(),bgRe=Matrix(),bgIm=Matrix(); // filter weights per partition and bin
    readonly double[][] xRe=Matrix(),xIm=Matrix(); // spectra of the last Partitions reference blocks (ring)
    readonly double[] previousReference=new double[Block];int head;
    double fgError=1,bgError=1;int blocks;
    internal int DelaySamples {get;private set;}
    internal readonly DelayEstimator Delay=new();
    internal long ProcessedBlocks=>blocks;
    // Echo return loss enhancement of the last second while the reference was active, in dB (diagnostics and tests).
    internal double RecentErleDb {get;private set;}
    double erleIn,erleOut;
    static double[][] Matrix(){var m=new double[Partitions][];for(int i=0;i<Partitions;i++)m[i]=new double[Fft/2+1];return m;}
    // One block: microphone samples and the reference samples at the same time (before the bulk delay is applied). Returns the cleaned block.
    // The caller supplies the reference DelaySamples earlier: see ReferenceOffset.
    internal float[] ProcessBlock(ReadOnlySpan<float> microphone,ReadOnlySpan<float> reference){
        if(microphone.Length!=Block||reference.Length!=Block)throw new ArgumentException("block length");
        blocks++;
        // Spectrum of [previous reference block, this block] goes to the front of the ring.
        head=(head+Partitions-1)%Partitions;var re=new double[Fft];var im=new double[Fft];double energy=0;
        for(int i=0;i<Block;i++){re[i]=previousReference[i];re[Block+i]=reference[i];previousReference[i]=reference[i];energy+=reference[i]*(double)reference[i];}
        VoiceIsolator.Fft(re,im,false);for(int k=0;k<=Fft/2;k++){xRe[head][k]=re[k];xIm[head][k]=im[k];}
        bool active=energy/Block>ActiveReference;
        var fg=Estimate(fgRe,fgIm);var bg=Estimate(bgRe,bgIm);
        var output=new float[Block];var bgErr=new double[Block];double eFg=0,eBg=0,eMic=0;
        for(int i=0;i<Block;i++){double d=microphone[i];double ef=d-fg[i],eb=d-bg[i];output[i]=(float)Math.Clamp(ef,-1,1);bgErr[i]=eb;eFg+=ef*ef;eBg+=eb*eb;eMic+=d*d;}
        if(active){
            fgError=.9*fgError+.1*eFg;bgError=.9*bgError+.1*eBg;
            // The background takes over when it clearly cancels more; a diverged background is reset to the foreground.
            if(bgError<.8*fgError&&eBg<eMic){Copy(bgRe,fgRe);Copy(bgIm,fgIm);fgError=bgError;}
            else if(bgError>4*fgError&&blocks>50){Copy(fgRe,bgRe);Copy(fgIm,bgIm);bgError=fgError;}
            Adapt(bgErr);
            erleIn=.97*erleIn+.03*eMic;erleOut=.97*erleOut+.03*eFg;RecentErleDb=10*Math.Log10((erleIn+1e-12)/(erleOut+1e-12));
        }
        return output;
    }
    // Echo estimate y = last block of IFFT(sum_p W_p X_{n-p}).
    double[] Estimate(double[][] wRe,double[][] wIm){
        var re=new double[Fft];var im=new double[Fft];
        for(int p=0;p<Partitions;p++){int x=(head+p)%Partitions;for(int k=0;k<=Fft/2;k++){re[k]+=wRe[p][k]*xRe[x][k]-wIm[p][k]*xIm[x][k];im[k]+=wRe[p][k]*xIm[x][k]+wIm[p][k]*xRe[x][k];}}
        Mirror(re,im);VoiceIsolator.Fft(re,im,true);
        var y=new double[Block];for(int i=0;i<Block;i++)y[i]=re[Block+i]/Fft;return y;
    }
    // Normalised block LMS with the gradient constraint (overlap-save: the impulse response of each partition stays Block taps long).
    void Adapt(double[] error){
        var eRe=new double[Fft];var eIm=new double[Fft];for(int i=0;i<Block;i++)eRe[Block+i]=error[i];VoiceIsolator.Fft(eRe,eIm,false);
        var power=new double[Fft/2+1];for(int p=0;p<Partitions;p++)for(int k=0;k<=Fft/2;k++)power[k]+=xRe[p][k]*xRe[p][k]+xIm[p][k]*xIm[p][k];
        double floor=power.Average()*.01+Epsilon;
        for(int p=0;p<Partitions;p++){
            int x=(head+p)%Partitions;var gRe=new double[Fft];var gIm=new double[Fft];
            for(int k=0;k<=Fft/2;k++){double scale=Mu/(power[k]+floor);gRe[k]=scale*(xRe[x][k]*eRe[k]+xIm[x][k]*eIm[k]);gIm[k]=scale*(xRe[x][k]*eIm[k]-xIm[x][k]*eRe[k]);}
            Mirror(gRe,gIm);VoiceIsolator.Fft(gRe,gIm,true);
            for(int i=0;i<Fft;i++){gRe[i]=i<Block?gRe[i]/Fft:0;gIm[i]=0;}
            VoiceIsolator.Fft(gRe,gIm,false);for(int k=0;k<=Fft/2;k++){bgRe[p][k]+=gRe[k];bgIm[p][k]+=gIm[k];}
        }
    }
    static void Mirror(double[] re,double[] im){im[0]=0;im[Fft/2]=0;for(int k=1;k<Fft/2;k++){re[Fft-k]=re[k];im[Fft-k]=-im[k];}}
    static void Copy(double[][] from,double[][] to){for(int p=0;p<Partitions;p++)Array.Copy(from[p],to[p],from[p].Length);}
    internal void Reset(){foreach(var m in new[]{fgRe,fgIm,bgRe,bgIm,xRe,xIm})foreach(var row in m)Array.Clear(row);Array.Clear(previousReference);fgError=bgError=1;erleIn=erleOut=0;RecentErleDb=0;}
    // The bulk delay changed: the filters belong to the old alignment.
    internal void SetDelay(int samples){if(samples==DelaySamples)return;DelaySamples=samples;Reset();}
}

// Streaming stage for a recording: the reference (computer audio) is added by its position on the 16 kHz timeline as it is captured;
// microphone frames are cleaned in order. The output lags the input by one block (16 ms) and has the same length as the input.
// Reference that was not captured (silence: WASAPI loopback delivers no packets) counts as zero. Keeps 60 s of reference, so a
// recognition backlog does not matter as long as the microphone is processed at capture time.
internal sealed class EchoStage
{
    const int History=60*EchoCanceller.Rate,MicHistory=2*EchoCanceller.Rate+DelayEstimator.Window;
    readonly float[] reference=new float[History],micRaw=new float[MicHistory];readonly bool[] present=new bool[History];
    readonly EchoCanceller canceller=new();readonly List<float> pendingIn=new();readonly Queue<float> pendingOut=new(Enumerable.Repeat(0f,EchoCanceller.Block));
    long micNext=-1,referenceEnd=-1,lastEstimate;
    internal EchoCanceller Canceller=>canceller;
    internal long ReferenceEnd=>referenceEnd;
    internal int? DelaySamples=>canceller.Delay.Current;
    internal void AddReference(long start,ReadOnlySpan<float> samples){
        for(int i=0;i<samples.Length;i++){long at=start+i;if(at<0)continue;int slot=(int)(at%History);reference[slot]=samples[i];present[slot]=true;}
        referenceEnd=Math.Max(referenceEnd,start+samples.Length);
    }
    float Reference(long at){if(at<0||at<referenceEnd-History||at>=referenceEnd)return 0;int slot=(int)(at%History);return present[slot]?reference[slot]:0;}
    // A gap in the microphone timeline: the filter is kept (same room), the block alignment starts again.
    internal void Restart(){pendingIn.Clear();micNext=-1;}
    internal float[] Process(long start,float[] samples){
        if(micNext!=start){pendingIn.Clear();micNext=start;}
        for(int i=0;i<samples.Length;i++){long at=start+i;micRaw[(int)(at%MicHistory)]=samples[i];}
        pendingIn.AddRange(samples);long blockStart=start+samples.Length-pendingIn.Count;
        var mic=new float[EchoCanceller.Block];var refBlock=new float[EchoCanceller.Block];
        while(pendingIn.Count>=EchoCanceller.Block){
            int delay=canceller.DelaySamples;
            for(int i=0;i<EchoCanceller.Block;i++){mic[i]=pendingIn[i];refBlock[i]=Reference(blockStart+i-delay);}
            pendingIn.RemoveRange(0,EchoCanceller.Block);
            foreach(float v in canceller.ProcessBlock(mic,refBlock))pendingOut.Enqueue(v);
            blockStart+=EchoCanceller.Block;
            if(blockStart-lastEstimate>=EchoCanceller.Rate&&blockStart>=DelayEstimator.Window+DelayEstimator.MaxDelay){lastEstimate=blockStart;Estimate(blockStart);}
        }
        micNext=start+samples.Length;
        var output=new float[samples.Length];for(int i=0;i<output.Length;i++)output[i]=pendingOut.Count>0?pendingOut.Dequeue():0;return output;
    }
    void Estimate(long end){
        long t=end-DelayEstimator.Window;var m=new float[DelayEstimator.Window];var r=new float[DelayEstimator.Window+DelayEstimator.MaxDelay];
        for(int i=0;i<m.Length;i++)m[i]=micRaw[(int)((t+i)%MicHistory)];
        for(int i=0;i<r.Length;i++)r[i]=Reference(t-DelayEstimator.MaxDelay+i);
        // The filter itself covers 256 ms: a short delay (most built-in speakers) needs no shift, and shifting would reset a filter that has
        // already converged. Only a long delay (Bluetooth, external DSP) moves the reference.
        if(canceller.Delay.Update(m,r) is int delay)canceller.SetDelay(delay+DelayEstimator.Margin>=BulkThreshold?delay:0);
    }
    internal const int BulkThreshold=2048; // 128 ms
    // Shift actually applied to the reference (0 for short delays).
    internal int AppliedDelay=>canceller.DelaySamples;
}

// Bulk delay between the reference (loopback) and its echo in the microphone, by GCC-PHAT over one-second windows.
internal sealed class DelayEstimator
{
    internal const int Window=16384,MaxDelay=12000; // about 1 s analysed, up to 750 ms delay
    // Margin: the filter starts this many samples before the found peak so the onset of the echo path is inside the filter.
    internal const int Margin=64;
    readonly List<int> candidates=new();
    internal int? Current {get;private set;}
    internal double LastConfidence {get;private set;}
    // Returns the delay to use (samples, already reduced by Margin) once three windows in a row agreed within 2 ms.
    internal int? Update(ReadOnlySpan<float> microphone,ReadOnlySpan<float> reference){
        if(microphone.Length<Window||reference.Length<Window+MaxDelay)return Current;
        int n=1;while(n<2*(Window+MaxDelay))n<<=1;
        var mRe=new double[n];var mIm=new double[n];var rRe=new double[n];var rIm=new double[n];
        // reference covers [t - MaxDelay, t + Window), microphone covers [t, t + Window)
        double me=0,re=0;for(int i=0;i<Window;i++){mRe[i]=microphone[i];me+=microphone[i]*(double)microphone[i];}
        for(int i=0;i<Window+MaxDelay;i++){rRe[i]=reference[i];re+=reference[i]*(double)reference[i];}
        if(me/Window<1e-7||re/(Window+MaxDelay)<1e-7){LastConfidence=0;return Current;}
        VoiceIsolator.Fft(mRe,mIm,false);VoiceIsolator.Fft(rRe,rIm,false);
        // conj(M)·R, phase only (PHAT); its inverse transform at s is sum_i m[i]·r[i+s].
        for(int k=0;k<n;k++){double cr=mRe[k]*rRe[k]+mIm[k]*rIm[k],ci=mRe[k]*rIm[k]-mIm[k]*rRe[k];double mag=Math.Sqrt(cr*cr+ci*ci)+1e-12;mRe[k]=cr/mag;mIm[k]=ci/mag;}
        VoiceIsolator.Fft(mRe,mIm,true);
        // Reference index j is time t - MaxDelay + j, so an echo delayed by d samples peaks at s = MaxDelay - d.
        int best=-1;double peak=0,sum=0;int count=0;
        for(int d=0;d<=MaxDelay;d++){double v=mRe[MaxDelay-d]/n;sum+=Math.Abs(v);count++;if(v>peak){peak=v;best=d;}}
        double mean=sum/count;LastConfidence=mean>0?peak/mean:0;
        if(best<0||LastConfidence<8){candidates.Clear();return Current;}
        candidates.Add(best);if(candidates.Count>3)candidates.RemoveAt(0);
        if(candidates.Count==3&&candidates.Max()-candidates.Min()<=32){int found=(int)candidates.Average();if(Current==null||Math.Abs(found-Current.Value-Margin)>48)Current=Math.Max(0,found-Margin);}
        return Current;
    }
}
