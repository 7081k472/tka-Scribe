namespace TkaScribe;

internal sealed class NemotronOptions

{

    public int RightContextFrames {get;set;}=1;

    public int EndpointSilenceMs {get;set;}=800;

}

internal sealed class ParakeetOptions

{

    public int WindowSeconds {get;set;}=4;

    public int LeftContextSeconds {get;set;}=2;

    public double RightContextSeconds {get;set;}=1;

    // After a paragraph is complete it is recognised once more in one piece (long context, no window borders) and the better text replaces the live text.
    public bool SecondPass {get;set;}=false;

}

internal class WhisperOptions

{

    public int WindowSeconds {get;set;}=6;

    public int EndpointSilenceMs {get;set;}=1000;

    public int CpuThreads {get;set;}=0;

}

// 0.15.6.0: TinyASR; the languages spoken in the meetings decide which packages are downloaded and loaded.
internal sealed class TinyAsrOptions : WhisperOptions
{
    public TinyAsrOptions(){WindowSeconds=10;EndpointSilenceMs=600;}
    public string[] Languages {get;set;}=[..TinyAsr.DefaultLanguages];
}

internal sealed class ModelOptions

{

    public string SelectedModel {get;set;}="parakeet-ultra";

    public string Acceleration=>"automatic";

    // Where the selected recognition model runs: Auto (default, measured on this PC), CPU or GPU (see Compute.cs).
    public string Backend {get;set;}=Compute.Auto;
    // 0.14.0.6: graph nodes each scheduler of the Parakeet/Nemotron runtime is created for; decides how much memory it reserves (NativeMemory.cs).
    public int SchedulerNodes {get;set;}=NativeMemory.DefaultNodes;

    public NemotronOptions Nemotron {get;set;}=new();

    public ParakeetOptions Parakeet {get;set;}=new();

    public WhisperOptions Whisper {get;set;}=new();

    public WhisperOptions WhisperBase {get;set;}=new(){WindowSeconds=4,EndpointSilenceMs=600};

    // 0.14.0.0: Whisper Large v3 transcribes in the original language, in larger chunks than Medium.
    public WhisperOptions WhisperLarge {get;set;}=new(){WindowSeconds=10,EndpointSilenceMs=1000};

    // Qwen3-ASR transcribes whole chunks (up to the window length, or at a pause) like Whisper does; it uses the same kind of settings.
    public WhisperOptions QwenAsr {get;set;}=new(){WindowSeconds=10,EndpointSilenceMs=1000};

    // 0.15.0.0: Cohere Transcribe 2 works chunk by chunk too.
    public WhisperOptions Cohere {get;set;}=new(){WindowSeconds=10,EndpointSilenceMs=1000};
    // 0.15.0.2: Cohere Transcribe 2 Nano has its own parameters (same runtime, same defaults).
    public WhisperOptions CohereNano {get;set;}=new(){WindowSeconds=10,EndpointSilenceMs=1000};

    public TinyAsrOptions Tiny {get;set;}=new();

    [System.Text.Json.Serialization.JsonIgnore] public WhisperOptions TranslationOptions=>SelectedModel==TinyAsr.Id?Tiny:SelectedModel=="whisper-base"?WhisperBase:SelectedModel=="qwen3-asr"?QwenAsr:SelectedModel=="cohere-2"?Cohere:SelectedModel=="cohere-nano"?CohereNano:SelectedModel=="whisper-large-v3"?WhisperLarge:Whisper;

    // The header selector deliberately changes only the selected ID. All model
    // option instances and values are retained; parameter editing lives in Settings.
    public void Select(string id){
        if(!ModelCatalog.All.Any(model=>model.Id==id))throw new InvalidDataException("Unknown transcription model.");
        SelectedModel=id;
    }

