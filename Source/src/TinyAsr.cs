using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TkaScribe;

// 0.15.6.0 (user request 2026-12-31): TinyASR, small INT4 models with one package per group of languages. Only the packages of the languages
// chosen for the meetings are downloaded, and a package is loaded into memory only when its language is heard for the first time.
// The runtime (Program/TinyAsr/tinyasr.dll) is built from the pinned source (scripts/build-tinyasr.ps1); it has no dependencies of its own and
// therefore runs inside the recognition worker process.
internal sealed record TinyPack(string Id,long Bytes,string Sha256,string Names)
{
    internal (string Code,string Name)[] Languages=>Names.Split(',').Select(x=>x.Split(':')).Select(x=>(x[0],x[1])).ToArray();
    internal ModelFile File=>new("tinyasr-"+Id+".tzf.gz",Bytes,Sha256,TinyAsr.Source+Id+".tzf.gz");
}
internal static class TinyAsr
{
    internal const string Id="tinyasr",Revision="0b8ad96c026b90e3d47e20fa2b3d7b0c87a68239",Source="https://huggingface.co/TelegramMessenger/TinyASR/resolve/"+Revision+"/models/";
    // The codes are those of the model files. A language in several packages: the first one listed, unless another one is needed anyway (PacksFor).
    internal static readonly TinyPack[] Packs=[
        new("en-es-it-pt",32201841,"7f2dcfcf16abd076769291aff538afa48ae08697c1ec69b90c7b9896f28b2e20","en:English,es:Spanish,it:Italian,pt:Portuguese"),
        new("en-ru-uk",33400935,"5215d4e6c90b9c119f1267862d83833ba5b6ea9c28c5df4ebefe4265e26f2f53","en:English,ru:Russian,uk:Ukrainian"),
        new("fr-de",32274593,"bad824503ae2250abab9004e36e863746e540209e01200a2294314e185a6b226","fr:French,de:German"),
        new("nl-sv-no-da-is-af",38278216,"f3953e13b986071c11fc333ae6d9ca973fc0a67e9364fb5203e4ac7082e8d234","nl:Dutch,sv:Swedish,no-Bokmål:Norwegian (Bokmål),no-Nynorsk:Norwegian (Nynorsk),da:Danish,is:Icelandic,af:Afrikaans"),
        new("pl-cs-sk",31813763,"66ecf9a7b787e9dc77e8b1eb56357e38f309101ea8c531825b34961f8da891fd","pl:Polish,cs:Czech,sk:Slovak"),
        new("bg-sr-hr-bs-sl-mk",36792910,"5a0818f88129b4ca15a6e5684901329a056661d9b8b8025d69ac8bb242d9d189","bg:Bulgarian,sr:Serbian (Cyrillic),sr_latn:Serbian (Latin),hr:Croatian,bs:Bosnian,sl:Slovenian,mk:Macedonian"),
        new("hu-fi-et",37774766,"1a9748a89206e1dd0d34111d36e9c26e6ce81118da9258287601adcaaebca353","hu:Hungarian,fi:Finnish,et:Estonian"),
        new("ro-sq",36809390,"3ded1e7a2330cf38ebabbf1521d90f91ab6f3c32fbf01be009910fc190546d91","ro:Romanian,sq:Albanian"),
        new("el",35845004,"d3f8672c1908d2bcc34c92ee33b32ea89deea0c0e94559b923d5b4a7f3cc2361","el:Greek"),
        new("lt-lv",36807639,"908d833e27a77289c20ff114b9567e45836d33eb7b79af037df649906b7d6991","lt:Lithuanian,lv:Latvian"),
        new("be",36771925,"550c75a2e67f7d9a8f9a294a30d174ea3d4e6823035ce7905581f034c406f744","be:Belarusian"),
        new("tr-az",31313496,"8c24de3262e4615cb0734a32be7ebf9e48eaddf60d9a9bfd4f95d16bb0691a78","tr:Turkish,az:Azerbaijani"),
        new("ar",31288180,"ab77dcb6a17fd2b4b0d0ecf1534f6b1147ab28dbabcd6e5a4c4340bdd5eeb4e3","ar:Arabic"),
        new("he",37799563,"dcda824d137c690816796803af6dfccaab82beb3a1d9387e446803b12aa2d365","he:Hebrew"),
        new("fa",35815690,"88dce8f9af55e337f325834222808017fe5764a35e5a8ac52375b4779808e71f","fa:Persian"),
        new("ku",36787158,"142e1985f19571e75761fecd7d40d27d67f6c21090e4245cdebbb28205b08ae8","ku-Kurmanji:Kurdish (Kurmanji),ku-Sorani:Kurdish (Sorani)"),
        new("ka-hy",36813389,"28977ea8f4dae34968e1bc8f717dc8c34773fdbad97e5991c4fa369e22e5d73b","ka:Georgian,hy:Armenian"),
        new("kk-ky",37766858,"9af0bc3bb49824d7c5e02a9f81118b19d5d8984af75479a8ab18e8e0ccc7bd12","kk:Kazakh,ky:Kyrgyz"),
        new("uz",34192838,"28593eb4d94907077162a508c3953913e25ee1ae7e1c49888812e86e4a955546","uz-Latn:Uzbek (Latin),uz-Cyrl:Uzbek (Cyrillic)"),
        new("tg",36742394,"362f72d70df36b7c7dfeb78b440165d2c3035468dcb39eed0997aa371ebe2f69","tg:Tajik"),
        new("tk",36778359,"17c8a03f92f6a80f3d20536fea81b685b8fe801f7b2226c767cf0f27fb27c967","tk:Turkmen"),
        new("tt-ba",37754681,"3417ec872ce7cd9fff0935534a01d788d05b66d5c3e1b6c84f2b46d020442052","tt:Tatar,ba:Bashkir"),
        new("mn",36715471,"4ad0c074a4996f2e7de27a96504b5967fb53dc218b1c701c7c7b34d87f50f295","mn:Mongolian"),
        new("am",36730123,"51a75b6df8bdc1b1d220015c5a9849499dfe63b8e1c59b7e9d4fa5777f6bb827","am:Amharic"),
        new("zh",37248428,"533cd1ccf30fc6f4e0308dfa81f80f0323bacc51a927c1850a24e7a8e176bb59","zh-Hans:Chinese (Simplified),zh-Hant:Chinese (Traditional)"),
        new("yue",39728127,"8e7cce5aed5c546930259bb7f0eb5073b72194c2a403775b5b30e00c32fec29e","yue:Cantonese"),
        new("ja",38764152,"a45ae9ceefd835f445129186d305162ee40a2c7603b2c8bd762e4a51cbb303d7","ja:Japanese"),
        new("ko",37771646,"90628502ceb88b0d06f7d47a0d01f2a2c5be7ff5df940050c8a58837396a24f0","ko:Korean"),
        new("vi",36794068,"57435cb0ccc03aabd571b15fe550dcb5474f7abc75d4e7f541aaa7d5cf6d25fe","vi:Vietnamese"),
        new("th-lo",36804870,"0293cfe94a3a344c308365e348570427d6436f7bcc737da961d69eedc4c2b7d8","th:Thai,lo:Lao"),
        new("my",35838550,"d0deec7b8c745e5f66424c3b98e745d300b0c5f881372a040216dfcbdffda7ce","my:Burmese"),
        new("en-km",30127841,"3c967ecf85208ef859f8610084df306b844f01a82f072aeda1413f960774d590","km:Khmer"),
        new("id-ms",31307736,"5f4dc3a9a59b4ffbac3dfcef3cbd487c1859cb3967f38c1400e7a85230ae7eac","id:Indonesian,ms:Malay"),
        new("hi-mr-ur",31845582,"e3e961db0dfb0fc7508b70015280a1e7aae97d5a458840ca08b7d475e59a94ed","hi:Hindi,mr:Marathi,ur:Urdu"),
        new("bn",35834382,"acf676cdf33b97072f83224a5af7af105f1a4d86d7e448b6a4afc5d387cba791","bn:Bengali"),
        new("gu-bn-pa-si-or-as",38290793,"5199fb8981ed019731d7baa1b078043607814b9c10ee76f0ef741a4583d9c83d","gu:Gujarati,bn:Bengali,pa:Punjabi,si:Sinhala,or:Odia,as:Assamese"),
        new("ta-te-kn-ml",38749394,"650a602c38c3472f0edc7aed79419fa059dc1b8887dc2e49e2333503add04853","ta:Tamil,te:Telugu,kn:Kannada,ml:Malayalam"),
    ];
    internal static readonly ModelFile Lid=new("tinyasr-language.bin.gz",3877996,"40237963d6012b31ac8a62a3efe887f0a1a1a07ed6dd99bf0b3e48b739029876",Source+"tinylid.bin.gz"),
        Vad=new("tinyasr-vad.onnx.gz",1936861,"4f4fd094f7d05a852d037c5c190c91fd2c0b87047f4f788da63ad7322e7fbc13",Source+"silero_vad.onnx.gz");
    internal static readonly string[] DefaultLanguages=["de","en"];
    internal static readonly (string Code,string Name)[] Languages=Packs.SelectMany(p=>p.Languages).DistinctBy(l=>l.Code).ToArray();
    internal static string NameOf(string code)=>Languages.FirstOrDefault(l=>l.Code==code).Name??code;
    // Spelling variants sound the same ("zh-Hans", "zh-Hant"): the language detection knows only the language, so one variant can be chosen.
    // The two Kurdish languages are told apart by ear.
    internal static string Spoken(string code)=>code.StartsWith("ku-",StringComparison.Ordinal)?code:code.Split('-','_')[0];
    internal static string[] Normalize(IEnumerable<string>? codes){
        var known=(codes??[]).Where(c=>Languages.Any(l=>l.Code==c)).DistinctBy(Spoken).ToArray();return known.Length==0?DefaultLanguages:known;
    }
    // The packages the chosen languages need, as few as possible: first the languages that exist in one package only, then the others.
    internal static TinyPack[] PacksFor(IEnumerable<string> codes){
        var needed=new List<TinyPack>();var open=new List<string>();
        foreach(string code in codes){var with=Packs.Where(p=>p.Languages.Any(l=>l.Code==code)).ToArray();if(with.Length==1){if(!needed.Contains(with[0]))needed.Add(with[0]);}else if(with.Length>1)open.Add(code);}
        foreach(string code in open)if(!needed.Any(p=>p.Languages.Any(l=>l.Code==code)))needed.Add(Packs.First(p=>p.Languages.Any(l=>l.Code==code)));
        return needed.ToArray();
    }
    internal static TinyPack PackOf(string code,IEnumerable<string> chosen)=>PacksFor(chosen).First(p=>p.Languages.Any(l=>l.Code==code));
    // What the model list, the download and "installed" refer to: the languages of the saved settings (set by AppSettings.Normalize and the language window).
    static string[] chosen=DefaultLanguages;
    internal static string[] Chosen=>chosen;
    internal static void Use(IEnumerable<string>? codes)=>chosen=Normalize(codes);
    internal static ModelFile[] FilesFor(IEnumerable<string> codes)=>[Lid,Vad,..PacksFor(codes).Select(p=>p.File)];
    internal static ModelFile[] AllFiles=>[Lid,Vad,..Packs.Select(p=>p.File)];
    // Packages on the disk that no chosen language needs.
    internal static ModelFile[] Unused(IEnumerable<string> codes){var needed=FilesFor(codes).Select(f=>f.Name).ToHashSet();return AllFiles.Where(f=>!needed.Contains(f.Name)&&ModelStore.Present(f)).ToArray();}
    // Short form for the chip: "DE EN".
    internal static string Short(IEnumerable<string> codes)=>string.Join(" ",codes.Select(c=>Spoken(c).Split('-')[0].ToUpperInvariant()));
    // Downloads what the chosen languages still need. A download that is running for other languages is stopped first; its partial file is kept.
    internal static async Task Fetch(){
        for(int i=0;ModelStore.Downloading(Id)&&i<100;i++){ModelStore.Cancel(Id);await Task.Delay(50);}
        if(!ModelStore.Installed(Id))await ModelStore.Download(Id);else ModelStore.NotifyChanged();
    }

