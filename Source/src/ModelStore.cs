using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
namespace TkaScribe;

internal sealed record ModelFile(string Name,long Bytes,string Sha256,string Url);
internal sealed record ModelPackage(string Id,string Kind,string Title,string Detail,bool Bundled,string License,ModelFile[] Files)
{
    public long Bytes=>Files.Sum(f=>f.Bytes);
    public string Size=>ModelStore.Size(Bytes);
}
internal sealed record ModelDownload(long Done,long Total,string? Error=null)
{
    public int Percent=>Total<=0?0:(int)Math.Clamp(Done*100/Total,0,100);
}

// One pinned catalog for bundled and optional weights. Every file is fetched
// from an immutable revision URL where the host offers one, resumed through a
// .partial file and activated only after its SHA-256 matches.
internal static class ModelStore
{
    internal const string Recognition="recognition",Summary="summary",Translation="translation";
    // The bundled translation model (default); 0.12.8: TranslateGemma 12B as an optional, larger choice.
    internal const string TranslationPackage="translategemma-4b-q4",TranslationLarge="translategemma-12b-q4";
    internal static ModelPackage TranslationOf(string? id)=>Of(Translation).FirstOrDefault(x=>x.Id==id)??Get(TranslationPackage);
    internal const string DefaultSummary="Qwen3.5-2B-Q4_K_M.gguf";
    // 0.14.0.0 (user decision 2026-12-09): recommended for summaries is Qwen3.5 9B (balanced); included (and the default) stays the 2B model.
    internal const string RecommendedSummary="qwen3.5-9b-q4";
    // Summary models of earlier releases (vision and 4B models, Bonsai). Settings naming one of them move to the default once.
    internal static readonly string[] RetiredSummary=["Qwen3VL-4B-Instruct-Q4_K_M.gguf","Qwen3VL-4B-Instruct-Q8_0.gguf","Ternary-Bonsai-2-27B-PTQ1_0.gguf"]; // Qwen3.5 4B is offered again since 2026-12-02
    static readonly ModelFile Vad=new("ggml-silero-v6.2.0.bin",885098,"2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987","https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin");
    internal static readonly ModelPackage[] All=[
        new("parakeet-ultra",Recognition,"Parakeet Ultra","Moondream post-trained Parakeet TDT 0.6B v3 · Q8_0 · included",true,"CC-BY-4.0",[new("parakeet-ultra.q8_0.gguf",714456704,"e59fc6d24bfc07c904311c53f46accd51dbbbab25ec9f1faebbf89e9e3825322","https://huggingface.co/dawsonvosburg/parakeet-ultra-gguf/resolve/bb2ab0a6c9ba509e28abb1d258bb74e65ec93512/parakeet-ultra.q8_0.gguf")]),
        new("parakeet",Recognition,"Parakeet TDT v3","NVIDIA Parakeet TDT 0.6B v3 · Q8_0",false,"CC-BY-4.0",[new("parakeet-tdt-0.6b-v3.q8_0.gguf",713975456,"e3880d0aaaaf2c308ea2c35016b2b895c423eb3fda924c1b463d1c19b7f4d32e","https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3/resolve/541d1f99c6b0c3cd0b11a95167540bb8edefd82b/parakeet-tdt-0.6b-v3.q8_0.gguf")]),
        new("nemotron",Recognition,"Nemotron 3.5","NVIDIA Nemotron 3.5 ASR Streaming 0.6B · Q8_0",false,"OpenMDW-1.1",[new("nemotron-3.5-asr-streaming-0.6b.q8_0.gguf",742090464,"3fc991d3badad7277c11030a7519832cddaf2057aafed6d4b25147e953a070b1","https://huggingface.co/nvidia/nemotron-3.5-asr-streaming-0.6b/resolve/ea30d66debe3740a08b573244286791d423d6b3e/nemotron-3.5-asr-streaming-0.6b.q8_0.gguf")]),
        new("whisper",Recognition,"Whisper Medium","Whisper Medium multilingual · Q4_1 · English translation",false,"MIT",[new("whisper-medium-q4_1.bin",491852915,"79283fc1f9fe12ca3248543fbd54b73292164d8df5a16e095e2bceeaaabddf57","https://huggingface.co/TalkBar/voice-models/resolve/main/whisper-medium-q4_1.bin"),Vad]),
        new("whisper-base",Recognition,"Whisper Base","Whisper Base multilingual · Q5_1 · English translation",false,"MIT",[new("ggml-base-q5_1.bin",59707625,"422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898","https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin"),Vad]),
        new("whisper-large-v3",Recognition,"Whisper Large v3","Whisper Large v3 multilingual · Q5_0 · original language",false,"MIT",[new("ggml-large-v3-q5_0.bin",1081140203,"d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1","https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-q5_0.bin"),Vad]),
        new("qwen3-asr",Recognition,"Qwen3-ASR 1.7B","Qwen3-ASR 1.7B · Q8_0 · 30 languages · original language",false,"Apache-2.0",[new("Qwen3-ASR-1.7B-Q8_0.gguf",2165034944,"58e22d0532d4eacaf034cfac17a6fed159f37c41390c710186783be439d1fc57","https://huggingface.co/ggml-org/Qwen3-ASR-1.7B-GGUF/resolve/36a678687ba7d07a74ca70ccb0e36902e005fb80/Qwen3-ASR-1.7B-Q8_0.gguf"),new("mmproj-Qwen3-ASR-1.7B-Q8_0.gguf",355709344,"46c1d533af3f354ceb37ce855dbceff7da7fa7cf1e6a523df3b13440bd164c0d","https://huggingface.co/ggml-org/Qwen3-ASR-1.7B-GGUF/resolve/36a678687ba7d07a74ca70ccb0e36902e005fb80/mmproj-Qwen3-ASR-1.7B-Q8_0.gguf"),Vad]),
        new("cohere-2",Recognition,"Cohere Transcribe 2","Cohere Transcribe 2.0 · 2.1B · Q8_0 · 14 languages · original language",false,"Apache-2.0",[new("cohere-transcribe-2.0-Q8_0.gguf",2352361856,"5541edf296d1c2eac72aa299d653ad750dc1161c8986e1a3df560c3f1507d9ca","https://huggingface.co/handy-computer/cohere-transcribe-2.0-gguf/resolve/c5ee570b152bafdede71a08da15a10526d889209/cohere-transcribe-2.0-Q8_0.gguf"),Vad]),
        // 0.15.0.2 (user request 2026-12-12): Cohere Transcribe 2 Nano, 450M, Q8_0 GGUF by handy-computer (same transcribe.cpp runtime)
        new("cohere-nano",Recognition,"Cohere Transcribe 2 Nano","Cohere Transcribe 2.0 Nano · 450M · Q8_0 · 14 languages · original language",false,"Apache-2.0",[new("cohere-transcribe-2.0-nano-Q8_0.gguf",527797280,"2afb16bce03e75f2c25aefc3dbc0eaba8734a98a6ddb3bba50147d6b6fcbcd89","https://huggingface.co/handy-computer/cohere-transcribe-2.0-nano-gguf/resolve/e964315c3683c5c767418452ccce0819f455ac11/cohere-transcribe-2.0-nano-Q8_0.gguf"),Vad]),
        // 0.15.6.0 (user request 2026-12-31): TinyASR; its files depend on the languages chosen for the meetings (Current).
        new(TinyAsr.Id,Recognition,"TinyASR","TinyASR · INT4 · one small package per group of languages · original language",false,"Apache-2.0",[TinyAsr.Lid,TinyAsr.Vad]),
        new("qwen3.5-2b-q4",Summary,"Qwen3.5 2B · Q4_K_M","Fast and small · included · text only",true,"Apache-2.0",[new(DefaultSummary,1280835840,"aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223","https://huggingface.co/unsloth/Qwen3.5-2B-GGUF/resolve/f6d5376be1edb4d416d56da11e5397a961aca8ae/Qwen3.5-2B-Q4_K_M.gguf")]),
        new("qwen3.5-4b-q4",Summary,"Qwen3.5 4B · Q4_K_M","Between fast and balanced · good for dictation prompts · text only",false,"Apache-2.0",[new("Qwen3.5-4B-Q4_K_M.gguf",2740937888,"00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4","https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/resolve/e87f176479d0855a907a41277aca2f8ee7a09523/Qwen3.5-4B-Q4_K_M.gguf")]),
        new("qwen3.5-9b-q4",Summary,"Qwen3.5 9B · Q4_K_M","Balanced quality and speed · recommended · text only",false,"Apache-2.0",[new("Qwen3.5-9B-Q4_K_M.gguf",5680522464,"03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8","https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/3885219b6810b007914f3a7950a8d1b469d598a5/Qwen3.5-9B-Q4_K_M.gguf")]),
        new(TranslationPackage,Translation,"TranslateGemma 4B · Q4_K_M","Translation of the transcript · 55 languages · included",true,"Gemma Terms of Use",[new("translategemma-4b-it-Q4_K_M.gguf",2489909312,"7f7357c14abd9da4eb200b38b05da502cd6e10d7e1d403fbc9f78c19f3209b72","https://huggingface.co/bullerwins/translategemma-4b-it-GGUF/resolve/7c938465a870d8624bcfa98a8e4a3510053c19a8/translategemma-4b-it-Q4_K_M.gguf")]),
        new(TranslationLarge,Translation,"TranslateGemma 12B · Q4_K_M","More accurate translation · 55 languages · optional · needs about 9 GB RAM",false,"Gemma Terms of Use",[new("translategemma-12b-it-Q4_K_M.gguf",7300793664,"9196d728812afbf5efc10b539298585725edc3a4ecc092c22fdde5bbaf41879e","https://huggingface.co/bullerwins/translategemma-12b-it-GGUF/resolve/d7d1d8cc4ff53d4bc883ef33eae3894f07833b63/translategemma-12b-it-Q4_K_M.gguf")]),
        new("qwen3.6-35b-a3b-iq4xs",Summary,"Qwen3.6 35B-A3B · IQ4_XS","High quality · needs about 16 GB RAM · text only",false,"Apache-2.0",[new("Qwen3.6-35B-A3B-UD-IQ4_XS.gguf",17730509792,"649d7508507b84638732c4f52c24c8b15843c6dca2f3ff793ae07c14a67ebbb3","https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-IQ4_XS.gguf")]),
        new("bonsai-2.5-27b-q2",Summary,"Ternary Bonsai 2.5 27B · Q2_0","Ternary 27B model (Qwen3.8 27B base) · optional · about 9 GB RAM · slow on the CPU · text only",false,"Apache-2.0",[new("Ternary-Bonsai-2.5-27B-Q2_0.gguf",7673194848,"84496171ca79d4d33fb45612a2afd8303ec494baf916281023b7dc9cb3b3b9fa","https://huggingface.co/prism-ml/Ternary-Bonsai-2.5-27B-GGUF/resolve/28a7093cc25bc151cc2b284c5570f12ce343fdcf/Ternary-Bonsai-2.5-27B-Q2_0.gguf")])
    ];
    internal static string Folder=>Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT") is {Length:>0} overridden?overridden:Path.Combine(PortablePaths.Root,"models");
    static ModelPackage Current(ModelPackage package)=>package.Id==TinyAsr.Id?package with{Files=TinyAsr.FilesFor(TinyAsr.Chosen)}:package;
    internal static ModelPackage Get(string id)=>Current(All.First(x=>x.Id==id));
    internal static ModelPackage? Find(string id)=>All.FirstOrDefault(x=>x.Id==id) is {} found?Current(found):null;
    internal static IEnumerable<ModelPackage> Of(string kind)=>All.Where(x=>x.Kind==kind).Select(Current);
    // Summary settings store the weight file name (compatible with earlier releases).
    internal static ModelPackage? SummaryFor(string file)=>Of(Summary).FirstOrDefault(x=>x.Files[0].Name.Equals(file,StringComparison.OrdinalIgnoreCase));
    internal static string PathOf(ModelFile file)=>Path.Combine(Folder,file.Name);
    internal static bool Present(ModelFile file){try{var info=new FileInfo(PathOf(file));return info.Exists&&info.Length==file.Bytes;}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}}
    internal static bool Installed(string id)=>Find(id) is {} package&&package.Files.All(Present);
    internal static string Size(long bytes)=>bytes>=1000_000_000?$"{bytes/1e9:0.0} GB":$"{Math.Max(1,bytes/1e6):0} MB";

    static readonly object gate=new();
    static readonly Dictionary<string,(ModelDownload State,CancellationTokenSource Cancel)> active=new();
    static readonly Dictionary<string,string> failures=new();
    internal static event Action? Changed;
    internal static Func<HttpClient> ClientFactory=()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=true,MaxAutomaticRedirections=5,ConnectTimeout=TimeSpan.FromSeconds(30)}){Timeout=Timeout.InfiniteTimeSpan};
    internal static ModelDownload? Progress(string id){lock(gate)return active.TryGetValue(id,out var item)?item.State:failures.TryGetValue(id,out var error)?new(0,0,error):null;}
    internal static bool Downloading(string id){lock(gate)return active.ContainsKey(id);}
    internal static void Cancel(string id){lock(gate)if(active.TryGetValue(id,out var item))item.Cancel.Cancel();}
    static void Notify(){try{Changed?.Invoke();}catch(Exception fault){Faults.Note("model list",fault);}}
    internal static void NotifyChanged()=>Notify();

    // Starts (or joins) a background download. Completion and errors are reported through Changed/Progress.
    internal static Task Download(string id){
        var package=Get(id);CancellationTokenSource cancel;
        lock(gate){if(active.ContainsKey(id))return Task.CompletedTask;failures.Remove(id);cancel=new();active[id]=(new(0,package.Bytes),cancel);}
        Notify();
        return Task.Run(async()=>{
            string? error=null;
            try{await Fetch(package,cancel.Token,(done,total)=>{lock(gate)if(active.ContainsKey(id))active[id]=(new(done,total),cancel);Notify();});}
            catch(OperationCanceledException){error="Download paused · partial file kept; start again to resume";}
            catch(Exception ex){error="Download failed: "+ex.Message;}
            finally{lock(gate){active.Remove(id);if(error!=null)failures[id]=error;}cancel.Dispose();Notify();}
        });
    }
    // A connection that delivers no data for this long ends the download with a clear message; the .partial file is kept for resume.
    internal static TimeSpan IdleTimeout=TimeSpan.FromSeconds(60);
    internal static async Task Fetch(ModelPackage package,CancellationToken token,Action<long,long>? progress=null){
        Directory.CreateDirectory(Folder);var missing=package.Files.Where(f=>!Present(f)).ToArray();long total=package.Bytes,done=package.Files.Where(Present).Sum(f=>f.Bytes);
        long need=missing.Sum(f=>f.Bytes-PartialLength(f));
        try{var drive=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Folder))!);if(drive.AvailableFreeSpace<need+100_000_000)throw new IOException($"Not enough free disk space ({Size(need)} required).");}catch(ArgumentException){}
        using var http=ClientFactory();long last=0;
        foreach(var file in missing){
            string target=PathOf(file),partial=target+".partial";
            if(File.Exists(target))File.Delete(target); // wrong size: never activate or resume a damaged file
            long have=PartialLength(file);if(have>file.Bytes){File.Delete(partial);have=0;}
            if(have<file.Bytes){
                using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);
                try{
                using var request=new HttpRequestMessage(HttpMethod.Get,file.Url);if(have>0)request.Headers.Range=new RangeHeaderValue(have,null);
                idle.CancelAfter(IdleTimeout);using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,idle.Token);
                if(have>0&&response.StatusCode!=System.Net.HttpStatusCode.PartialContent)have=0; // server ignored the range: restart cleanly
                response.EnsureSuccessStatusCode();
                await using var input=await response.Content.ReadAsStreamAsync(idle.Token);
                await using var output=new FileStream(partial,have>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.Read,1<<20,true);
                var buffer=new byte[1<<20];int read;
                while(true){idle.CancelAfter(IdleTimeout);read=await input.ReadAsync(buffer,idle.Token);if(read<=0)break;await output.WriteAsync(buffer.AsMemory(0,read),token);have+=read;if(have>file.Bytes)throw new InvalidDataException("Download is larger than the pinned model file.");long now=Environment.TickCount64;if(now-last>250){last=now;progress?.Invoke(done+have,total);}}
                await output.FlushAsync(token);
                }catch(OperationCanceledException) when(!token.IsCancellationRequested){throw new IOException($"no data for {IdleTimeout.TotalSeconds:0} seconds · partial file kept; start again to resume");}
            }
            if(have!=file.Bytes)throw new IOException("Download ended early; start again to resume.");
            progress?.Invoke(done+have,total);
            string hash;await using(var check=File.OpenRead(partial))hash=Convert.ToHexString(await SHA256.HashDataAsync(check,token)).ToLowerInvariant();
            if(hash!=file.Sha256){File.Delete(partial);throw new InvalidDataException("Checksum mismatch; the downloaded file was discarded.");}
            File.Move(partial,target,false);done+=file.Bytes;
        }
        progress?.Invoke(total,total);
    }
    static long PartialLength(ModelFile file){try{var info=new FileInfo(PathOf(file)+".partial");return info.Exists?info.Length:0;}catch(IOException){return 0;}}

    // Removes only files no other installed package needs (shared VAD / vision encoder stay).
    internal static void Delete(string id){
        var package=Get(id);if(Downloading(id))throw new InvalidOperationException("Stop the download first.");
        var shared=All.Where(x=>x.Id!=id&&Installed(x.Id)).SelectMany(x=>x.Files).Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var file in id==TinyAsr.Id?TinyAsr.AllFiles:package.Files){if(shared.Contains(file.Name))continue;foreach(string path in new[]{PathOf(file),PathOf(file)+".partial"})if(File.Exists(path))File.Delete(path);}
        lock(gate)failures.Remove(id);Notify();
    }
}
