using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace TkaScribe;

// whisper.cpp stays in its own process/DLL directory. No network service
// outside loopback, no cloud calls and no temporary recordings on disk.
internal sealed class WhisperTranslation : IDisposable
{
    readonly Process process;
    ProcessJob? job;
    readonly HttpClient http;
    readonly Task stdout,stderr;readonly WhisperVad? vad;readonly bool qualityFiltering,translate;
    internal int RetryCount {get;private set;}
    internal int RejectedCount {get;private set;}
    internal WhisperTranslation(string model,WhisperOptions options,string? backend=null,bool speechDetection=true,bool qualityFiltering=true,bool translate=true){
        this.qualityFiltering=qualityFiltering;this.translate=translate;
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        string requestPath="/"+Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        http=LocalHttp.Create($"http://127.0.0.1:{port}{requestPath}/",TimeSpan.FromMinutes(15));
        bool gpu=(backend??Acceleration.CurrentBackend)=="vulkan";
        var exe=Path.Combine(gpu?Acceleration.GpuDirectory("whisper"):Path.Combine(AppContext.BaseDirectory,"Whisper"),"whisper-server.exe");
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(exe)!};
        // Native Windows argv may use an ANSI code page. Keep the model argument
        // relative to the runtime so a Unicode portable root never enters argv.
        foreach(var arg in new[]{"-m",Path.GetRelativePath(info.WorkingDirectory,model),"--host","127.0.0.1","--port",port.ToString(CultureInfo.InvariantCulture),"-l","auto","-t",(options.CpuThreads>0?options.CpuThreads:4).ToString(CultureInfo.InvariantCulture),"-bo","1","-bs","1"})info.ArgumentList.Add(arg);
        info.ArgumentList.Add("--request-path");info.ArgumentList.Add(requestPath);if(translate)info.ArgumentList.Add("-tr");
        if(!gpu)info.ArgumentList.Add("-ng");
        process=Process.Start(info)??throw new IOException("Could not start local Whisper runtime");
        // Drain diagnostics without retaining speech or native transcript output.
        stdout=Drain(process.StandardOutput);stderr=Drain(process.StandardError);
        try{job=new ProcessJob(process);vad=speechDetection?new WhisperVad():null;WaitReady().GetAwaiter().GetResult();}catch{Dispose();throw;}
    }
    static async Task Drain(StreamReader reader){while(await reader.ReadLineAsync() is {} line){if(line.StartsWith("whisper_backend_init_gpu:",StringComparison.Ordinal)&&line.Contains("using Vulkan",StringComparison.OrdinalIgnoreCase))Console.Error.WriteLine(line);}}
    async Task WaitReady(){
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed<TimeSpan.FromMinutes(2)){
            if(process.HasExited)throw new IOException("Whisper runtime stopped while loading the model (exit "+process.ExitCode+").");
            try{using var response=await http.GetAsync("health");if(response.IsSuccessStatusCode)return;}catch(HttpRequestException){}
            await Task.Delay(100);
        }
        throw new TimeoutException("Whisper model initialization timed out.");
    }
    internal async Task VerifyPrivateRoutes(){
        foreach(string route in new[]{"/health","/load","/inference"}){
            using var request=new HttpRequestMessage(route=="/health"?HttpMethod.Get:HttpMethod.Post,route);
            using var response=await http.SendAsync(request);
            if(response.StatusCode!=HttpStatusCode.NotFound)throw new InvalidDataException("Unprotected Whisper route is reachable: "+route);
        }
    }
    internal static byte[] Wave(float[] audio){
        using var memory=new MemoryStream();using var writer=new BinaryWriter(memory,Encoding.ASCII,true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+audio.Length*2);writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);writer.Write((short)2);writer.Write((short)16);writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(audio.Length*2);
        foreach(float value in audio)writer.Write((short)Math.Clamp((int)(value*32767),short.MinValue,short.MaxValue));return memory.ToArray();
    }
    internal List<(double Start,double End,string Text)> Translate(float[] audio)=>TranslateAsync(audio).GetAwaiter().GetResult();
    async Task<List<(double Start,double End,string Text)>> TranslateAsync(float[] audio){
        double offset=0;
        if(vad!=null){var range=vad.SpeechRange(audio);if(range==null)return [];offset=range.Value.Start/16.0;audio=audio[range.Value.Start..range.Value.End];}
        var first=await Decode(audio,1);
        if(qualityFiltering&&WhisperQuality.Suspicious(first,audio.Length/16000.0)){
            // The fast greedy decoder can loop on ambiguous sound even after
            // VAD. Retry once with deterministic beam search; never publish a
            // known failed decode or repeatedly retry a bad microphone window.
            var failed=first;RetryCount++;first=await Decode(audio,5);
            if(WhisperQuality.Suspicious(first,audio.Length/16000.0)||WhisperQuality.RepeatsFailedLoop(failed,first)){RejectedCount++;return [];}
        }
        return first.Select(w=>(w.Start+offset,w.End+offset,w.Text)).ToList();
    }
    async Task<List<(double Start,double End,string Text)>> Decode(float[] audio,int beam){
        using var content=new MultipartFormDataContent();
        // File parts are required even for text parameters by the pinned server.
        void Field(string name,string value)=>content.Add(new StringContent(value),name,name+".txt");
        Field("translate",translate?"true":"false");Field("language","auto");Field("response_format","verbose_json");Field("temperature","0");Field("temperature_inc","0");Field("beam_size",beam.ToString(CultureInfo.InvariantCulture));Field("best_of","1");if(vad!=null)Field("suppress_nst","true");
        var wave=new ByteArrayContent(Wave(audio));wave.Headers.ContentType=new MediaTypeHeaderValue("audio/wav");content.Add(wave,"file","speech.wav");
        using var response=await http.PostAsync("inference",content);response.EnsureSuccessStatusCode();
        using var data=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if(translate&&data.RootElement.GetProperty("task").GetString()!="translate")throw new InvalidDataException("Whisper did not confirm English translation mode.");
        var result=ReadSegments(data.RootElement);
        return result;
    }
    internal static List<(double Start,double End,string Text)> ReadSegments(JsonElement root){
        return root.GetProperty("segments").EnumerateArray().Where(e=>!(e.TryGetProperty("no_speech_prob",out var noSpeech)&&e.TryGetProperty("avg_logprob",out var confidence)&&noSpeech.GetDouble()>.6&&confidence.GetDouble() < -1)).Select(e=>(e.GetProperty("start").GetDouble()*1000,e.GetProperty("end").GetDouble()*1000,WhisperSpeech.Clean(e.GetProperty("text").GetString()??""))).Where(e=>e.Item3.Length>0).ToList();
    }
    public void Dispose(){vad?.Dispose();http.Dispose();if(!process.HasExited)process.Kill(true);process.WaitForExit(5000);job?.Dispose();process.Dispose();}
}