    internal static string Library=>Path.Combine(AppContext.BaseDirectory,"TinyAsr","tinyasr.dll");
    internal static byte[] Read(ModelFile file){
        byte[] packed=System.IO.File.ReadAllBytes(ModelStore.PathOf(file));
        if(packed.LongLength!=file.Bytes||Convert.ToHexString(SHA256.HashData(packed)).ToLowerInvariant()!=file.Sha256)throw new InvalidDataException("A TinyASR file is damaged: "+file.Name+". Delete TinyASR in Settings › Models and download it again.");
        using var input=new GZipStream(new MemoryStream(packed),CompressionMode.Decompress);using var output=new MemoryStream(packed.Length*5/4);input.CopyTo(output);return output.ToArray();
    }
}

// The native interface (tinyasr.h and tinylid.h, version 10).
internal static class TinyNative
{
    const string D="tinyasr-runtime";const CallingConvention C=CallingConvention.Cdecl;static IntPtr handle;
    internal static void Load(){
        if(handle!=IntPtr.Zero)return;if(!File.Exists(TinyAsr.Library))throw new FileNotFoundException("The TinyASR runtime (Program/TinyAsr) is missing. Extract the complete portable package.");
        handle=NativeLibrary.Load(TinyAsr.Library);uint version=Marshal.GetDelegateForFunctionPointer<VersionOf>(NativeLibrary.GetExport(handle,"tinyasr_version"))();
        if(version!=10)throw new InvalidDataException("The TinyASR runtime does not match this app (version "+version+" instead of 10).");
    }
    internal static T Api<T>(string name) where T:Delegate{Load();return Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(handle,name));}
    [UnmanagedFunctionPointer(C)]internal delegate uint VersionOf();
    [UnmanagedFunctionPointer(C)]internal delegate IntPtr LoadModel(byte[] asr,nuint asrLength,byte[] vad,nuint vadLength,byte[] error,nuint errorLength);
    [UnmanagedFunctionPointer(C)]internal delegate void Free(IntPtr value);
    [UnmanagedFunctionPointer(C)]internal delegate uint Count(IntPtr value);
    [UnmanagedFunctionPointer(C)]internal delegate IntPtr TextAt(IntPtr value,uint index);
    [UnmanagedFunctionPointer(C)]internal delegate void Threads(IntPtr value,uint threads);
    [UnmanagedFunctionPointer(C)]internal delegate IntPtr NewFile(IntPtr model,[MarshalAs(UnmanagedType.LPUTF8Str)]string language,uint beam,byte[] error,nuint errorLength);
    [UnmanagedFunctionPointer(C)]internal delegate void Push(IntPtr file,float[] samples,nuint count);
    [UnmanagedFunctionPointer(C)]internal delegate IntPtr Next(IntPtr file);
    [UnmanagedFunctionPointer(C)]internal delegate IntPtr LoadLid(byte[] model,nuint length);
    [UnmanagedFunctionPointer(C)]internal delegate int SetVad(IntPtr lid,byte[] vad,nuint length);
    [UnmanagedFunctionPointer(C)]internal delegate long Speech(IntPtr lid,float[] audio,nuint count,float[] output);
    [UnmanagedFunctionPointer(C)]internal delegate int Detect(IntPtr lid,float[] audio,nuint count,[MarshalAs(UnmanagedType.LPUTF8Str)]string candidates,byte[] language,nuint languageLength,out float probability);
}

