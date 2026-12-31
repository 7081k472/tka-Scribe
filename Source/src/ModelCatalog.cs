using System.Reflection;
namespace TkaScribe;

internal sealed record RecognitionProfile(string Id,string ShortName,string ExactName,string Languages,bool Glossary,int Accuracy,int Speed,string Character,string Revision)
{
    public string HeaderLanguages=>Id=="nemotron"?"28 languages":Languages;
    public bool Translates=>Models.Translates(Id);
    public string Output=>Translates?"English translation":"Original language";
    public string GlossaryLabel=>"Glossary: "+(Glossary?"Yes":"No");
    public string Facts=>$"{Languages} · {Output} · {GlossaryLabel}";
    public string Identity=>$"{ExactName}\n{Facts}\n{Character}\nWeights: {Models.FileName(Id)}\nSHA-256: {Models.Hash(Id)}\n{Revision}\n"+(Models.IsWhisper(Id)?"Runtime: whisper.cpp b5907 (5eaee0cc9024eb9e9a99469199920c8b7f5cb9ec)":Models.IsQwenAsr(Id)?"Runtime: llama.cpp b13368 (multimodal audio, the runtime of the summary models)":Models.IsCohere(Id)?"Runtime: transcribe.cpp 0.6.0":Models.IsTinyAsr(Id)?"Runtime: tinyasr (c2e03f26442ab2e4b9e14c3919a85eede2f86d84)":"Runtime: NeMo-Speech.cpp 0.4.0");
}

// Ordinal guidance, deliberately not percentages or a claim of one universal
// benchmark. The embedded comparison records sources, task differences and the
// short local timing fixture used to corroborate processing-speed categories.
internal static class ModelCatalog
{
    // Both are recommended (user decision 2026-12-31): Parakeet Ultra is included and the default, TinyASR is much smaller; the first start offers the choice.
    internal static bool Recommended(string id)=>id is "parakeet-ultra" or TinyAsr.Id;
    internal static readonly RecognitionProfile[] All=[
        new("parakeet-ultra","Parakeet Ultra","Parakeet Ultra 0.6B · Q8_0","25 languages",false,5,5,"Default · Moondream post-trained Parakeet TDT v3 · Window-based updates","Moondream revision 73175eb7 · community NeMo-Speech.cpp Q8_0 conversion dawsonvosburg/parakeet-ultra-gguf bb2ab0a6c9ba509e28abb1d258bb74e65ec93512 (voice-activity head not included)"),
        new("parakeet","Parakeet TDT v3","Parakeet TDT 0.6B v3 · Q8_0","25 languages",false,4,5,"High-throughput European transcription · Window-based updates","NVIDIA revision: 541d1f99c6b0c3cd0b11a95167540bb8edefd82b"),
        new("nemotron","Nemotron 3.5","Nemotron 3.5 ASR Streaming 0.6B · Q8_0","28 languages / 32 locales",true,3,3,"Native streaming · Lowest first-text delay · Glossary hints","NVIDIA revision: ea30d66debe3740a08b573244286791d423d6b3e"),
        new("whisper","Whisper Medium","Whisper Medium multilingual · 769M · Q4_1","99 languages",false,4,1,"Higher-quality English translation · High compute cost","Original multilingual Medium weights (not medium.en; no numbered v2/v3 release). Handy byte-identical Q4_1 distribution."),
        new("whisper-base","Whisper Base","Whisper Base multilingual · 74M · Q5_1","99 languages",false,2,4,"Compact English translation · Faster, lower accuracy than Medium","Original multilingual Base weights (not base.en; no numbered v2/v3 release). Official GGML Q5_1 distribution."),
        new("whisper-large-v3","Whisper Large v3","Whisper Large v3 multilingual · 1.55B · Q5_0","99 languages",false,4,1,"Original language · 99 languages · Highest compute cost of all models","OpenAI openai/whisper-large-v3 (MIT); official whisper.cpp GGML Q5_0 conversion ggerganov/whisper.cpp revision 5359861c739e955e79d9a303bcbc70fb988958b1. Speed rating: larger than Medium (1/5, measured); accuracy from published figures, not measured here."),
        new("qwen3-asr","Qwen3-ASR","Qwen3-ASR 1.7B · Q8_0","30 languages",false,4,2,"Original language · Chunked decoding · Higher compute cost, estimated","Alibaba Qwen/Qwen3-ASR-1.7B (Apache-2.0); GGUF Q8_0 with audio projector by ggml-org, revision 36a678687ba7d07a74ca70ccb0e36902e005fb80. Ratings are estimates from published figures, not local measurements."),
        new("cohere-2","Cohere 2","Cohere Transcribe 2.0 · 2.1B · Q8_0","14 languages",false,5,3,"Original language · Chunked decoding · High accuracy, high compute cost","Cohere Labs Cohere Transcribe 2.0 (Apache-2.0); GGUF Q8_0 by handy-computer, revision c5ee570b152bafdede71a08da15a10526d889209. Accuracy from published figures (FLEURS German 3.3% WER), not measured here; speed measured on the development PC. Not for Russian or Ukrainian."),
        new("cohere-nano","Cohere Nano","Cohere Transcribe 2.0 Nano · 450M · Q8_0","14 languages",false,4,4,"Original language · Chunked decoding · Smaller and faster than Cohere 2","Cohere Labs Cohere Transcribe 2.0 Nano (Apache-2.0); GGUF Q8_0 by handy-computer, revision e964315c3683c5c767418452ccce0819f455ac11. Accuracy from published figures (FLEURS 14-language average 4.5% WER, Cohere's own runs), not measured here; speed estimated from size. Not for Russian or Ukrainian."),
        // 0.15.6.0 (user request 2026-12-31)
        new(TinyAsr.Id,"TinyASR","TinyASR · 1 small model per language group · INT4 (Q4)","74 languages",false,3,5,"Original language · Chunked decoding · Very small and fast; downloads only the languages you choose","Telegram Messenger TinyASR (Apache-2.0), revision "+TinyAsr.Revision+"; the SHA-256 above is that of the language detection, every language package has its own. Accuracy from published figures (FLEURS word error rate: English 7.8%, German 7.7%, French 8.8%, Spanish 5.7%), not measured here; speed measured on the development PC with German and English samples.")
    ];
    internal static RecognitionProfile Get(string id)=>All.First(x=>x.Id==id);
    internal const string RatingNote="Relative guidance, not accuracy percentages. Accuracy varies by language, audio and task; Whisper Medium and Base translate into English; the other models transcribe the original language. Speed means processing throughput, not first-text delay. Hardware, acceleration and saved window/context settings change actual performance.";
    internal static string Evidence(){using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("TkaScribe.ModelComparison.md")??throw new IOException("Bundled model comparison is missing.");using var reader=new StreamReader(input);return reader.ReadToEnd();}
}
