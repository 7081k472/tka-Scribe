using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace TkaScribe;

// Voice isolation (speech enhancement) before recognition: Inworld Voice Isolator v1, offline checkpoint, as the ONNX conversion
// mrfakename/voice-isolator-onnx (Apache-2.0). The network sees the STFT of 48 kHz mono audio (n_fft 2048, hop 480, periodic Hann,
// centred with reflect padding) and returns a complex correction spectrum; voice = audio + istft(correction). It was trained on
// 8 s windows, so long audio is processed in 8 s windows that overlap by 2 s and are cross-faded linearly.
// Runs on the CPU with ONNX Runtime. Used only by --isolator-eval: measured 2026-11-21 it did not improve Parakeet Ultra on noisy speech,
// made it worse in 7 of 15 disturbed variants and took about four times the audio length (see DEVELOPMENT.md), so the app does not offer it.
internal sealed class VoiceIsolator : IDisposable
{
    internal const int Rate=48000,FftSize=2048,Hop=480,Bins=FftSize/2+1;
    internal const int WindowSamples=8*Rate,OverlapSamples=2*Rate,StepSamples=WindowSamples-OverlapSamples;
    internal const string ModelFile="voice_isolator_offline.onnx";
    internal static string ModelPath=>Path.Combine(ModelStore.Folder,ModelFile);
    internal static bool Available=>File.Exists(ModelPath);
    static readonly double[] Window=Enumerable.Range(0,FftSize).Select(n=>.5-.5*Math.Cos(2*Math.PI*n/FftSize)).ToArray(); // periodic Hann
    readonly InferenceSession session;readonly string input;
    internal VoiceIsolator(string? model=null,int threads=4){
        var options=new SessionOptions{IntraOpNumThreads=Math.Max(1,threads),InterOpNumThreads=1,GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL,LogSeverityLevel=OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR};
        session=new InferenceSession(model??ModelPath,options);input=session.InputMetadata.Keys.First();
    }
    // One window (at most 8 s at 48 kHz): returns the isolated voice, same length.
    internal float[] IsolateWindow(ReadOnlySpan<float> audio){
        int length=audio.Length;if(length==0)return [];
        int frames=1+length/Hop;var spec=Stft(audio,frames);
        using var results=session.Run([NamedOnnxValue.CreateFromTensor(input,spec)]);
        var correction=results.First().AsTensor<float>();
        var voice=Istft(correction,frames,length);
        for(int i=0;i<length;i++)voice[i]+=audio[i];
        return voice;
    }
    // Whole signal in overlapping windows; the overlap is cross-faded linearly. progress gets the processed fraction.
    internal float[] Isolate(ReadOnlySpan<float> audio,Action<double>? progress=null,CancellationToken token=default){
        var output=new float[audio.Length];var weight=new float[audio.Length];
        for(int start=0;start<audio.Length;start+=StepSamples){
            token.ThrowIfCancellationRequested();
            int end=Math.Min(audio.Length,start+WindowSamples);var voice=IsolateWindow(audio[start..end]);
            for(int i=0;i<voice.Length;i++){float w=Fade(i,voice.Length,start>0,end<audio.Length);output[start+i]+=w*voice[i];weight[start+i]+=w;}
            progress?.Invoke((double)end/audio.Length);if(end==audio.Length)break;
        }
        for(int i=0;i<output.Length;i++)if(weight[i]>0)output[i]/=weight[i];
        return output;
    }
    // Linear ramps over the overlap at each side that has a neighbour; a small floor keeps the weight positive at the edges.
    internal static float Fade(int i,int length,bool fadeIn,bool fadeOut){
        float w=1;if(fadeIn&&i<OverlapSamples)w=Math.Min(w,(i+.5f)/OverlapSamples);
        if(fadeOut&&i>=length-OverlapSamples)w=Math.Min(w,(length-i-.5f)/OverlapSamples);return w;
    }
    internal static DenseTensor<float> Stft(ReadOnlySpan<float> audio,int frames){
        int pad=FftSize/2,length=audio.Length;var tensor=new DenseTensor<float>([1,frames,Bins,2]);var re=new double[FftSize];var im=new double[FftSize];
        for(int t=0;t<frames;t++){
            for(int n=0;n<FftSize;n++){re[n]=Reflect(audio,t*Hop+n-pad,length)*Window[n];im[n]=0;}
            Fft(re,im,false);
            for(int k=0;k<Bins;k++){tensor[0,t,k,0]=(float)re[k];tensor[0,t,k,1]=(float)im[k];}
        }
        return tensor;
    }
    // torch.istft(center=True, length): overlap-add of windowed inverse FFTs divided by the summed squared window.
    internal static float[] Istft(Tensor<float> spec,int frames,int length){
        int pad=FftSize/2,total=FftSize+Hop*(frames-1);var sum=new double[total];var norm=new double[total];var re=new double[FftSize];var im=new double[FftSize];
        for(int t=0;t<frames;t++){
            for(int k=0;k<Bins;k++){re[k]=spec[0,t,k,0];im[k]=spec[0,t,k,1];}
            for(int k=1;k<FftSize/2;k++){re[FftSize-k]=re[k];im[FftSize-k]=-im[k];}
            im[0]=0;im[FftSize/2]=0;Fft(re,im,true);
            for(int n=0;n<FftSize;n++){int at=t*Hop+n;sum[at]+=re[n]/FftSize*Window[n];norm[at]+=Window[n]*Window[n];}
        }
        var output=new float[length];
        for(int i=0;i<length;i++){int at=i+pad;output[i]=at<total&&norm[at]>1e-11?(float)(sum[at]/norm[at]):0f;}
        return output;
    }
    static float Reflect(ReadOnlySpan<float> x,int i,int n){
        if(n==1)return x[0];
        while(i<0||i>=n){if(i<0)i=-i;if(i>=n)i=2*(n-1)-i;}
        return x[i];
    }
    // In-place iterative radix-2 FFT; inverse=true uses the conjugate twiddles (scaling is left to the caller).
    internal static void Fft(double[] re,double[] im,bool inverse){
        int n=re.Length;
        for(int i=1,j=0;i<n;i++){int bit=n>>1;for(;(j&bit)!=0;bit>>=1)j^=bit;j^=bit;if(i<j){(re[i],re[j])=(re[j],re[i]);(im[i],im[j])=(im[j],im[i]);}}
        for(int len=2;len<=n;len<<=1){
            double angle=(inverse?2:-2)*Math.PI/len,wr=Math.Cos(angle),wi=Math.Sin(angle);
            for(int i=0;i<n;i+=len){double cr=1,ci=0;
                for(int k=0;k<len/2;k++){int a=i+k,b=a+len/2;double xr=re[b]*cr-im[b]*ci,xi=re[b]*ci+im[b]*cr;re[b]=re[a]-xr;im[b]=im[a]-xi;re[a]+=xr;im[a]+=xi;double nr=cr*wr-ci*wi;ci=cr*wi+ci*wr;cr=nr;}
            }
        }
    }
    public void Dispose()=>session.Dispose();
}
