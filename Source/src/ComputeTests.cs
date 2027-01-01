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
            var start=new System.Diagnostics.ProcessStartInfo();gpu.Apply(start);var plain=new System.Diagnostics.ProcessStartInfo();Compute.CpuPlan.Apply(plain);Check(string.Join(" ",start.ArgumentList)=="-ngl auto --fit on"&&string.Join(" ",plain.ArgumentList)=="-ngl 0","0.15.6.3: on the GPU llama.cpp fits the model into the free graphics memory; the CPU plan uses none");
            Measured();
            Check(Compute.CanFallBack("Auto",gpu)&&!Compute.CanFallBack("GPU",gpu)&&!Compute.CanFallBack("CPU",Compute.CpuPlan)&&!Compute.CpuPlan.OnGpu,"Only Auto falls back to the CPU when the GPU does not start");
        }finally{Compute.GpuProbe=saved;}
        // Load display maths.
        Check(HardwareSampler.CpuUsage(0,0,0,50,100,0) is {} cpu&&Math.Abs(cpu-50)<.01&&HardwareSampler.CpuUsage(10,0,0,5,5,5)==null,"CPU load from the system times");
        Check(HardwareSampler.GpuUsage([("pid_1_luid_0x00000000_0x0000a1_phys_0_eng_0_engtype_3D",30),("pid_2_luid_0x00000000_0x0000a1_phys_0_eng_0_engtype_3D",20),("pid_3_luid_0x00000000_0x0000a1_phys_0_eng_1_engtype_Copy",40)])==50&&HardwareSampler.GpuUsage([("other",5)])==null,"GPU load: processes on one engine add up, the busiest engine is shown");
        Check(MainWindow.BacklogFraction(15,30)==.5&&MainWindow.BacklogFraction(99,30)==1&&MainWindow.BacklogFraction(-1,30)==0,"Backlog bar fraction is clamped");
    }
    // 0.15.6.3 (user request 2026-12-31): Auto takes what was measured on this PC, for every llama.cpp model (GpuProbe says there is a GPU).
    static void Measured(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-llama-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string model=Path.Combine(folder,"model.gguf");File.WriteAllText(model,"x");
        string? before=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT");var busy=LlamaAcceleration.Busy;Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",folder);
        try{
            var work=LlamaWork.Summary;int probes=0;bool recording=true;LlamaAcceleration.Busy=()=>recording;LlamaAcceleration.VulkanDevicesForTest=[new(0,"Integrated",1,1,1),new(1,"Card",1,1,2,true)];
            LlamaMeasured? Speed(LlamaMeasured c,double integrated,double card,double cpu){probes++;double s=c.Backend=="cpu"?cpu:c.Device==1?card:integrated;return s<=0?null:c with{Seconds=s,ReadPerSecond=100,WritePerSecond=10};}
            Compute.LlamaPlan Choose(LlamaWork w,int threads=4,string backend="Auto")=>LlamaAcceleration.Select(backend,model,w,threads,null,CancellationToken.None).GetAwaiter().GetResult();
            LlamaAcceleration.ProbeForTest=(c,_)=>Task.FromResult(Speed(c,8,3,20));
            Check(!Choose(work).OnGpu&&Choose(LlamaWork.Translation).OnGpu&&probes==0,"While something is recorded nothing is measured; until then the summary stays on the CPU, the translation uses the GPU");
            recording=false;var fast=Choose(work);Check(fast.OnGpu&&fast.Device==1&&fast.DeviceName=="Card"&&probes==3,"The fastest of all graphics cards and the CPU is used");
            Check(Choose(work).Device==1&&probes==3&&!LlamaAcceleration.NeedsMeasuring("Auto",model,work,4),"The result is kept and not measured again");
            var start=new System.Diagnostics.ProcessStartInfo();fast.Apply(start);Check(start.Environment["GGML_VK_VISIBLE_DEVICES"]=="1","The measured graphics card is the one that is used");
            LlamaAcceleration.ProbeForTest=(c,_)=>Task.FromResult(Speed(c,30,0,20));Check(!Choose(LlamaWork.Speech).OnGpu&&probes==6,"A slower GPU and one that does not work lose against the CPU");
            Check(Choose(LlamaWork.Speech,4,"GPU").OnGpu&&!Choose(work,4,"CPU").OnGpu&&probes==6,"A processor chosen in the settings is used without measuring");
            LlamaAcceleration.ProbeForTest=async(c,token)=>{probes++;recording=true;await Task.Delay(5000,token);return c with{Seconds=1};};
            Check(!Choose(work,2).OnGpu&&probes==7&&LlamaAcceleration.NeedsMeasuring("Auto",model,work,2),"A recording that begins stops the measuring; it is done another time");
            Check(LlamaWork.Summary.Seconds(1203,42)<LlamaWork.Summary.Seconds(191,33)&&LlamaWork.Translation.Seconds(100,10)==9.5,"The comparison weighs reading and writing like a typical request");
        }finally{LlamaAcceleration.ProbeForTest=null;LlamaAcceleration.VulkanDevicesForTest=null;LlamaAcceleration.Busy=busy;Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_DIAGNOSTICS_ROOT",before);try{Directory.Delete(folder,true);}catch(IOException){}}
    }
}
