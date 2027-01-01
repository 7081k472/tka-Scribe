using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TkaScribe;

// Qwen3-ASR 1.7B runs in the llama.cpp runtime of the summary (Program/Summary/llama-server.exe) with its audio projector (--mmproj).
// The service listens only on 127.0.0.1 with a random access key; no cloud call, no recordings on disk.
// Checked with the real weights on 2026-11-16 (short German/English samples); QwenAsrTests uses a simulated server so it runs without the 2.5 GB download.
internal sealed class QwenAsrClient(HttpClient http) : IDisposable
{
    // Qwen3-ASR may answer "language German<asr_text>Text"; only the text after the tag is the transcript.
    static readonly Regex Tag=new(@"^\s*language\s+[^<]*<asr_text>",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string CleanText(string text){
        string result=Tag.Replace(text??"","");int open=result.IndexOf("<asr_text>",StringComparison.Ordinal);if(open>=0)result=result[(open+10)..];
        return WhisperSpeech.Clean(result.Replace("<|im_end|>","").Replace("</asr_text>","").Trim());
    }
    internal async Task<string> TranscribeAsync(float[] audio){
        using var content=new MultipartFormDataContent();
        var wave=new ByteArrayContent(WhisperTranslation.Wave(audio));wave.Headers.ContentType=new MediaTypeHeaderValue("audio/wav");content.Add(wave,"file","speech.wav");
        content.Add(new StringContent("qwen3-asr"),"model");content.Add(new StringContent("json"),"response_format");content.Add(new StringContent("0"),"temperature");
        using var response=await http.PostAsync("v1/audio/transcriptions",content);response.EnsureSuccessStatusCode();
        using var data=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return CleanText(data.RootElement.GetProperty("text").GetString()??"");
    }
    public void Dispose()=>http.Dispose();
}

internal sealed class QwenAsrTranscription : IDisposable
{
    readonly Process process;ProcessJob? job;readonly HttpClient http;readonly QwenAsrClient client;readonly Task stdout,stderr;readonly WhisperVad? vad;
    // GPU (Vulkan runtime) or CPU, as chosen in Settings; an automatic GPU start that fails is repeated on the CPU.
    internal static QwenAsrTranscription Create(string model,WhisperOptions options,string? backend){
        // measured by Acceleration.Select before the recognizer starts
        var plan=LlamaAcceleration.Plan(backend,model,LlamaWork.Speech,options.CpuThreads>0?options.CpuThreads:4);
        try{return new(model,options,plan);}
        catch(Exception) when(Compute.CanFallBack(backend,plan)){return new(model,options,Compute.CpuPlan);}
    }
    internal string Device {get;}
    QwenAsrTranscription(string model,WhisperOptions options,Compute.LlamaPlan plan){
        Device=plan.Label;
        var package=ModelStore.Get("qwen3-asr");string projector=Path.Combine(Path.GetDirectoryName(model)!,package.Files[1].Name),runtime=plan.Exe;
        if(!File.Exists(projector)||!File.Exists(runtime))throw new FileNotFoundException(File.Exists(runtime)?"The Qwen3-ASR audio projector is not installed. Download the model again in Settings › Models.":"Local llama.cpp runtime is missing. Extract the complete portable package.");
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var info=new ProcessStartInfo(runtime){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(runtime)!};
        info.Environment["LLAMA_API_KEY"]=key;
        int threads=options.CpuThreads>0?options.CpuThreads:4;
        // Relative paths keep Unicode portable roots out of the native argv.
        foreach(string arg in new[]{"-m",Path.GetRelativePath(info.WorkingDirectory,model),"--mmproj",Path.GetRelativePath(info.WorkingDirectory,projector),"--host","127.0.0.1","--port",port.ToString(CultureInfo.InvariantCulture),"-c","4096","-t",threads.ToString(CultureInfo.InvariantCulture),"-tb",threads.ToString(CultureInfo.InvariantCulture),"-np","1","--no-webui","--no-slots","--log-disable"})info.ArgumentList.Add(arg);plan.Apply(info);
        process=Process.Start(info)??throw new IOException("Could not start the local Qwen3-ASR runtime.");
        stdout=Task.Run(async()=>{while(await process.StandardOutput.ReadLineAsync()!=null){}});stderr=Task.Run(async()=>{while(await process.StandardError.ReadLineAsync()!=null){}});
        http=LocalHttp.Create($"http://127.0.0.1:{port}/",TimeSpan.FromMinutes(15));
        http.DefaultRequestHeaders.Authorization=new("Bearer",key);client=new(http);
        try{job=new ProcessJob(process);vad=new WhisperVad();WaitReady().GetAwaiter().GetResult();}catch{Dispose();throw;}
    }
    async Task WaitReady(){
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed<TimeSpan.FromMinutes(3)){
            if(process.HasExited)throw new IOException("Qwen3-ASR runtime stopped while loading the model (exit "+process.ExitCode+").");
            try{using var response=await http.GetAsync("health");if(response.IsSuccessStatusCode)return;}catch(HttpRequestException){}
            await Task.Delay(200);
        }
        throw new TimeoutException("Qwen3-ASR model initialization timed out.");
    }
    // One event per chunk: the model returns no word times, so the whole (speech-trimmed) range gets the text.
    internal List<(double Start,double End,string Text)> Translate(float[] audio){
        double offset=0;
        if(vad!=null){var range=vad.SpeechRange(audio);if(range==null)return [];offset=range.Value.Start/16.0;audio=audio[range.Value.Start..range.Value.End];}
        string text=client.TranscribeAsync(audio).GetAwaiter().GetResult();
        return text.Length==0?[]:[(offset,offset+audio.Length/16.0,text)];
    }
    public void Dispose(){vad?.Dispose();client.Dispose();if(!process.HasExited)process.Kill(true);process.WaitForExit(5000);job?.Dispose();process.Dispose();}
}
