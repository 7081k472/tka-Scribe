using System.Windows.Threading;
namespace TkaScribe;
// 0.15.6.3 (user request 2026-12-31): the chosen language models are measured once on the CPU and the graphics card while the app has nothing to do,
// so a meeting does not have to wait for it (LlamaAcceleration). A recording, a dictation or a file that begins stops the measuring at once.
internal sealed partial class MainWindow
{
    readonly HashSet<string> measuredHere=new();bool measuring;
    bool Working=>RecordingActive||fileJob||DictationActive||ending||closing;
    void SetUpMeasuring(){
        Func<bool> busy=()=>Working;LlamaAcceleration.Busy=busy;var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(30)};timer.Tick+=(_,_)=>_=MeasureWhenIdle();timer.Start();
        Closed+=(_,_)=>{timer.Stop();if(LlamaAcceleration.Busy==busy)LlamaAcceleration.Busy=()=>true;};
    }
    // The chosen models that have no result yet, one at a time; each is tried once per session. Not on battery (the PC runs slower then) and not
    // when the memory is tight, because the result would say nothing about normal use.
    async Task MeasureWhenIdle(){
        if(measuring||Working||!summaryTask.IsCompleted||HelpOpen||System.Windows.SystemParameters.PowerLineStatus==System.Windows.PowerLineStatus.Offline)return;measuring=true;
        try{
            foreach(var (backend,model,work,threads) in ModelsToMeasure(settings)){
                if(Working||!measuredHere.Add(work.Name+Path.GetFileName(model)))continue;
                bool needed=await Task.Run(()=>LlamaAcceleration.NeedsMeasuring(backend,model,work,threads));
                if(!needed||MemoryCheck.Read() is {} memory&&(ulong)MemoryCheck.Need([model],4096)>memory.Available)continue;
                await Task.Run(()=>LlamaAcceleration.Select(backend,model,work,threads,null,CancellationToken.None));
                if(Working)measuredHere.Remove(work.Name+Path.GetFileName(model)); // interrupted: once more later
                return; // the next model with the next tick
            }
        }catch(Exception fault){Faults.Note("measuring a model",fault);}finally{measuring=false;}
    }
    internal static IEnumerable<(string? Backend,string Model,LlamaWork Work,int Threads)> ModelsToMeasure(AppSettings settings){
        if(ModelStore.SummaryFor(settings.Summary.Model) is {} summary&&ModelStore.Installed(summary.Id))yield return (settings.Summary.Backend,Path.Combine(ModelStore.Folder,summary.Files[0].Name),LlamaWork.Summary,settings.Summary.CpuThreads);
        if(ModelStore.TranslationOf(settings.Translation.Model) is {} translation&&ModelStore.Installed(translation.Id))yield return (settings.Translation.Backend,ModelStore.PathOf(translation.Files[0]),LlamaWork.Translation,Math.Clamp(settings.Translation.CpuThreads,1,8));
        string recognition=settings.Recognition.SelectedModel;if(Models.IsQwenAsr(recognition)&&ModelStore.Installed(recognition)){int threads=settings.Recognition.TranslationOptions.CpuThreads;yield return (settings.Recognition.Backend,Models.PathFor(recognition),LlamaWork.Speech,threads>0?threads:4);}
    }
}