    // Repair only invalid fields from hand-edited/older settings; retain valid preferences.
    public void Normalize(){
        Tiny??=new();Tiny.Languages=TinyAsr.Normalize(Tiny.Languages);Nemotron??=new();Parakeet??=new();Whisper??=new();WhisperBase??=new(){WindowSeconds=4,EndpointSilenceMs=600};QwenAsr??=new(){WindowSeconds=10,EndpointSilenceMs=1000};Cohere??=new(){WindowSeconds=10,EndpointSilenceMs=1000};CohereNano??=new(){WindowSeconds=10,EndpointSilenceMs=1000};WhisperLarge??=new(){WindowSeconds=10,EndpointSilenceMs=1000};Backend=Compute.Backend(Backend);if(!NativeMemory.Choices.Contains(SchedulerNodes))SchedulerNodes=NativeMemory.DefaultNodes;
        if(!new[]{0,1,3,6,13}.Contains(Nemotron.RightContextFrames))Nemotron.RightContextFrames=1;
        if(!new[]{400,800,1200,2000}.Contains(Nemotron.EndpointSilenceMs))Nemotron.EndpointSilenceMs=800;
        if(!new[]{2,4,6,8}.Contains(Parakeet.WindowSeconds))Parakeet.WindowSeconds=4;
        if(!new[]{0,1,2}.Contains(Parakeet.LeftContextSeconds))Parakeet.LeftContextSeconds=2;
        if(!new[]{0d,.5,1}.Contains(Parakeet.RightContextSeconds))Parakeet.RightContextSeconds=1;
        foreach(var options in new[]{Whisper,WhisperBase,QwenAsr,WhisperLarge,Cohere,CohereNano,Tiny}){
            if(!new[]{4,6,8,10,15,20,30}.Contains(options.WindowSeconds))options.WindowSeconds=ReferenceEquals(options,WhisperBase)?4:ReferenceEquals(options,QwenAsr)||ReferenceEquals(options,Cohere)||ReferenceEquals(options,CohereNano)||ReferenceEquals(options,WhisperLarge)||ReferenceEquals(options,Tiny)?10:6;
            if(!new[]{600,1000,1600}.Contains(options.EndpointSilenceMs))options.EndpointSilenceMs=ReferenceEquals(options,WhisperBase)||ReferenceEquals(options,Tiny)?600:1000;
            if(!new[]{0,2,4,6,8}.Contains(options.CpuThreads))options.CpuThreads=0;
        }
    }
    public void Validate(){

        if(!Models.Known(SelectedModel))throw new InvalidDataException("Unknown transcription model.");

        if(Nemotron==null||Parakeet==null||Whisper==null||WhisperBase==null||QwenAsr==null||WhisperLarge==null||Cohere==null||CohereNano==null||Tiny==null)throw new InvalidDataException("Missing model parameters.");
        if(!NativeMemory.Choices.Contains(SchedulerNodes))throw new InvalidDataException("Invalid number of calculation steps.");

        foreach(var options in new[]{Whisper,WhisperBase,QwenAsr,WhisperLarge,Cohere,CohereNano,Tiny})if(!new[]{4,6,8,10,15,20,30}.Contains(options.WindowSeconds)||!new[]{600,1000,1600}.Contains(options.EndpointSilenceMs)||!new[]{0,2,4,6,8}.Contains(options.CpuThreads))throw new InvalidDataException("Invalid Whisper window, silence or CPU setting.");

        if(!new[]{0,1,3,6,13}.Contains(Nemotron.RightContextFrames)||!new[]{400,800,1200,2000}.Contains(Nemotron.EndpointSilenceMs))throw new InvalidDataException("Invalid Nemotron context or endpoint setting.");

        if(!new[]{2,4,6,8}.Contains(Parakeet.WindowSeconds)||!new[]{0,1,2}.Contains(Parakeet.LeftContextSeconds)||!new[]{0d,.5,1}.Contains(Parakeet.RightContextSeconds))throw new InvalidDataException("Invalid Parakeet window or context setting.");

    }

}

internal static class Models

{

    public static bool IsWhisper(string id)=>id is "whisper" or "whisper-base" or "whisper-large-v3"; // whisper.cpp runtime
    // Whisper models that translate into English (Medium, Base); Large v3 (0.14.0.0) keeps the original language.
    public static bool Translates(string id)=>id is "whisper" or "whisper-base";

    // Qwen3-ASR runs in the llama.cpp runtime of the summary (audio projector), chunk by chunk, in original language.
    public static bool IsQwenAsr(string id)=>id=="qwen3-asr";

    // 0.15.0.0: Cohere Transcribe 2 runs in transcribe.cpp (CohereTranscription.cs), chunk by chunk, in original language, with word times.
    public static bool IsCohere(string id)=>id is "cohere-2" or "cohere-nano"; // 0.15.0.2: Nano (450M) uses the same runtime

    // Models that transcribe whole chunks in a helper process and are fed through the disk spool (Whisper, Qwen3-ASR, Cohere).
    public static bool IsChunked(string id)=>IsWhisper(id)||IsQwenAsr(id)||IsCohere(id)||IsTinyAsr(id);

    // 0.15.6.0: TinyASR runs inside the worker process (TinyAsr.cs), chunk by chunk, in original language, with word times.
    public static bool IsTinyAsr(string id)=>id==TinyAsr.Id;

    // Parakeet Ultra keeps the Parakeet TDT v3 architecture, tokenizer and window parameters.
    public static bool IsParakeet(string id)=>id is "parakeet" or "parakeet-ultra";

    public static bool Known(string? id)=>id is "parakeet-ultra" or "nemotron" or "parakeet" or "whisper" or "whisper-base" or "whisper-large-v3" or "qwen3-asr" or "cohere-2" or "cohere-nano" or TinyAsr.Id;

    public static string Name(string id)=>id switch{"whisper-base"=>"Whisper Base · English translation","whisper"=>"Whisper Medium · English translation","parakeet"=>"Parakeet TDT 0.6B v3","parakeet-ultra"=>"Parakeet Ultra","qwen3-asr"=>"Qwen3-ASR 1.7B","cohere-2"=>"Cohere Transcribe 2","cohere-nano"=>"Cohere Transcribe 2 Nano","whisper-large-v3"=>"Whisper Large v3",TinyAsr.Id=>"TinyASR",_=>"Nemotron 3.5 Streaming 0.6B"};

    public static string FileName(string id)=>(ModelStore.Find(id)??ModelStore.Get("nemotron")).Files[0].Name;

    public static string PathFor(string id)=>Path.Combine(ModelStore.Folder,FileName(id));

    public static string IdFor(string path)=>ModelStore.Of(ModelStore.Recognition).FirstOrDefault(x=>x.Files[0].Name==Path.GetFileName(path))?.Id??throw new InvalidDataException("Unknown model file.");

    public static string Hash(string id)=>(ModelStore.Find(id)??ModelStore.Get("nemotron")).Files[0].Sha256;

}



