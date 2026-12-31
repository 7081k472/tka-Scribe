using System.Diagnostics;
using System.Text.Json;

namespace TkaScribe;
// TinyASR: catalogue of the language packages, options and protocol without weights. The real model is run by --tinyasr-test.
internal static class TinyAsrTests
{
    internal static void Run(){
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        var saved=TinyAsr.Chosen;
        try{
            var files=TinyAsr.AllFiles;
            Check(TinyAsr.Packs.Length==37&&files.Select(f=>f.Name).Distinct().Count()==files.Length&&files.All(f=>f.Bytes>1_000_000&&f.Sha256.Length==64&&f.Sha256.All(char.IsAsciiHexDigitLower)&&f.Url.Contains("/resolve/"+TinyAsr.Revision+"/")),"Every language package is pinned by revision, size and SHA-256");
            Check(TinyAsr.Languages.Select(l=>TinyAsr.Spoken(l.Code)).Distinct().Count()==74&&ModelCatalog.Get(TinyAsr.Id).Languages=="74 languages"&&TinyAsr.Languages.All(l=>l.Name.Length>2),"The number of languages in the model list is that of the packages");
            string[] Packs(params string[] codes)=>TinyAsr.PacksFor(codes).Select(p=>p.Id).ToArray();
            Check(Packs("de").SequenceEqual(["fr-de"])&&Packs("de","fr").SequenceEqual(["fr-de"])&&Packs("de","en").SequenceEqual(["fr-de","en-es-it-pt"]),"Only the packages of the chosen languages are needed");
            Check(Packs("en","ru").SequenceEqual(["en-ru-uk"])&&Packs("bn").SequenceEqual(["bn"])&&Packs("bn","gu").SequenceEqual(["gu-bn-pa-si-or-as"]),"A language in several packages uses the one that is needed anyway");
            Check(TinyAsr.Languages.All(l=>TinyAsr.PackOf(l.Code,[l.Code]).Languages.Any(x=>x.Code==l.Code)),"Every language has a package");
            Check(TinyAsr.Normalize(["xx"]).SequenceEqual(TinyAsr.DefaultLanguages)&&TinyAsr.Normalize(null).Length==2&&TinyAsr.Normalize(["zh-Hans","zh-Hant","de"]).SequenceEqual(["zh-Hans","de"]),"Unknown languages are dropped, one spelling per language is kept");

            // The model list, the size and the download follow the chosen languages.
            TinyAsr.Use(["de"]);long one=ModelStore.Get(TinyAsr.Id).Bytes;TinyAsr.Use(["de","pl"]);var two=ModelStore.Get(TinyAsr.Id);
            Check(one==3877996+1936861+32274593&&two.Bytes==one+31813763&&two.Files.Length==4&&ModelStore.Of(ModelStore.Recognition).Single(p=>p.Id==TinyAsr.Id).Bytes==two.Bytes&&!two.Bundled,"The package consists of the detection and the chosen languages");
            string folder=Path.Combine(Path.GetTempPath(),"tka-tinyasr-"+Guid.NewGuid());Directory.CreateDirectory(folder);string? root=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT");Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",folder);
            try{
                void Put(ModelFile file){using var stream=File.Create(ModelStore.PathOf(file));stream.SetLength(file.Bytes);}
                foreach(var file in TinyAsr.FilesFor(["de"]))Put(file);TinyAsr.Use(["de"]);Check(ModelStore.Installed(TinyAsr.Id),"Installed when the packages of the chosen languages are there");
                TinyAsr.Use(["de","pl"]);Check(!ModelStore.Installed(TinyAsr.Id),"A new language without its package is not installed yet");
                Check(TinyAsr.Unused(["pl"]).Select(f=>f.Name).SequenceEqual(["tinyasr-fr-de.tzf.gz"]),"Packages no longer needed are found");
                bool damaged=false;try{TinyAsr.Read(TinyAsr.Lid);}catch(InvalidDataException){damaged=true;}Check(damaged,"A damaged package is refused");
                ModelStore.Delete(TinyAsr.Id);Check(Directory.GetFiles(folder).Length==0,"Delete removes every language package");
            }finally{Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",root);Directory.Delete(folder,true);}

            var config=new ModelOptions{SelectedModel=TinyAsr.Id};config.Validate();
            Check(Models.IsChunked(TinyAsr.Id)&&!Models.Translates(TinyAsr.Id)&&ReferenceEquals(config.TranslationOptions,config.Tiny)&&config.Tiny.WindowSeconds==10&&config.Tiny.EndpointSilenceMs==600&&Models.IdFor(Models.PathFor(TinyAsr.Id))==TinyAsr.Id&&ModelCodes.Of(TinyAsr.Id)=="TinyASR","TinyASR is a chunked model with its own settings");
            var repaired=JsonSerializer.Deserialize<ModelOptions>("{\"SelectedModel\":\"tinyasr\",\"Tiny\":null}")!;repaired.Normalize();repaired.Validate();Check(repaired.Tiny.Languages.SequenceEqual(TinyAsr.DefaultLanguages),"Older settings without TinyASR options are repaired");
            config.Tiny.Languages=["pl","cs"];var copy=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(config))!;copy.Normalize();Check(copy.Tiny.Languages.SequenceEqual(["pl","cs"]),"The chosen languages survive saving");
            var plan=Acceleration.Select(Models.PathFor(TinyAsr.Id),0,_=>{},default,Compute.Gpu).GetAwaiter().GetResult();Check(plan.Backend=="cpu"&&plan.Threads==4,"TinyASR runs on the CPU without a measurement");

            // Short unclear pieces keep the language spoken before; clear or longer ones may change it.
            Check(TinyAsrTranscription.Decide(null,"en",.2,1)=="en"&&TinyAsrTranscription.Decide("de","en",.3,1)=="de"&&TinyAsrTranscription.Decide("de","en",.9,1)=="en"&&TinyAsrTranscription.Decide("de","en",.31,4)=="en","The language changes only when it was heard clearly");
            Check(TinyAsrTranscription.CodeIn(["uz-Latn","uz-Cyrl"],"uz-Cyrl")=="uz-Cyrl"&&TinyAsrTranscription.CodeIn(["sr","sr_latn"],"sr-Latn")=="sr_latn"&&TinyAsrTranscription.CodeIn(["no-Bokmål"],"no-Nynorsk")=="no-Bokmål","Language codes are matched to those of the package");
            var joined=TinyAsrTranscription.Join([new("Guten",.1,.3),new("Tag",.4,.6),new(".",.6,.7,true)]);Check(joined.Text=="Guten Tag."&&joined.Words.Length==2&&joined.Words[1].endMs==700,"Units without a space belong to the word before");
            var events=new List<TranscriptEvent>();var window=new WhisperWindow(Guid.NewGuid(),0,0,new(){WindowSeconds=4,EndpointSilenceMs=600},_=>[],events.Add,0,null){Chunks=_=>[new(0,900,"Guten Tag.",null,"de")]};
            window.Push(Enumerable.Repeat(.1f,16000).ToArray());window.Finish();Check(events.Count==1&&events[0].languageTag=="de","The detected language is passed on with the text");
        }finally{TinyAsr.Use(saved);}
        if(!File.Exists(TinyAsr.Library)){Console.WriteLine("SKIP: TinyASR runtime not present (quick build)");return;}
        TinyNative.Load();foreach(string name in new[]{"tinyasr_load","tinyasr_free","tinyasr_set_threads","tinyasr_lang","tinyasr_lang_count","tinyasr_file_new","tinyasr_file_push","tinyasr_file_finish","tinyasr_file_next","tinyasr_file_free","tinylid_load","tinylid_free","tinylid_set_vad","tinylid_speech","tinylid_detect"})TinyNative.Api<TinyNative.Free>(name);
        Console.WriteLine("PASS: TinyASR language packages, options, language choice and runtime version");
    }
    // --tinyasr-test <languages> <wav> [<wav> …]: real weights, one source after the other as in one meeting.
    internal static int Real(string[] args){
        try{
            var timer=Stopwatch.StartNew();using var model=new TinyAsrTranscription(args[0].Split(','),4);double load=timer.Elapsed.TotalSeconds;string? before=null;
            foreach(string wav in args.Skip(1)){
                float[] audio;using(var file=new NAudio.Wave.WaveFileReader(wav)){var bytes=new byte[file.Length];int read=0,n;while((n=file.Read(bytes,read,bytes.Length-read))>0)read+=n;var resampler=new Resampler(file.WaveFormat.SampleRate);audio=resampler.Push(Capture.Decode(bytes,read,file.WaveFormat)).Concat(resampler.Finish()).ToArray();}
                var chunks=new List<TranscriptEvent>();var window=new WhisperWindow(Guid.NewGuid(),0,0,new TinyAsrOptions(),_=>[],chunks.Add,0,null){Chunks=part=>model.Transcribe(part,ref before)};
                timer.Restart();for(int i=0;i<audio.Length;i+=1600)window.Push(audio[i..Math.Min(audio.Length,i+1600)]);window.Finish();double seconds=timer.Elapsed.TotalSeconds;
                Console.WriteLine(JsonSerializer.Serialize(new{file=Path.GetFileName(wav),startSeconds=Math.Round(load,2),audioSeconds=Math.Round(audio.Length/16000.0,1),timesRealTime=Math.Round(audio.Length/16000.0/seconds,1),packages=string.Join(",",model.Loaded),words=chunks.Sum(c=>c.words?.Length??0),sections=chunks.Select(c=>new{c.startMs,c.endMs,c.languageTag,c.text})},new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}));
            }
            using var process=Process.GetCurrentProcess();Console.WriteLine("memory MB "+process.PeakWorkingSet64/1048576);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
