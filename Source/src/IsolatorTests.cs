using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NAudio.Wave;
namespace TkaScribe;

internal static class IsolatorTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    // Part of --test: the STFT/ISTFT pair reconstructs the signal exactly (a zero correction leaves the audio unchanged), the cross-fade
    // weights add up and the windowing covers the whole signal. Needs no model.
    internal static void Unit(){
        var random=new Random(7);var audio=new float[VoiceIsolator.Rate];for(int i=0;i<audio.Length;i++)audio[i]=(float)(Math.Sin(i*.031)*.4+(random.NextDouble()-.5)*.2);
        int frames=1+audio.Length/VoiceIsolator.Hop;var spec=VoiceIsolator.Stft(audio,frames);var back=VoiceIsolator.Istft(spec,frames,audio.Length);
        double error=0;for(int i=0;i<audio.Length;i++)error=Math.Max(error,Math.Abs(back[i]-audio[i]));
        Check(spec.Dimensions.ToArray().SequenceEqual(new[]{1,frames,VoiceIsolator.Bins,2})&&error<1e-4,$"STFT and inverse STFT reconstruct the audio (max error {error:E1})");
        int length=VoiceIsolator.WindowSamples;
        for(int i=0;i<VoiceIsolator.OverlapSamples;i+=997){float outgoing=VoiceIsolator.Fade(VoiceIsolator.StepSamples+i,length,true,true),incoming=VoiceIsolator.Fade(i,length,true,true);Check(Math.Abs(outgoing+incoming-1)<.001,"The cross-fade of two windows adds up to one");}
        Console.WriteLine("PASS: voice isolator STFT/ISTFT reconstruction and window cross-fade");
    }

    // --isolator-eval <model.onnx> <output folder> <case.wav> <case.txt> [...]: measures what voice isolation does to recognition.
    // Every case is mixed with pink noise, babble (the other cases) and reverberation plus noise at fixed SNRs, isolated, and each variant is
    // transcribed with the normal file transcription; word error rate against the known text and the isolation time are reported.
    internal static async Task<int> Eval(string[] args){
        string model=args[0],folder=Path.GetFullPath(args[1]);Directory.CreateDirectory(folder);
        var cases=new List<(string Name,float[] Audio,string Text)>();
        for(int i=2;i+1<args.Length;i+=2)cases.Add((Path.GetFileNameWithoutExtension(args[i]),Decode(args[i]),File.ReadAllText(args[i+1])));
        int threads=int.TryParse(Environment.GetEnvironmentVariable("TKA_ISOLATOR_THREADS"),out int t)?t:Math.Min(8,Environment.ProcessorCount);
        using var isolator=new VoiceIsolator(model,threads);var rows=new List<object>();var random=new Random(11);
        var settings=new AppSettings{DataFolder=Path.Combine(folder,"transcripts"),SaveAudio=false,Speakers=false};settings.Summary.Enabled=false;settings.Normalize();
        foreach(var c in cases){
            var others=cases.Where(o=>o.Name!=c.Name).Select(o=>o.Audio).ToList();
            var variants=new List<(string Name,float[] Audio)>{("clean",c.Audio)};
            foreach(double snr in new[]{5.0,0.0}){
                variants.Add(($"pink {snr:0} dB",Mix(c.Audio,Pink(c.Audio.Length,random),snr)));
                if(others.Count>0)variants.Add(($"babble {snr:0} dB",Mix(c.Audio,Babble(others,c.Audio.Length),snr)));
            }
            variants.Add(("reverb + pink 5 dB",Mix(Reverb(c.Audio,random),Pink(c.Audio.Length,random),5)));
            foreach(var v in variants){
                foreach(bool isolate in new[]{false,true}){
                    var audio=v.Audio;double isolationSeconds=0;
                    if(isolate){var watch=Stopwatch.StartNew();audio=isolator.Isolate(v.Audio);isolationSeconds=watch.Elapsed.TotalSeconds;}
                    string wav=Path.Combine(folder,$"{c.Name} - {v.Name}{(isolate?" - isolated":"")}.wav");Write(wav,audio);
                    var result=await new FileTranscriber(settings,_=>{}).Run(wav,new(false,false),_=>{},CancellationToken.None);
                    string text=TranscriptText(File.ReadAllText(result.TranscriptPath));double wer=WordErrorRate(c.Text,text);
                    double seconds=v.Audio.Length/(double)VoiceIsolator.Rate;
                    var row=new{@case=c.Name,variant=v.Name,isolated=isolate,wer=Math.Round(wer,4),audioSeconds=Math.Round(seconds,1),isolationSeconds=Math.Round(isolationSeconds,1),realTimeFactor=isolate?Math.Round(isolationSeconds/seconds,2):0,text};
                    rows.Add(row);Console.WriteLine(JsonSerializer.Serialize(row));
                }
            }
        }
        File.WriteAllText(Path.Combine(folder,"isolator-eval.json"),JsonSerializer.Serialize(new{model=Path.GetFileName(model),threads,recognition=settings.Recognition.SelectedModel,rows},new JsonSerializerOptions{WriteIndented=true}));
        return 0;
    }
    static float[] Decode(string file){
        string ffmpeg=ScreenVideo.FindEncoder()??throw new FileNotFoundException("ffmpeg");
        var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string a in new[]{"-hide_banner","-nostdin","-i",file,"-vn","-ac","1","-ar",VoiceIsolator.Rate.ToString(),"-f","f32le","pipe:1"})info.ArgumentList.Add(a);
        using var p=Process.Start(info)!;p.ErrorDataReceived+=(_,_)=>{};p.BeginErrorReadLine();using var memory=new MemoryStream();p.StandardOutput.BaseStream.CopyTo(memory);p.WaitForExit();
        var bytes=memory.ToArray();var samples=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,samples,0,samples.Length*4);return samples;
    }
    static void Write(string path,float[] audio){using var writer=new WaveFileWriter(path,WaveFormat.CreateIeeeFloatWaveFormat(VoiceIsolator.Rate,1));writer.WriteSamples(audio,0,audio.Length);}
    static double Rms(float[] x){double s=0;foreach(float v in x)s+=v*(double)v;return Math.Sqrt(s/Math.Max(1,x.Length));}
    // Speech plus noise scaled to the given signal-to-noise ratio; the sum is limited to avoid clipping.
    internal static float[] Mix(float[] speech,float[] noise,double snrDb){
        double gain=Rms(speech)/Math.Max(1e-9,Rms(noise))/Math.Pow(10,snrDb/20);var mixed=new float[speech.Length];double peak=0;
        for(int i=0;i<mixed.Length;i++){mixed[i]=(float)(speech[i]+gain*noise[i]);peak=Math.Max(peak,Math.Abs(mixed[i]));}
        if(peak>.98)for(int i=0;i<mixed.Length;i++)mixed[i]=(float)(mixed[i]*.98/peak);return mixed;
    }
    // Pink noise (Paul Kellet's filter).
    static float[] Pink(int n,Random r){var x=new float[n];double b0=0,b1=0,b2=0,b3=0,b4=0,b5=0,b6=0;
        for(int i=0;i<n;i++){double w=r.NextDouble()*2-1;b0=.99886*b0+w*.0555179;b1=.99332*b1+w*.0750759;b2=.96900*b2+w*.1538520;b3=.86650*b3+w*.3104856;b4=.55000*b4+w*.5329522;b5=-.7616*b5-w*.0168980;x[i]=(float)(b0+b1+b2+b3+b4+b5+b6+w*.5362);b6=w*.115926;}return x;}
    // Babble: the other speakers, shifted and looped, summed.
    static float[] Babble(List<float[]> others,int n){var x=new float[n];int k=0;foreach(var o in others){int shift=(k++*7919*13)%Math.Max(1,o.Length);for(int i=0;i<n;i++)x[i]+=o[(i+shift)%o.Length];}return x;}
    // Room reverberation: exponentially decaying noise impulse response (RT60 about 0.6 s), direct sound kept.
    static float[] Reverb(float[] x,Random r){
        int length=(int)(.6*VoiceIsolator.Rate);var ir=new float[length];ir[0]=1;for(int i=1;i<length;i++)ir[i]=(float)((r.NextDouble()*2-1)*.35*Math.Exp(-6.9*i/length));
        // FFT convolution in blocks would be faster; a direct sparse convolution over every 8th tap keeps this short and sufficient.
        var y=new float[x.Length];for(int j=0;j<length;j+=(j==0?1:8)){float h=ir[j]*(j==0?1:8);if(h==0)continue;for(int i=j;i<x.Length;i++)y[i]+=h*x[i-j];}
        double scale=Rms(x)/Math.Max(1e-9,Rms(y));for(int i=0;i<y.Length;i++)y[i]=(float)(y[i]*scale);return y;
    }
    // Transcript file body without header, time stamps and speaker lines.
    internal static string TranscriptText(string file)=>string.Join(" ",file.Split('\n').Skip(2).Where(l=>!Regex.IsMatch(l,@"^\[\d\d:\d\d:\d\d\]")).Select(l=>l.Trim()).Where(l=>l.Length>0));
    internal static string[] Words(string text)=>Regex.Replace(text.ToLowerInvariant(),@"[^\p{L}\p{N}\s]"," ").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
    internal static double WordErrorRate(string reference,string hypothesis){
        var r=Words(reference);var h=Words(hypothesis);if(r.Length==0)return h.Length==0?0:1;
        var d=new int[h.Length+1];for(int j=0;j<=h.Length;j++)d[j]=j;
        for(int i=1;i<=r.Length;i++){int previous=d[0];d[0]=i;for(int j=1;j<=h.Length;j++){int keep=d[j];d[j]=Math.Min(Math.Min(d[j]+1,d[j-1]+1),previous+(r[i-1]==h[j-1]?0:1));previous=keep;}}
        return (double)d[h.Length]/r.Length;
    }
}
