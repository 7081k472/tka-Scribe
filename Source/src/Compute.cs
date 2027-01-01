namespace TkaScribe;

// Per-model compute choices in Settings: where a model runs (Auto, CPU, GPU) and how much CPU it may use (Low, Medium, High).
// Defaults: Auto and Medium. Auto is measured once per model and PC (Acceleration.cs, LlamaAcceleration.cs). The llama.cpp models (summary, translation, Qwen3-ASR) use the CPU runtime in Program/Summary or the
// Vulkan runtime in Program/SummaryVulkan; the native recognition engine chooses between its CPU and Vulkan builds (Acceleration.cs).
internal static class Compute
{
    internal const string Auto="Auto",Cpu="CPU",Gpu="GPU",Low="Low",Medium="Medium",High="High";
    internal static readonly string[] Backends=[Auto,Cpu,Gpu],Levels=[Low,Medium,High];
    internal static string Backend(string? value)=>Backends.Contains(value)?value!:Auto;
    internal static string Level(string? value)=>Levels.Contains(value)?value!:Medium;
    // Intensity = how many CPU threads a model may use (the share of the processor it may take from recognition and recording).
    internal static int Threads(string? level)=>Math.Clamp(Level(level) switch{Low=>2,High=>8,_=>4},1,Math.Max(1,Environment.ProcessorCount));
    internal static string CpuRuntime=>Path.Combine(PortablePaths.ProgramRoot,"Program","Summary","llama-server.exe");
    internal static string GpuRuntime=>Path.Combine(PortablePaths.ProgramRoot,"Program","SummaryVulkan","llama-server.exe");
    // Tests replace the hardware probe.
    internal static Func<bool>? GpuProbe;
    static bool? devices;
    internal static bool GpuAvailable{get{if(GpuProbe!=null)return GpuProbe();devices??=VulkanDevices.Read().Count>0;return devices.Value&&File.Exists(GpuRuntime);}}
    // A graphics card with memory of its own (not the integrated graphics of the processor).
    internal static bool SeparateGpu=>GpuProbe==null&&VulkanDevices.Read().Any(d=>d.Separate);
    internal sealed record LlamaPlan(string Exe,int GpuLayers,int Device=-1,string DeviceName="")
    {
        // On the GPU llama.cpp itself puts as many layers as fit into the free graphics memory and leaves the rest to the processor
        // (0.15.6.3; before, all layers were forced onto the GPU, which failed or crawled with little graphics memory).
        internal void Apply(System.Diagnostics.ProcessStartInfo info){
            foreach(string arg in OnGpu?new[]{"-ngl","auto","--fit","on"}:new[]{"-ngl","0"})info.ArgumentList.Add(arg);
            if(OnGpu&&Device>=0)info.Environment["GGML_VK_VISIBLE_DEVICES"]=Device.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        internal bool OnGpu=>GpuLayers>0;
        internal string Label=>OnGpu?"GPU":"CPU";
    }
    // GPU needs the Vulkan runtime and a Vulkan device; Auto takes the GPU when it exists (LlamaAcceleration measures whether it is faster), CPU is always possible.
    internal static LlamaPlan Llama(string? backend){
        string choice=Backend(backend);bool gpu=choice==Gpu||choice==Auto&&GpuAvailable;
        if(choice==Gpu&&!GpuAvailable)throw new FileNotFoundException(File.Exists(GpuRuntime)?"No Vulkan GPU was found on this PC. Choose Auto or CPU in Settings.":"The GPU runtime (Program/SummaryVulkan) is missing. Choose Auto or CPU in Settings.");
        // With several graphics cards the one with memory of its own.
        var card=gpu&&GpuProbe==null?VulkanDevices.Read().OrderByDescending(d=>d.Separate).FirstOrDefault():null;
        return gpu?new(GpuRuntime,99,card?.Index??-1,card?.Name??""):new(CpuRuntime,0);
    }
    // Same plan, CPU only: the fallback when an automatic GPU start fails.
    internal static LlamaPlan CpuPlan=>new(CpuRuntime,0);
    internal static bool CanFallBack(string? backend,LlamaPlan plan)=>Backend(backend)==Auto&&plan.OnGpu;
}
