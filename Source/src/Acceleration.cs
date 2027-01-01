using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace TkaScribe;

internal sealed record AccelerationPlan(string Backend,int Threads,double Milliseconds=0,int Device=0,string DeviceName="GPU")
{
    public string Description=>Backend=="vulkan"?$"Vulkan · {DeviceName} (automatic)":$"CPU · {(Threads==0?"automatic":Threads.ToString())} threads";
}

// Calibration uses only the embedded synthetic speech fixture, never meeting audio.
// Each native probe is isolated: a driver crash cannot take the UI down.
internal static class Acceleration
{
    internal const string BackendVariable="LIVE_TRANSCRIPT_ASR_BACKEND";
    internal static string CurrentBackend=>Environment.GetEnvironmentVariable(BackendVariable)=="vulkan"?"vulkan":"cpu";
    internal static string GpuDirectory(string model)=>Path.Combine(AppContext.BaseDirectory,Models.IsWhisper(model)?"WhisperVulkan":"AsrVulkan");
    internal static bool GpuAvailable(string model)=>Models.IsCohere(model)?VulkanDevices.Read().Count>0&&File.Exists(Path.Combine(TranscribeHost.Folder,"ggml-vulkan.dll")):File.Exists(Path.Combine(GpuDirectory(model),Models.IsWhisper(model)?"whisper-server.exe":N.D+".dll"))&&System.Runtime.Intrinsics.X86.Avx2.IsSupported&&VulkanDevices.Read().Count>0;
    // 0.15.6.1: the runtime of Parakeet and Nemotron is built for processors with AVX2 (since about 2013); without it the recognizer ended without a
    // reason. The runtimes of the other models choose the instructions themselves. Returns the message, or null when the model can run.
    internal static string? MissingInstructions(string model,bool avx2)=>avx2||Models.IsChunked(model)?null:"The processor of this PC has no AVX2, which "+Models.Name(model)+" needs. Please choose TinyASR, Whisper, Qwen3-ASR or Cohere.";
    internal static int[] ThreadCandidates(int requested)=>requested>0?[requested]:new[]{4,6,8}.Where(x=>x<=Environment.ProcessorCount).DefaultIfEmpty(Math.Max(1,Environment.ProcessorCount)).ToArray();
    internal static AccelerationPlan Best(IEnumerable<AccelerationPlan> plans)=>plans.OrderBy(x=>x.Milliseconds).First();
    // The calibration key uses the model file name, never its folder: moving the portable folder keeps the measured settings.
    internal static string Fingerprint(string model,int threads){
        var value=new StringBuilder(Models.IsWhisper(model)?"calibration-v5-vad|":"calibration-v4|").Append(Path.GetFileName(model)).Append('|').Append(threads);AppendHardware(value);
        if(Models.IsCohere(model)){string library=Path.Combine(TranscribeHost.Folder,"transcribe.dll");if(File.Exists(library)){using var file=File.OpenRead(library);value.Append('|').Append(Convert.ToHexString(SHA256.HashData(file)));}}
        foreach(var path in new[]{Path.Combine(GpuDirectory(model),Models.IsWhisper(model)?"libwhisper.dll":"nemo_speech_asr.dll"),Path.Combine(AppContext.BaseDirectory,"Whisper","whisper.dll"),Path.Combine(AppContext.BaseDirectory,"nemo_speech_asr.dll")})if(File.Exists(path)){using var file=File.OpenRead(path);value.Append('|').Append(Convert.ToHexString(SHA256.HashData(file)));}
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToString()))).ToLowerInvariant();
    }
    // Processor, number of threads, graphics cards and their drivers: a change of any of them measures again.
    internal static void AppendHardware(StringBuilder value){
        value.Append('|').Append(Environment.ProcessorCount).Append('|').Append(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",""));
        using var video=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video");
        foreach(var name in (video?.GetSubKeyNames()??[]).Order()){using var device=video!.OpenSubKey(name+@"\0000");foreach(string key in new[]{"DriverDesc","DriverVersion","DriverDate","MatchingDeviceId"})value.Append('|').Append(device?.GetValue(key));}
    }
    internal static async Task<AccelerationPlan> Select(string model,int requestedThreads,Action<string> status,CancellationToken token,string? backend=null){
        string choice=Compute.Backend(backend);
        // Qwen3-ASR runs in the llama.cpp runtime of the summary: measured there; the recognizer process reads the result (QwenAsrTranscription).
        if(Models.IsQwenAsr(Models.IdFor(model))){var plan=await LlamaAcceleration.Select(choice,model,LlamaWork.Speech,requestedThreads>0?requestedThreads:4,status,token);status("Performance: "+(plan.OnGpu?"GPU · "+plan.DeviceName:"CPU"));}
        if(Models.IsQwenAsr(Models.IdFor(model)))return new("cpu",requestedThreads>0?requestedThreads:Math.Clamp(Environment.ProcessorCount/2,4,8)&~1);
        // TinyASR is made for the CPU and has no GPU variant; four threads were enough for about 40-110 times real time.
        if(Models.IsTinyAsr(Models.IdFor(model)))return new("cpu",requestedThreads>0?requestedThreads:4);
        string? forced=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_FORCE_BACKEND");if(forced is "cpu" or "vulkan")return new(forced,Models.IsWhisper(Models.IdFor(model))?Math.Max(4,requestedThreads):requestedThreads);
        // Cohere Transcribe 2 (transcribe.cpp) is measured like the others since 0.15.6.3 (before, Auto took any GPU unmeasured). Its threads are fixed first.
        if(Models.IsCohere(Models.IdFor(model))&&requestedThreads<=0)requestedThreads=Math.Clamp(Environment.ProcessorCount/2,4,8)&~1;
        string key=Fingerprint(Models.IdFor(model),requestedThreads);
        string folder=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT")??PortablePaths.Diagnostics;
        // A forced CPU or GPU choice is measured and cached on its own, so the automatic result stays valid.
        string cache=Path.Combine(folder,"acceleration-"+key+(choice==Compute.Auto?"":"-"+choice.ToLowerInvariant())+".json");
        try{var saved=JsonSerializer.Deserialize<AccelerationPlan>(await File.ReadAllTextAsync(cache,token));if(saved!=null&&saved.Threads>=0&&saved.Threads<=8&&saved.Milliseconds>0&&(saved.Backend=="cpu"||saved.Backend=="vulkan"&&GpuAvailable(Models.IdFor(model)))){status("Performance: "+saved.Description);return saved;}}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
        var plans=new List<AccelerationPlan>();bool whisper=Models.IsWhisper(Models.IdFor(model));
        var candidates=(whisper?ThreadCandidates(requestedThreads):new[]{requestedThreads}).Select(t=>new AccelerationPlan("cpu",t)).ToList();
        if(choice!=Compute.Cpu&&GpuAvailable(Models.IdFor(model)))foreach(var device in VulkanDevices.Read())candidates.Add(new("vulkan",whisper?ThreadCandidates(requestedThreads)[0]:requestedThreads,Device:device.Index,DeviceName:device.Name));
        else if(choice==Compute.Gpu)status("GPU is not available for this model on this PC · using the CPU");
        // GPU chosen: measure only the GPU candidates; the CPU candidates return when none of them works.
        var cpuCandidates=candidates.Where(c=>c.Backend=="cpu").ToList();if(choice==Compute.Gpu&&candidates.Any(c=>c.Backend=="vulkan"))candidates.RemoveAll(c=>c.Backend=="cpu");
        foreach(var candidate in candidates){
            token.ThrowIfCancellationRequested();status("First-use performance check · "+Models.Name(Models.IdFor(model))+" · "+candidate.Description+" …");
            var measured=await Probe(model,candidate,token);if(measured!=null)plans.Add(measured);
        }
        // A failed GPU/driver is never required for recording: when a chosen GPU does not work, the CPU candidates are measured instead.
        if(plans.Count==0&&choice==Compute.Gpu)foreach(var candidate in cpuCandidates){token.ThrowIfCancellationRequested();status("GPU did not start · checking the CPU · "+candidate.Description+" …");var measured=await Probe(model,candidate,token);if(measured!=null)plans.Add(measured);}
        // CPU initialization is still allowed if the calibration subprocess itself was unavailable.
        var best=plans.Count>0?Best(plans):new AccelerationPlan("cpu",whisper?ThreadCandidates(requestedThreads)[0]:requestedThreads);
        try{Directory.CreateDirectory(folder);await File.WriteAllTextAsync(cache,JsonSerializer.Serialize(best),token);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("acceleration cache",ex);}
        status("Performance: "+best.Description);return best;
    }
    static async Task<AccelerationPlan?> Probe(string model,AccelerationPlan candidate,CancellationToken token){
        var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in new[]{"--acceleration-probe",model,candidate.Backend,candidate.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture),candidate.Device.ToString(System.Globalization.CultureInfo.InvariantCulture),candidate.DeviceName})info.ArgumentList.Add(arg);
        info.Environment[BackendVariable]=candidate.Backend;info.Environment["GGML_VK_VISIBLE_DEVICES"]=candidate.Device.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Process? process=null;ProcessJob? job=null;
        try{
            process=Process.Start(info);if(process==null)return null;job=new ProcessJob(process);
            var output=process.StandardOutput.ReadToEndAsync(token);bool confirmed=false;
            var errors=Task.Run(async()=>{while(await process.StandardError.ReadLineAsync(token) is {} line)if(line.Contains("backend=Vulkan",StringComparison.OrdinalIgnoreCase)||line.Contains("using Vulkan",StringComparison.OrdinalIgnoreCase))confirmed=true;},token);
            await process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromMinutes(3),token);await errors;
            var measured=process.ExitCode==0?JsonSerializer.Deserialize<AccelerationPlan>(await output):null;
            return measured!=null&&measured.Milliseconds>0&&(candidate.Backend!="vulkan"||confirmed)?measured:null;
        }catch(OperationCanceledException){throw;}
        catch(Exception ex) when(ex is TimeoutException or IOException or JsonException or System.ComponentModel.Win32Exception){return null;}
        finally{if(process!=null){if(!process.HasExited)process.Kill(true);job?.Dispose();process.Dispose();}}
    }

    internal static float[] Sample(){
        using var resource=typeof(Acceleration).Assembly.GetManifestResourceStream("TkaScribe.Calibration.b64")!;
        using var text=new StreamReader(resource);using var memory=new MemoryStream(Convert.FromBase64String(text.ReadToEnd()));
        using var wav=new NAudio.Wave.WaveFileReader(memory);var bytes=new byte[wav.Length];int read=0,n;while((n=wav.Read(bytes,read,bytes.Length-read))>0)read+=n;
        var resampler=new Resampler(wav.WaveFormat.SampleRate);return resampler.Push(Capture.Decode(bytes,read,wav.WaveFormat)).Concat(resampler.Finish()).ToArray();
    }
    internal static int RunProbe(string model,string backend,int threads,int device=0,string deviceName="GPU"){
        try{
            Environment.SetEnvironmentVariable(BackendVariable,backend);Environment.SetEnvironmentVariable("GGML_VK_VISIBLE_DEVICES",device.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var audio=Sample();var timer=new Stopwatch();
            if(Models.IsWhisper(Models.IdFor(model))){
                using var translator=new WhisperTranslation(model,new(){CpuThreads=threads},backend);
                translator.Translate(audio);timer.Start();var words=translator.Translate(audio);timer.Stop();
                if(!string.Join(" ",words.Select(x=>x.Text)).Contains("Monday",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Synthetic translation verification failed.");
            }else if(Models.IsCohere(Models.IdFor(model))){
                using var transcriber=new CohereTranscription(model,new(){CpuThreads=threads},backend=="vulkan");if(backend=="vulkan")Console.Error.WriteLine("backend=Vulkan"); // the host ends when the GPU does not start
                transcriber.Transcribe(audio);timer.Start();var chunks=transcriber.Transcribe(audio);timer.Stop();
                if(!string.Join(" ",chunks.Select(x=>x.Text)).Contains("Monday",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Synthetic recognition verification failed.");
            }else{
                NativeRuntime.Configure();using var recognizer=new Recognizer(model,threads);
                string Recognize(){
                    if(Models.IdFor(model)!="nemotron")return string.Join(" ",recognizer.Refine(audio,"auto").Select(x=>x.Text));
                    var parts=new List<string>();var stream=recognizer.Open();
                    void Drain(){while(true){N.Check(N.nemo_speech_asr_stream_next(stream,out var result));if(result==IntPtr.Zero)break;try{parts.Add(Marshal.PtrToStringUTF8(N.nemo_speech_asr_result_transcript(result,0))??"");}finally{N.nemo_speech_asr_result_destroy(result);}}}
                    try{for(int i=0;i<audio.Length;i+=5120){var frame=audio[i..Math.Min(i+5120,audio.Length)];N.Check(N.nemo_speech_asr_stream_push_f32(stream,frame,(nuint)frame.Length,16000));Drain();}N.Check(N.nemo_speech_asr_stream_finish(stream));Drain();return string.Join(" ",parts);}
                    finally{N.nemo_speech_asr_stream_close(stream);}
                }
                Recognize();timer.Start();string text=Recognize();timer.Stop();
                if(!text.Contains("Monday",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Synthetic recognition verification failed.");
            }
            Console.WriteLine(JsonSerializer.Serialize(new AccelerationPlan(backend,threads,timer.Elapsed.TotalMilliseconds,device,deviceName)));return 0;
        }catch(Exception ex){Console.Error.WriteLine("Acceleration probe failed: "+ex.GetType().Name);return 1;}
    }
}

internal static class NativeRuntime
{
    static bool configured;
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string file,IntPtr reserved,uint flags);
    internal static void Configure(){
        if(configured)return;configured=true;if(Acceleration.CurrentBackend!="vulkan")return;
        string path=Path.Combine(Acceleration.GpuDirectory("parakeet"),N.D+".dll");
        var handle=LoadLibraryEx(path,IntPtr.Zero,0x100|0x1000);
        if(handle==IntPtr.Zero)throw new IOException("Accelerated ASR runtime could not load.");
        NativeLibrary.SetDllImportResolver(typeof(N).Assembly,(name,assembly,search)=>name==N.D?handle:IntPtr.Zero);
    }
}
