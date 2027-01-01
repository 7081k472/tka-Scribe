using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace TkaScribe;

// 0.15.6.3 (user request 2026-12-31: on every PC the most efficient combination of processor, graphics card and their memory, for all models):
// the llama.cpp models (summary, dictation prompts, Scribe Helper, translation, Qwen3-ASR) are measured once per model and PC, like the
// recognition models in Acceleration.cs. Before, Auto always meant the CPU for the summary and, unmeasured, the GPU for the translation.
// Measured on the development PC (integrated GPU), 1,545 tokens read and 80 written: Qwen3.5 2B 10.5 s on the CPU and 3.2 s on the GPU,
// Qwen3.5 9B 47 and 12 s; translation 114 and 382 tokens/s read, 19 and 26 written.
// How a model is split between the memory of the graphics card and the main memory is decided by llama.cpp at every start (-ngl auto --fit on):
// as many layers as fit into the free graphics memory, the rest on the processor. So a card with little memory helps as far as it can.
internal sealed record LlamaWork(string Name,int Read,int Write)
{
    // A typical request of each task in tokens; the times of the candidates are compared for this mix of reading and writing.
    internal static readonly LlamaWork Summary=new("summary",1500,300),Translation=new("translation",150,80),Speech=new("speech",300,60);
    internal double Seconds(double read,double write)=>Read/Math.Max(.01,read)+Write/Math.Max(.01,write);
}
internal sealed record LlamaMeasured(string Backend,int Device,string DeviceName,double Seconds,double ReadPerSecond,double WritePerSecond)
{
    public string Description=>Backend=="vulkan"?$"GPU · {DeviceName}":"CPU";
}
internal static class LlamaAcceleration
{
    // Set by the main window: while something is recorded, transcribed or dictated nothing is measured (it would slow the recognition down).
    internal static Func<bool> Busy=()=>false;
    // Tests replace the measuring: candidate -> result (null: did not work).
    internal static Func<LlamaMeasured,CancellationToken,Task<LlamaMeasured?>>? ProbeForTest;
    static readonly SemaphoreSlim one=new(1,1);static readonly Dictionary<string,string> runtimes=new();
    static string Folder=>Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT")??PortablePaths.Diagnostics;
    static string RuntimeHash(){string file=Path.Combine(Path.GetDirectoryName(Compute.GpuRuntime)!,"ggml-vulkan.dll");lock(runtimes){if(runtimes.TryGetValue(file,out var known))return known;if(!File.Exists(file))return runtimes[file]="";using var stream=File.OpenRead(file);return runtimes[file]=Convert.ToHexString(SHA256.HashData(stream));}}
    // The key uses the file name of the model, never its folder: moving the portable folder keeps the measured choice.
    internal static string Fingerprint(string model,LlamaWork work,int threads){
        var value=new StringBuilder("llama-v1|").Append(Path.GetFileName(model)).Append('|').Append(work.Name).Append('|').Append(threads);Acceleration.AppendHardware(value);value.Append('|').Append(RuntimeHash());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToString()))).ToLowerInvariant();
    }
    static string Cache(string model,LlamaWork work,int threads)=>Path.Combine(Folder,"acceleration-llama-"+Fingerprint(model,work,threads)[..40]+".json");
    internal static LlamaMeasured? Saved(string model,LlamaWork work,int threads){
        try{var saved=JsonSerializer.Deserialize<LlamaMeasured>(File.ReadAllText(Cache(model,work,threads)));return saved!=null&&saved.Seconds>0&&(saved.Backend=="cpu"||saved.Backend=="vulkan"&&Compute.GpuAvailable)?saved:null;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    static Compute.LlamaPlan PlanOf(LlamaMeasured m)=>m.Backend=="vulkan"?new(Compute.GpuRuntime,99,m.Device,m.DeviceName):Compute.CpuPlan;
    internal static bool NeedsMeasuring(string? backend,string model,LlamaWork work,int threads)=>Compute.Backend(backend)==Compute.Auto&&Compute.GpuAvailable&&File.Exists(model)&&Saved(model,work,threads)==null;
    // The plan without measuring: a choice in the settings, the measured result, or until there is one a careful guess: a separate graphics card
    // for everything, an integrated one for translation and speech only.
    internal static Compute.LlamaPlan Plan(string? backend,string model,LlamaWork work,int threads){
        string choice=Compute.Backend(backend);if(choice!=Compute.Auto||!Compute.GpuAvailable)return Compute.Llama(backend);
        if(Saved(model,work,threads) is {} saved)return PlanOf(saved);
        var plan=Compute.Llama(backend);return work==LlamaWork.Summary&&!Compute.SeparateGpu?Compute.CpuPlan:plan;
    }
    // The plan for a start: measures on the first use when nothing else is running.
    internal static async Task<Compute.LlamaPlan> Select(string? backend,string model,LlamaWork work,int threads,Action<string>? status,CancellationToken token){
        if(!NeedsMeasuring(backend,model,work,threads)||Busy())return Plan(backend,model,work,threads);
        await one.WaitAsync(token);
        try{
            if(Saved(model,work,threads) is {} done)return PlanOf(done);
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
            using var watch=new Timer(_=>{try{if(Busy())stop.Cancel();}catch(ObjectDisposedException){}},null,200,200);
            try{
                var best=await Measure(model,work,threads,status,stop.Token);if(best==null)return Plan(backend,model,work,threads);
                Save(model,work,threads,best);status?.Invoke("Performance: "+best.Description);return PlanOf(best);
            }catch(OperationCanceledException) when(!token.IsCancellationRequested){return Plan(backend,model,work,threads);} // a recording began: measured another time
        }finally{one.Release();}
    }
    static void Save(string model,LlamaWork work,int threads,LlamaMeasured best){
        try{Directory.CreateDirectory(Folder);File.WriteAllText(Cache(model,work,threads),JsonSerializer.Serialize(best));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("acceleration cache",ex);}
    }
    // Every graphics card, then the CPU. The CPU gets at most the time in which it could still win, so a clear result comes quickly.
    static async Task<LlamaMeasured?> Measure(string model,LlamaWork work,int threads,Action<string>? status,CancellationToken token){
        LlamaMeasured? best=null;var candidates=VulkanDevicesForTest??VulkanDevices.Read();
        foreach(var candidate in candidates.Select(d=>new LlamaMeasured("vulkan",d.Index,d.Name,0,0,0)).Append(new("cpu",0,"",0,0,0))){
            token.ThrowIfCancellationRequested();status?.Invoke("First-use performance check · "+Path.GetFileNameWithoutExtension(model)+" · "+candidate.Description+" …");
            LlamaMeasured? measured;
            try{measured=ProbeForTest!=null?await ProbeForTest(candidate,token):await Probe(model,work,threads,candidate,best,token);}
            catch(Exception ex) when(ex is not OperationCanceledException){Diagnostics.Mark("llama_probe_failed",candidate.Backend+" "+ex.GetType().Name);measured=null;}
            if(measured!=null&&(best==null||measured.Seconds<best.Seconds))best=measured;
        }
        if(best!=null)Diagnostics.Mark("llama_measured",$"{work.Name} {best.Backend} {best.Seconds.ToString("0.0",CultureInfo.InvariantCulture)} s");
        return best;
    }
    internal static IReadOnlyList<VulkanDevice>? VulkanDevicesForTest;
    // The probe text is made up; nothing of the user is used for measuring.
    static readonly string Text=string.Concat(Enumerable.Range(1,14).Select(i=>$"{i}. The project team met on day {i} and talked about the schedule, the budget and the open questions of part {i}. Two people offered to check the figures until the next meeting. "));
    static async Task<LlamaMeasured?> Probe(string model,LlamaWork work,int threads,LlamaMeasured candidate,LlamaMeasured? best,CancellationToken token){
        var plan=PlanOf(candidate);if(!File.Exists(plan.Exe))return null;
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var info=new ProcessStartInfo(plan.Exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(plan.Exe)!};info.Environment["LLAMA_API_KEY"]=key;
        foreach(string arg in new[]{"-m",Path.GetRelativePath(info.WorkingDirectory,model),"--host","127.0.0.1","--port",port.ToString(CultureInfo.InvariantCulture),"-c","4096","-t",threads.ToString(CultureInfo.InvariantCulture),"-tb",threads.ToString(CultureInfo.InvariantCulture),"-np","1","--no-webui","--no-slots","--cache-ram","0","--log-disable"})info.ArgumentList.Add(arg);
        plan.Apply(info);Process? process=null;ProcessJob? job=null;
        try{
            process=Process.Start(info);if(process==null)return null;job=new(process);_=process.StandardOutput.ReadToEndAsync(token);_=process.StandardError.ReadToEndAsync(token);
            using var http=LocalHttp.Create($"http://127.0.0.1:{port}/",TimeSpan.FromMinutes(3));http.DefaultRequestHeaders.Authorization=new("Bearer",key);
            for(var watch=Stopwatch.StartNew();;await Task.Delay(100,token)){
                if(process.HasExited||watch.Elapsed>TimeSpan.FromMinutes(2))return null;
                try{using var health=await http.GetAsync("health",token);if(health.IsSuccessStatusCode)break;}catch(HttpRequestException){}
            }
            async Task<(string Text,double Read,double Write)> Complete(string prompt,int tokens,CancellationToken limit){
                using var response=await http.PostAsJsonAsync("completion",new{prompt,n_predict=tokens,temperature=0,ignore_eos=true,cache_prompt=false},limit);response.EnsureSuccessStatusCode();
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit));var t=json.RootElement.GetProperty("timings");
                return (json.RootElement.GetProperty("content").GetString()??"",t.GetProperty("prompt_per_second").GetDouble(),t.GetProperty("predicted_per_second").GetDouble());
            }
            // Warms up (the first run on a GPU builds its programs) and shows whether the model works there at all.
            var check=await Complete("Monday, Tuesday, Wednesday,",6,token);if(!check.Text.Contains("Thursday",StringComparison.OrdinalIgnoreCase))return null;
            if(candidate.Backend=="vulkan")await Complete(Text[..900],4,token);
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
            if(best!=null){double read=Tokens/Math.Max(.01,best.ReadPerSecond)+24/Math.Max(.01,best.WritePerSecond);limit.CancelAfter(TimeSpan.FromSeconds(read*Math.Max(3,1.5*work.Seconds(best.ReadPerSecond,best.WritePerSecond)/Math.Max(.1,read))));}
            try{var run=await Complete(Text,24,limit.Token);return candidate with{Seconds=work.Seconds(run.Read,run.Write),ReadPerSecond=run.Read,WritePerSecond=run.Write};}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){return null;} // clearly slower than the best one
        }finally{if(process!=null){try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}job?.Dispose();process.Dispose();}}
    }
    const int Tokens=600; // about the length of Text
    // --llama-probe <model file>: measures all candidates now and prints them (developer check).
    internal static int Print(string model,string task){
        var work=task switch{"translation"=>LlamaWork.Translation,"speech"=>LlamaWork.Speech,_=>LlamaWork.Summary};int threads=Compute.Threads(Compute.Medium);
        foreach(var c in VulkanDevices.Read().Select(d=>new LlamaMeasured("vulkan",d.Index,d.Name,0,0,0)).Append(new("cpu",0,"",0,0,0))){
            var watch=Stopwatch.StartNew();var m=Probe(model,work,threads,c,null,CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine(m==null?$"{c.Description}: did not work":string.Create(CultureInfo.InvariantCulture,$"{m.Description}: {m.Seconds:0.0} s for a typical {work.Name} · read {m.ReadPerSecond:0}/s · written {m.WritePerSecond:0.0}/s · measured in {watch.Elapsed.TotalSeconds:0.0} s"));
        }
        return 0;
    }
}