internal sealed class TinyAsrTranscription : IDisposable
{
    readonly string[] languages;readonly uint threads;readonly byte[] vad;IntPtr lid;readonly Dictionary<string,(IntPtr Model,string[] Codes)> loaded=new();
    readonly TinyNative.NewFile newFile=TinyNative.Api<TinyNative.NewFile>("tinyasr_file_new");readonly TinyNative.Push push=TinyNative.Api<TinyNative.Push>("tinyasr_file_push");
    readonly TinyNative.Free finish=TinyNative.Api<TinyNative.Free>("tinyasr_file_finish"),freeFile=TinyNative.Api<TinyNative.Free>("tinyasr_file_free"),freeModel=TinyNative.Api<TinyNative.Free>("tinyasr_free"),freeLid=TinyNative.Api<TinyNative.Free>("tinylid_free");
    readonly TinyNative.Next next=TinyNative.Api<TinyNative.Next>("tinyasr_file_next");readonly TinyNative.Detect detect=TinyNative.Api<TinyNative.Detect>("tinylid_detect");readonly TinyNative.Speech speech=TinyNative.Api<TinyNative.Speech>("tinylid_speech");
    // The packages in memory (for the log and the tests).
    internal IReadOnlyCollection<string> Loaded=>loaded.Keys;
    internal TinyAsrTranscription(IEnumerable<string> chosen,int cpuThreads){
        languages=TinyAsr.Normalize(chosen);threads=(uint)(cpuThreads>0?cpuThreads:4);vad=TinyAsr.Read(TinyAsr.Vad);
        // One language needs no detection and is loaded at once; with several the first words decide what is loaded.
        if(languages.Length==1){Model(languages[0]);return;}
        byte[] model=TinyAsr.Read(TinyAsr.Lid);lid=TinyNative.Api<TinyNative.LoadLid>("tinylid_load")(model,(nuint)model.Length);
        if(lid==IntPtr.Zero||TinyNative.Api<TinyNative.SetVad>("tinylid_set_vad")(lid,vad,(nuint)vad.Length)!=0)throw new InvalidDataException("The TinyASR language detection could not be loaded.");
    }
    (IntPtr Model,string[] Codes) Model(string language){
        var pack=TinyAsr.PackOf(language,languages);if(loaded.TryGetValue(pack.Id,out var ready))return ready;
        byte[] model=TinyAsr.Read(pack.File),error=new byte[512];var handle=TinyNative.Api<TinyNative.LoadModel>("tinyasr_load")(model,(nuint)model.Length,vad,(nuint)vad.Length,error,(nuint)error.Length);
        if(handle==IntPtr.Zero)throw new InvalidDataException("The TinyASR package "+pack.Id+" could not be loaded: "+Text(error));
        TinyNative.Api<TinyNative.Threads>("tinyasr_set_threads")(handle,threads);var text=TinyNative.Api<TinyNative.TextAt>("tinyasr_lang");
        var codes=Enumerable.Range(0,(int)TinyNative.Api<TinyNative.Count>("tinyasr_lang_count")(handle)).Select(i=>Marshal.PtrToStringUTF8(text(handle,(uint)i))??"").ToArray();
        return loaded[pack.Id]=(handle,codes);
    }
    static string Text(byte[] buffer){int end=Array.IndexOf(buffer,(byte)0);return Encoding.UTF8.GetString(buffer,0,end<0?buffer.Length:end);}
    // The code as the model file writes it (letter case and separators differ between packages); otherwise the plain language.
    internal static string CodeIn(string[] codes,string wanted){
        static string Plain(string c)=>c.Replace('_','-').ToLowerInvariant();
        return codes.FirstOrDefault(c=>c==wanted)??codes.FirstOrDefault(c=>Plain(c)==Plain(wanted))??codes.FirstOrDefault(c=>Plain(c)==Plain(TinyAsr.Spoken(wanted)))??codes.FirstOrDefault(c=>Plain(TinyAsr.Spoken(c))==Plain(TinyAsr.Spoken(wanted)))??throw new InvalidDataException("The TinyASR package does not contain "+wanted+".");
    }
    // Measured 2026-12-31 on synthetic speech: from 2 s of speech on the detected language was always right, even with a low probability; in shorter
    // pieces every wrong answer had a probability below 0.35. Short unclear pieces therefore keep the language spoken before.
    internal static string Decide(string? before,string detected,double probability,double seconds)=>before==null||probability>=(seconds>=2?.1:.5)?detected:before;
    string? Language(float[] audio,string? before){
        if(languages.Length==1)return languages[0];
        var heard=new float[audio.Length];long count=speech(lid,audio,(nuint)audio.Length,heard);if(count<=0)return null;
        var answer=new byte[32];string candidates=string.Join(",",languages.Select(TinyAsr.Spoken));
        if(detect(lid,audio,(nuint)audio.Length,candidates,answer,(nuint)answer.Length,out float probability)!=1)return before;
        string code=Text(answer),found=languages.FirstOrDefault(l=>TinyAsr.Spoken(l).Equals(code,StringComparison.OrdinalIgnoreCase))??languages[0];
        return Decide(before,found,probability,count/16000.0);
    }
    internal sealed record Piece(string text,double start,double end,bool join=false);
    // Units written without a space before them belong to the word before.
    internal static TranscribeHost.Answer Join(IEnumerable<Piece> pieces){
        var words=new List<WordTime>();
        foreach(var piece in pieces){string text=piece.text.Trim();if(text.Length==0)continue;if(piece.join&&words.Count>0)words[^1]=new(words[^1].text+text,words[^1].startMs,piece.end*1000);else words.Add(new(text,piece.start*1000,piece.end*1000));}
        return new(string.Join(" ",words.Select(w=>w.text)),words.ToArray());
    }
    // One audio section; before = the language of the section before it on the same source.
    internal List<SpeechChunk> Transcribe(float[] audio,ref string? before){
        if(audio.Length<1600||Language(audio,before) is not {} language)return [];
        var (model,codes)=Model(language);var error=new byte[512];var file=newFile(model,CodeIn(codes,language),0,error,(nuint)error.Length);
        if(file==IntPtr.Zero)throw new InvalidOperationException("TinyASR: "+Text(error));
        var pieces=new List<Piece>();
        try{push(file,audio,(nuint)audio.Length);finish(file);while(true){var json=next(file);if(json==IntPtr.Zero)break;pieces.AddRange(JsonSerializer.Deserialize<Piece[]>(Marshal.PtrToStringUTF8(json)??"[]")??[]);}}
        finally{freeFile(file);}
        if(pieces.Count==0)return [];before=language;
        return CohereTranscription.Chunk(Join(pieces),0,audio.Length/16.0).Select(c=>c with{Language=TinyAsr.Spoken(language)}).ToList();
    }
    public void Dispose(){foreach(var (model,_) in loaded.Values)freeModel(model);loaded.Clear();if(lid!=IntPtr.Zero){freeLid(lid);lid=IntPtr.Zero;}}
}