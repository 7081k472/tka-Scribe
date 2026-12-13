using System.Text.Json;

namespace TkaScribe;
// Processor (Auto / CPU / GPU), processing intensity and thinking: defaults, normalization, plans and the load display maths.
internal static class ComputeTests
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    internal static void Run(){
        Check(Compute.Backend(null)=="Auto"&&Compute.Backend("gpu")=="Auto"&&Compute.Backend("GPU")=="GPU"&&Compute.Level("x")=="Medium"&&Compute.Level("High")=="High","Unknown backend and level names fall back to Auto and Medium");
        Check(Compute.Threads("Low")<=Compute.Threads("Medium")&&Compute.Threads("Medium")<=Compute.Threads("High")&&Compute.Threads("Medium")==Math.Min(4,Environment.ProcessorCount)&&Compute.Threads("Low")>=1,"Intensity levels give increasing thread counts, Medium is 4 threads");
        var summary=new SummaryOptions();Check(summary.Backend=="Auto"&&summary.Intensity=="Medium"&&!summary.Thinking&&summary.ReasoningTokens==0&&summary.CpuThreads==Compute.Threads("Medium"),"Summary defaults: Auto, Medium, thinking off");
        summary.Thinking=true;Check(summary.ReasoningTokens>0,"Thinking on gives the model a reasoning budget");
        var old=JsonSerializer.Deserialize<SummaryOptions>("{\"CpuThreads\":1,\"ReasoningTokens\":384}")!;old.Normalize();Check(old.Backend=="Auto"&&old.Intensity=="Medium"&&!old.Thinking&&old.ReasoningTokens==0,"Settings of earlier versions get the new defaults (thinking off)");
        var round=JsonSerializer.Deserialize<SummaryOptions>(JsonSerializer.Serialize(new SummaryOptions{Backend="GPU",Intensity="High",Thinking=true}))!;round.Normalize();Check(round.Backend=="GPU"&&round.Intensity=="High"&&round.Thinking,"Summary choices survive the settings file");
        var recognition=new ModelOptions();Check(recognition.Backend=="Auto","Transcription defaults to Auto");recognition.Backend="Vulkan";recognition.Normalize();Check(recognition.Backend=="Auto","Invalid transcription backend is repaired");
        var translation=new TranslationOptions();Check(translation.Backend=="Auto"&&translation.Intensity=="Medium","Translation defaults: Auto, Medium");
        // Plans with a simulated GPU probe.
        var saved=Compute.GpuProbe;
        try{
            Compute.GpuProbe=()=>false;
            Check(!Compute.Llama("Auto").OnGpu&&!Compute.Llama("CPU").OnGpu&&Compute.Llama("Auto").Exe==Compute.CpuRuntime,"Auto uses the CPU runtime when there is no GPU");
            bool failed=false;try{Compute.Llama("GPU");}catch(FileNotFoundException){failed=true;}Check(failed,"GPU without a GPU is reported, not silently replaced");
            Compute.GpuProbe=()=>true;
            var gpu=Compute.Llama("Auto");Check(gpu.OnGpu&&gpu.GpuLayers>0&&gpu.Exe==Compute.GpuRuntime&&gpu.Label=="GPU"&&Compute.Llama("GPU").OnGpu&&!Compute.Llama("CPU").OnGpu,"Auto and GPU use the Vulkan runtime with all layers on the GPU, CPU never does");
            Check(!Compute.Llama("Auto",autoGpu:false).OnGpu&&Compute.Llama("GPU",autoGpu:false).OnGpu,"Auto without GPU preference (summary) stays on the CPU, a chosen GPU is still honoured");
            Check(Compute.CanFallBack("Auto",gpu)&&!Compute.CanFallBack("GPU",gpu)&&!Compute.CanFallBack("CPU",Compute.CpuPlan)&&!Compute.CpuPlan.OnGpu,"Only Auto falls back to the CPU when the GPU does not start");
        }finally{Compute.GpuProbe=saved;}
        // Load display maths.
        Check(HardwareSampler.CpuUsage(0,0,0,50,100,0) is {} cpu&&Math.Abs(cpu-50)<.01&&HardwareSampler.CpuUsage(10,0,0,5,5,5)==null,"CPU load from the system times");
        Check(HardwareSampler.GpuUsage([("pid_1_luid_0x00000000_0x0000a1_phys_0_eng_0_engtype_3D",30),("pid_2_luid_0x00000000_0x0000a1_phys_0_eng_0_engtype_3D",20),("pid_3_luid_0x00000000_0x0000a1_phys_0_eng_1_engtype_Copy",40)])==50&&HardwareSampler.GpuUsage([("other",5)])==null,"GPU load: processes on one engine add up, the busiest engine is shown");
        Check(MainWindow.BacklogFraction(15,30)==.5&&MainWindow.BacklogFraction(99,30)==1&&MainWindow.BacklogFraction(-1,30)==0,"Backlog bar fraction is clamped");
    }
}