// Translate whole speech chunks at a pause or the maximum window, retaining
// source separation and absolute audio offsets. Never repeat overlapping text.
internal sealed class WhisperWindow(Guid session,int stream,double originMs,WhisperOptions options,Func<float[],List<(double Start,double End,string Text)>> recognize,Action<TranscriptEvent> emit,long firstSegment=0,string? languageTag="en")
{
    readonly List<float> pending=new();long total,start,segment=firstSegment;int silence;bool finished;
    public long NextSegment=>segment;public bool Finished=>finished;
    // Recognizers that know word times (Cohere Transcribe 2) set this instead of the plain function above.
    internal Func<float[],List<SpeechChunk>>? Chunks {get;init;}
    public void Push(float[] audio){
        if(finished)throw new InvalidOperationException("Translation window is finished.");
        double rms=audio.Length>0?Math.Sqrt(audio.Sum(x=>(double)x*x)/audio.Length):0;bool speech=rms>=.002;
        if(pending.Count==0){if(rms<.0001){total+=audio.Length;return;}start=total;}
        pending.AddRange(audio);total+=audio.Length;silence=speech?0:silence+audio.Length;
        if(pending.Count>=options.WindowSeconds*16000 || pending.Count>=3*16000&&silence>=options.EndpointSilenceMs*16)Flush();
    }
    void Flush(){
        if(pending.Count==0)return;
        double at=originMs+start/16.0,limit=pending.Count/16.0;
        if(Chunks!=null)foreach(var chunk in Chunks(pending.ToArray()))emit(new(1,session,stream,segment++,1,"final",at+Math.Max(0,chunk.Start),at+Math.Min(limit,chunk.End),chunk.Text,languageTag??chunk.Language,timestampQuality:chunk.Words==null?"estimated":"model",words:chunk.Words?.Select(w=>w with{startMs=at+w.startMs,endMs=at+Math.Min(limit,w.endMs)}).ToArray()));
        else foreach(var word in recognize(pending.ToArray()))emit(new(1,session,stream,segment++,1,"final",originMs+start/16.0+Math.Max(0,word.Start),originMs+start/16.0+Math.Min(pending.Count/16.0,word.End),word.Text,languageTag,timestampQuality:"model"));
        pending.Clear();silence=0;
    }
    public void Finish(){if(finished)return;Flush();finished=true;}
}

// Neural speech detection handles noise above the cheap near-zero RMS gate.
// Never blacklist ordinary sentences: an actual spoken outro remains valid.
internal static class WhisperSpeech
{
    internal const string ModelHash="2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987";
    internal static string ModelPath=>Path.Combine(PortablePaths.Root,"models","ggml-silero-v6.2.0.bin");
    static readonly Regex Markers=new(@"\[(?:BLANK_AUDIO|NO_SPEECH|SILENCE|MUSIC)\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string Clean(string text){string result=Markers.Replace(text,"").Trim();return result.All(c=>char.IsWhiteSpace(c)||".!?,;:".Contains(c))?"":result;}
}
