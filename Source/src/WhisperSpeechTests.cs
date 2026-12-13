using System.Text.Json;
using NAudio.Wave;
namespace TkaScribe;

internal static class WhisperSpeechTests
{
    static float[] Load(string path,int channel=0){
        using var input=new AudioFileReader(path);var samples=new List<float>();var buffer=new float[input.WaveFormat.SampleRate*input.WaveFormat.Channels];int count;
        while((count=input.Read(buffer.AsSpan()))>0)for(int i=channel;i<count;i+=input.WaveFormat.Channels)samples.Add(buffer[i]);
        var resampler=new Resampler(input.WaveFormat.SampleRate);return resampler.Push(samples.ToArray()).Concat(resampler.Finish()).ToArray();
    }
    internal static int Repetition(string path,string id,int second,int duration){
        var mic=new AudioPreprocessor().Process(Load(path));var evidence=new List<object>();int detected=0;
        using var original=new WhisperTranslation(Models.PathFor(id),new(){CpuThreads=4},"vulkan",qualityFiltering:false);
        using var corrected=new WhisperTranslation(Models.PathFor(id),new(){CpuThreads=4},"vulkan");
        for(int start=Math.Max(0,second-4);start<=second+4;start+=2){
            var clip=mic[(start*16000)..Math.Min(mic.Length,(start+duration)*16000)];
            var before=original.Translate(clip);bool bad=WhisperQuality.Suspicious(before,duration);if(bad)detected++;
            int retries=corrected.RetryCount,rejected=corrected.RejectedCount;var after=corrected.Translate(clip);
            if(WhisperQuality.Suspicious(after,duration)||(bad&&WhisperQuality.RepeatsFailedLoop(before,after)))throw new Exception("Repetition survived the quality gate");
            evidence.Add(new{start,beforeCharacters=before.Sum(w=>w.Text.Length),beforeLoop=bad,afterCharacters=after.Sum(w=>w.Text.Length),retries=corrected.RetryCount-retries,rejected=corrected.RejectedCount-rejected});
        }
        if(detected==0)throw new Exception("Private regression did not reproduce a failure");
        Console.WriteLine(JsonSerializer.Serialize(new{model=id,evidence,meetingTextLogged=false,audioWritten=false}));return 0;
    }
    internal static async Task<int> Run(string? privateRecording=null){
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        string backend=Acceleration.GpuAvailable("whisper-base")?"vulkan":"cpu";
        var random=new Random(378);var noise=new Dictionary<string,float[]>{
            ["silence"]=new float[64000],
            ["white_noise_above_old_gate"]=Enumerable.Range(0,64000).Select(_=>(float)((random.NextDouble()*2-1)*.012)).ToArray(),
            ["hum_above_old_gate"]=Enumerable.Range(0,64000).Select(i=>(float)(.025*Math.Sin(2*Math.PI*50*i/16000))).ToArray(),
            ["isolated_clicks"]=Enumerable.Range(0,64000).Select(i=>i%8000==0?.2f:0).ToArray()
        };
        var models=new List<object>();
        foreach(string id in new[]{"whisper-base","whisper"}){
            using var translator=new WhisperTranslation(Models.PathFor(id),new(){CpuThreads=4},backend);
            await translator.VerifyPrivateRoutes();
            foreach(var pair in noise)Check(translator.Translate(pair.Value).Count==0,id+" must reject "+pair.Key);
            var english=Acceleration.Sample();var words=translator.Translate(english);
            Check(string.Join(" ",words.Select(x=>x.Text)).Contains("Monday",StringComparison.OrdinalIgnoreCase),id+" retains actual speech");
            Check(string.Join(" ",translator.Translate(english.Select(x=>x*.1f).ToArray()).Select(x=>x.Text)).Contains("Monday",StringComparison.OrdinalIgnoreCase),id+" retains quieter speech");
            Check(translator.Translate(noise["hum_above_old_gate"]).Count==0,id+" never repeats prior speech on following noise");
            var padded=new float[32000].Concat(english).Concat(new float[32000]).ToArray();var aligned=translator.Translate(padded);
            Check(aligned.Count>0&&aligned.Min(w=>w.Start)>=1500&&aligned.Max(w=>w.End)<=padded.Length/16.0,id+" VAD preserves original audio timestamps after leading silence");
            // The optional fixture is supplied separately by the developer, not
            // inferred from any user recording or shipped as private media.
            string? supplied=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_SYNTHETIC_OUTRO");
            if(supplied!=null){var outro=translator.Translate(Load(supplied));Check(string.Join(" ",outro.Select(x=>x.Text)).Contains("Thank you for watching",StringComparison.OrdinalIgnoreCase),id+" must retain a genuinely spoken outro");}
            models.Add(new{model=id,backend,privateRoutesVerified=true,syntheticNoiseCases=noise.Count,noiseRejected=true,speechRetained=true,quietSpeechRetained=true,staleSpeechRejected=true,originalTimeMapping=true,spokenOutroRetained=supplied!=null});
        }
        object? privateEvidence=null;
        if(privateRecording!=null){
            // Examine only the left microphone channel around the displayed
            // timestamps. Neither its PCM nor recognized meeting text is saved.
            var mic=Load(privateRecording);int before=0,after=0;var rms=new List<double>();
            using(var original=new WhisperTranslation(Models.PathFor("whisper-base"),new(){CpuThreads=4},backend,speechDetection:false)){
                foreach(int second in new[]{16,20,24}){var clip=mic[(second*16000)..Math.Min(mic.Length,(second+4)*16000)];rms.Add(Math.Sqrt(clip.Sum(x=>(double)x*x)/clip.Length));before+=original.Translate(clip).Count(w=>w.Text.Contains("thank you for watching",StringComparison.OrdinalIgnoreCase));}
            }
            using(var filtered=new WhisperTranslation(Models.PathFor("whisper-base"),new(){CpuThreads=4},backend)){
                foreach(int second in new[]{16,20,24}){var clip=mic[(second*16000)..Math.Min(mic.Length,(second+4)*16000)];after+=filtered.Translate(clip).Count;}
            }
            privateEvidence=new{microphoneClips=3,rms,beforeOutros=before,afterSegments=after,meetingTextLogged=false,audioWritten=false};
        }
        Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,test="whisper_neural_speech_gate",models,privateEvidence}));await Task.CompletedTask;return 0;
    }
}
