namespace TkaScribe;

// 0.14.0.0 (user request 2026-12-09): the model that made a transcript or translation, shortened for file names
// ("…_ParakeetU.txt", "….translation-German_TGemma4B.txt"). Short, readable, only letters and digits; unknown ids give "".
internal static class ModelCodes
{
    static readonly Dictionary<string,string> codes=new(StringComparer.OrdinalIgnoreCase){
        ["parakeet-ultra"]="ParakeetU",["parakeet"]="ParakeetV3",["nemotron"]="Nemotron35",
        ["whisper"]="WhisperM",["whisper-base"]="WhisperB",["whisper-large-v3"]="WhisperL3",["qwen3-asr"]="QwenASR",["cohere-2"]="Cohere2",["cohere-nano"]="CohereNano",[TinyAsr.Id]="TinyASR",
        [ModelStore.TranslationPackage]="TGemma4B",[ModelStore.TranslationLarge]="TGemma12B",
    };
    internal static string Of(string? id)=>id!=null&&codes.TryGetValue(id,out var code)?code:"";
    internal static IReadOnlyDictionary<string,string> All=>codes;
}
