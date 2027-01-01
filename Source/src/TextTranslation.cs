using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TkaScribe;

// Translation column of the transcript window. TranslateGemma 4B runs in the llama.cpp runtime of the summary
// (Program/Summary/llama-server.exe), only on 127.0.0.1 with a random access key: no cloud call, nothing stored.
internal sealed class TranslationOptions
{
    public string Language {get;set;}="German";
    // Whether the translation column was open when the program was last used (restored at the next start; off for a new installation).
    public bool Enabled {get;set;}=false;
    // Where the translation model runs and how many CPU threads it may use (Settings › Translation model).
    public string Backend {get;set;}=Compute.Auto;
    public string Intensity {get;set;}=Compute.Medium;
    // 0.12.8: the translation model (package id): TranslateGemma 4B (bundled, default) or 12B (optional download).
    public string Model {get;set;}=ModelStore.TranslationPackage;
    [System.Text.Json.Serialization.JsonIgnore] public int CpuThreads=>Compute.Threads(Intensity);
    public void Normalize(){if(!TranslationLanguages.Known(Language))Language=TranslationLanguages.Default;Backend=Compute.Backend(Backend);Intensity=Compute.Level(Intensity);Model=ModelStore.TranslationOf(Model).Id;}
}
internal static class TranslationLanguages
{
    internal const string Default="German";
    // Output languages of the drop-down; the names and codes are the ones TranslateGemma's prompt format expects.
    // 0.12.9.11 (user request 2026-12-07): Lithuanian as an output language (translation only; summaries keep their own list).
    internal static readonly (string Name,string Code)[] All=[("German","de"),("English","en"),("French","fr"),("Spanish","es"),("Italian","it"),("Dutch","nl"),("Portuguese","pt"),("Polish","pl"),("Lithuanian","lt"),("Ukrainian","uk"),("Russian","ru"),("Chinese","zh"),("Japanese","ja")];
    internal static bool Known(string? name)=>All.Any(x=>x.Name==name);
    internal static string Code(string name)=>All.First(x=>x.Name==name).Code;
}
internal interface ITranslator : IAsyncDisposable
{
    string Device=>"CPU";
    Task<string> Translate(string text,string source,string target,CancellationToken token);
}
// Recognition first: the next translation request waits while more than YieldAbove seconds of audio wait for recognition and
// goes on once the backlog is below ResumeBelow (hysteresis, so it does not flicker), or after MaxYield at the latest so a
// recogniser that cannot catch up never stops the translation for good.
internal static class TranslationGate
{
    internal static double YieldAbove=6,ResumeBelow=2;internal static TimeSpan MaxYield=TimeSpan.FromSeconds(45),Poll=TimeSpan.FromMilliseconds(250);
    internal static bool ShouldYield(double pendingSeconds,bool waiting,TimeSpan waited)=>waited<MaxYield&&pendingSeconds>(waiting?ResumeBelow:YieldAbove);
}
// TranslateGemma prompt format (model card of google/translategemma-4b-it), written out as a plain completion prompt.
internal static class TranslatePrompt
{
    internal static string Build(string text,string source,string target){
        string s=TranslationLanguages.Code(source),t=TranslationLanguages.Code(target);
        return $"<start_of_turn>user\nYou are a professional {source} ({s}) to {target} ({t}) translator. Your goal is to accurately convey the meaning and nuances of the original {source} text while adhering to {target} grammar, vocabulary, and cultural sensitivities.\nProduce only the {target} translation, without any additional explanations or commentary. Please translate the following {source} text into {target}:\n\n\n{text.Trim()}<end_of_turn>\n<start_of_turn>model\n";
    }
    // Long blocks are cut at sentence ends (or blanks): a short request finishes in well under a minute even on a loaded CPU, and the context stays small.
    // 280 characters (about two sentences, 60 to 80 output tokens) keep one request short, so recognition gets the graphics chip back often.
    internal const int MaxPartChars=280;
    internal static List<string> Split(string text,int limit=MaxPartChars){
        var parts=new List<string>();text=Regex.Replace(text??"","\\s+"," ").Trim();
        while(text.Length>limit){
            int cut=-1;foreach(Match m in Regex.Matches(text[..limit],@"[.!?。！？]\s"))cut=m.Index+1;
            if(cut<limit/3)cut=text.LastIndexOf(' ',limit-1);if(cut<=0)cut=limit;
            parts.Add(text[..cut].Trim());text=text[cut..].Trim();
        }
        if(text.Length>0)parts.Add(text);return parts;
    }
}
internal sealed class TranslateGemmaClient(HttpClient http) : IDisposable
{
    internal static string CleanText(string value)=>(value??"").Replace("<end_of_turn>","").Replace("<start_of_turn>","").Trim();
    // The answer is read as a stream and only a stall ends a request: no first token within FirstTokenTimeout (loading the prompt) or a pause of IdleTimeout
    // between two tokens. A slow but flowing answer is never cut off (on a loaded CPU a long paragraph needs a minute or more at 8 to 12 tokens per second).
    internal static TimeSpan FirstTokenTimeout=TimeSpan.FromSeconds(120),IdleTimeout=TimeSpan.FromSeconds(45);
    // Tokens per second of the last answer (for the diagnostic log).
    internal double LastTokensPerSecond{get;private set;}
    // Called before every further part of a long block (MainWindow: wait while recognition has a backlog).
    internal Func<CancellationToken,Task>? BeforePart {get;set;}
    internal async Task<string> TranslateAsync(string text,string source,string target,CancellationToken token){
        var result=new List<string>();bool first=true;
        foreach(string part in TranslatePrompt.Split(text)){
            token.ThrowIfCancellationRequested();
            if(!first&&BeforePart!=null)await BeforePart(token);first=false;
            var payload=new{prompt=TranslatePrompt.Build(part,source,target),n_predict=Math.Clamp(part.Length*2,128,1200),temperature=0,seed=42,stop=new[]{"<end_of_turn>"},cache_prompt=true,stream=true};
            // A request that gets no answer (a stuck GPU call, a stopped server) must not block the translation for ever: it ends with a TimeoutException.
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);idle.CancelAfter(FirstTokenTimeout);
            try{
                using var request=new HttpRequestMessage(HttpMethod.Post,"completion"){Content=JsonContent.Create(payload)};
                using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,idle.Token);response.EnsureSuccessStatusCode();
                using var body=await response.Content.ReadAsStreamAsync(idle.Token);using var reader=new StreamReader(body,Encoding.UTF8);
                var answer=new StringBuilder();int chunks=0;var watch=Stopwatch.StartNew();
                while(await reader.ReadLineAsync(idle.Token) is {} line){
                    idle.CancelAfter(IdleTimeout);if(!ReadChunk(line,answer,out bool stop))continue;chunks++;if(stop)break;
                }
                if(chunks>1&&watch.Elapsed.TotalSeconds>.2)LastTokensPerSecond=chunks/watch.Elapsed.TotalSeconds;
                result.Add(CleanText(answer.ToString()));
            }catch(OperationCanceledException) when(!token.IsCancellationRequested){throw new TimeoutException("the translation model did not answer in time");}
        }
        return string.Join(" ",result.Where(x=>x.Length>0));
    }
    // One line of the answer: a server-sent event ("data: {json}") or a plain JSON object; adds the text and says whether the answer is complete.
    internal static bool ReadChunk(string line,StringBuilder answer,out bool stop){
        stop=false;line=line.Trim();if(line.StartsWith("data:",StringComparison.Ordinal))line=line[5..].Trim();
        if(line.Length==0||line=="[DONE]"||line[0]!='{')return false;
        try{using var json=JsonDocument.Parse(line);var root=json.RootElement;
            if(root.TryGetProperty("content",out var content)&&content.ValueKind==JsonValueKind.String)answer.Append(content.GetString());
            stop=root.TryGetProperty("stop",out var flag)&&flag.ValueKind==JsonValueKind.True;return true;
        }catch(JsonException){return false;}
    }
    // A stalled request, or one whose connection broke, is asked once more without restarting when the server still answers its health
    // check; a dead or hung server is not hidden.
    internal static async Task<string> RetryIfAlive(Func<Task<string>> call,Func<Task<bool>> alive){
        try{return await call();}
        catch(Exception ex) when(ex is TimeoutException or HttpRequestException){if(!await alive())throw;}
        return await call();
    }    public void Dispose()=>http.Dispose();
}
internal sealed class TranslateGemmaService : ITranslator
{
    readonly Process process;ProcessJob? job;readonly HttpClient http;readonly TranslateGemmaClient client;readonly Task stdout,stderr;bool disposed;
    // GPU (Vulkan runtime) or CPU as chosen in Settings; an automatic GPU start that fails is repeated on the CPU.
    internal static TranslateGemmaService Start(TranslationOptions options,Action<string>? status=null){
        var plan=LlamaAcceleration.Select(options.Backend,ModelStore.PathOf(ModelStore.TranslationOf(options.Model).Files[0]),LlamaWork.Translation,Math.Clamp(options.CpuThreads,1,8),status,CancellationToken.None).GetAwaiter().GetResult();
        try{return new(options,plan,status);}
        catch(Exception) when(Compute.CanFallBack(options.Backend,plan)){status?.Invoke("GPU did not start · translating on the CPU");return new(options,Compute.CpuPlan,status);}
    }
    public string Device {get;}
    // The translation package this server runs (a change of the chosen model replaces the server).
    internal string ModelId {get;}="";
    readonly Queue<string> output=new();
    // Last lines the server wrote (for diagnostics) and whether it is still running.
    internal string LastOutput{get{lock(output)return string.Join(" | ",output);}}
    internal bool Alive=>!disposed&&!process.HasExited;
    TranslateGemmaService(TranslationOptions options,Compute.LlamaPlan plan,Action<string>? status=null){
        Device=plan.Label;
        var package=ModelStore.TranslationOf(options.Model);ModelId=package.Id;string model=ModelStore.PathOf(package.Files[0]),runtime=plan.Exe;
        if(!ModelStore.Installed(package.Id)||!File.Exists(runtime))throw new FileNotFoundException(File.Exists(runtime)?"The translation model "+package.Title+" is not installed. Download it in Settings › Models.":"Local llama.cpp runtime is missing. Extract the complete portable package.");
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var info=new ProcessStartInfo(runtime){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(runtime)!};
        info.Environment["LLAMA_API_KEY"]=key;int threads=Math.Clamp(options.CpuThreads,1,8);
        // Relative path: a Unicode portable root never enters the native argv.
        // --cache-ram 0 (0.15.3.1): the server kept a copy of every former request, up to 8 GB, and never used one (measured 2026-12-24: 2.07 -> 2.94 GB
        // after 18 paragraphs, without it 2.07 GB at the same speed).
        foreach(string arg in new[]{"-m",Path.GetRelativePath(info.WorkingDirectory,model),"--host","127.0.0.1","--port",port.ToString(CultureInfo.InvariantCulture),"-c","4096","-t",threads.ToString(CultureInfo.InvariantCulture),"-tb",threads.ToString(CultureInfo.InvariantCulture),"-np","1","--no-webui","--no-slots","--cache-ram","0","--no-jinja"})info.ArgumentList.Add(arg);plan.Apply(info);
        string? memory=MemoryCheck.Warning(package.Title.Split(" · ")[0],MemoryCheck.Need([model],4096));if(memory!=null)Diagnostics.Mark("memory_tight","translation");
        status?.Invoke("Loading "+package.Title+" locally …"+(memory!=null?" · "+memory:""));
        process=Process.Start(info)??throw new IOException("Could not start the local translation runtime.");ProcessProbe.Track("translation",process);Diagnostics.Mark("translation_server_start",plan.Label);
        stdout=Task.Run(async()=>{while(await process.StandardOutput.ReadLineAsync()!=null){}});
        // The last lines of the server output are kept: they say why a request did not finish (for example a lost GPU device).
        stderr=Task.Run(async()=>{while(await process.StandardError.ReadLineAsync() is {} line){lock(output){if(output.Count==12)output.Dequeue();output.Enqueue(line.Length>200?line[..200]:line);}}});
        http=LocalHttp.Create($"http://127.0.0.1:{port}/",TimeSpan.FromMinutes(10));
        http.DefaultRequestHeaders.Authorization=new("Bearer",key);client=new(http);
        try{job=new ProcessJob(process);try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}WaitReady().GetAwaiter().GetResult();ModelResidency.Loaded(this,ModelId,process);}catch{Kill();throw;}
    }
    async Task WaitReady(){
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed<TimeSpan.FromMinutes(3)){
            if(process.HasExited)throw new IOException("The translation runtime stopped while loading the model (exit "+process.ExitCode+").");
            try{using var response=await http.GetAsync("health");if(response.IsSuccessStatusCode)return;}catch(HttpRequestException){}
            await Task.Delay(200);
        }
        throw new TimeoutException("The translation model did not become ready.");
    }
    public Task<string> Translate(string text,string source,string target,CancellationToken token)=>TranslateGemmaClient.RetryIfAlive(()=>client.TranslateAsync(text,source,target,token),()=>Healthy(token));
    internal double TokensPerSecond=>client.LastTokensPerSecond;
    internal Func<CancellationToken,Task>? BeforePart {get=>client.BeforePart;set=>client.BeforePart=value;}
    async Task<bool> Healthy(CancellationToken token){
        if(!Alive)return false;
        try{using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);limit.CancelAfter(TimeSpan.FromSeconds(3));using var response=await http.GetAsync("health",limit.Token);return response.IsSuccessStatusCode;}
        catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException){return false;}
    }
    void Kill(){if(disposed)return;disposed=true;ModelResidency.Released(this);ProcessProbe.Untrack("translation",process);client.Dispose();try{if(!process.HasExited)process.Kill(true);process.WaitForExit(5000);}catch{}job?.Dispose();process.Dispose();}
    public ValueTask DisposeAsync(){Kill();return ValueTask.CompletedTask;}
}
