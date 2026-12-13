using System.Diagnostics;
using System.Text.Json;

namespace TkaScribe;
// Cohere Transcribe 2: options, catalog, protocol and word times without the 2.4 GB weights. The real model is run by --cohere-test.
internal static class CohereTests
{
    internal static void Run(){
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        var config=new ModelOptions{SelectedModel="cohere-2"};config.Validate();
        Check(Models.IsCohere("cohere-2")&&Models.IsChunked("cohere-2")&&!Models.IsWhisper("cohere-2")&&!Models.IsQwenAsr("cohere-2")&&!Models.Translates("cohere-2")&&ModelCatalog.Get("cohere-2").Output=="Original language","Cohere Transcribe 2 is a chunked model in the original language");
        Check(ReferenceEquals(config.TranslationOptions,config.Cohere)&&config.Cohere.WindowSeconds==10&&config.Cohere.EndpointSilenceMs==1000,"Cohere Transcribe 2 has its own window settings");
        var repaired=JsonSerializer.Deserialize<ModelOptions>("{\"SelectedModel\":\"cohere-2\",\"Cohere\":null}")!;repaired.Normalize();repaired.Validate();Check(repaired.Cohere.WindowSeconds==10,"Older settings without Cohere options are repaired");
        var package=ModelStore.Get("cohere-2");Check(!package.Bundled&&package.License=="Apache-2.0"&&package.Files[0].Bytes==2352361856&&package.Files[0].Sha256.Length==64&&package.Files[0].Url.Contains("/resolve/c5ee570b152bafdede71a08da15a10526d889209/")&&Models.IdFor(Models.PathFor("cohere-2"))=="cohere-2"&&ModelCodes.Of("cohere-2")=="Cohere2","Cohere Transcribe 2 is an optional download, pinned by revision, size and SHA-256");
        // Messages of drivers on the same pipe are skipped; an error line and a closed pipe become errors.
        using(var reader=new StringReader("ggml_vulkan: found 1 device\nTKA-READY 0.6.0 vulkan\nnoise\nTKA-RESULT {}\nTKA-ERROR broken")){
            Check(TranscribeHost.Next(reader)==("ready","0.6.0 vulkan")&&TranscribeHost.Next(reader)==("result","{}"),"The protocol skips foreign lines");
            string error="";try{TranscribeHost.Next(reader);}catch(IOException ex){error=ex.Message;}Check(error=="broken","The runtime reports its error");
            try{TranscribeHost.Next(reader);error="none";}catch(IOException ex){error=ex.Message;}Check(error.Contains("stopped"),"A closed pipe is an error");
        }
        // Word times: moved by the start of the speech; without them the whole chunk gets the text.
        var timed=CohereTranscription.Chunk(new(" Guten Tag. ",[new("Guten",100,300),new("Tag.",320,700)]),500,2000);
        Check(timed.Count==1&&timed[0].Text=="Guten Tag."&&timed[0].Start==600&&timed[0].End==1200&&timed[0].Words!.Length==2&&timed[0].Words![1].startMs==820,"Word times are placed on the time line of the chunk");
        var plain=CohereTranscription.Chunk(new("你好世界",[new("你",0,100),new("好",100,200)]),500,2000);Check(plain.Count==1&&plain[0].Words==null&&plain[0].Start==500&&plain[0].End==2500,"Text without spaces keeps the range of the chunk");
        Check(CohereTranscription.Chunk(new("[BLANK_AUDIO]",[]),0,1000).Count==0&&CohereTranscription.Chunk(new(" . ",[]),0,1000).Count==0,"Empty answers give no text");
        // In the session the words carry absolute times, and no chunk ends after its audio.
        var events=new List<TranscriptEvent>();var window=new WhisperWindow(Guid.NewGuid(),1,10000,new(){WindowSeconds=4,EndpointSilenceMs=600},_=>[],events.Add,0,null){Chunks=_=>[new(200,9000,"a b",[new("a",200,400),new("b",500,9000)])]};
        window.Push(Enumerable.Repeat(.1f,16000).ToArray());window.Finish();
        Check(events.Count==1&&events[0].startMs==10200&&events[0].endMs==11000&&events[0].words![0].startMs==10200&&events[0].words![1].endMs==11000&&events[0].timestampQuality=="model"&&events[0].languageTag==null,"Chunks with word times become transcript events");
        // Every processor gives a permitted number of threads.
        foreach(int cores in new[]{1,2,6,10,12,14,16,20,32})Check(new[]{4,6,8}.Contains(Math.Clamp(cores/2,4,8)&~1),"CPU threads are one of the permitted values");
        // The shipped library fits the structures of this app (its own process, as in use).
        if(!File.Exists(TranscribeHost.Library)){Console.WriteLine("SKIP: transcribe.cpp runtime not present (quick build)");return;}
        using var process=Process.Start(TranscribeHost.StartInfo("check"))!;process.StandardInput.Close();_=process.StandardError.ReadToEndAsync();
        var ready=TranscribeHost.Next(process.StandardOutput);Check(process.WaitForExit(20000)&&process.ExitCode==0&&ready.Kind=="ready"&&ready.Text.StartsWith("0.6"),"The transcribe.cpp runtime matches the app");
    }
    // --cohere-test <wav> <cpu|vulkan> <threads>: real weights, prints text, word count, times and memory.
    internal static int Real(string wav,string backend,int threads){
        try{
            float[] audio;using(var file=new NAudio.Wave.WaveFileReader(wav)){var bytes=new byte[file.Length];int read=0,n;while((n=file.Read(bytes,read,bytes.Length-read))>0)read+=n;var resampler=new Resampler(file.WaveFormat.SampleRate);audio=resampler.Push(Capture.Decode(bytes,read,file.WaveFormat)).Concat(resampler.Finish()).ToArray();}
            var timer=Stopwatch.StartNew();using var model=new CohereTranscription(Models.PathFor("cohere-2"),new(){CpuThreads=threads},backend=="vulkan");double load=timer.Elapsed.TotalSeconds;
            for(int pass=0;pass<2;pass++){
                timer.Restart();var chunks=new List<SpeechChunk>();for(int i=0;i<audio.Length;i+=160000)chunks.AddRange(model.Transcribe(audio[i..Math.Min(audio.Length,i+160000)]).Select(c=>c with{Start=c.Start+i/16.0,End=c.End+i/16.0}));double seconds=timer.Elapsed.TotalSeconds;
                Console.WriteLine(JsonSerializer.Serialize(new{model.Device,pass,loadSeconds=Math.Round(load,1),audioSeconds=Math.Round(audio.Length/16000.0,1),seconds=Math.Round(seconds,2),timesRealTime=Math.Round(audio.Length/16000.0/seconds,2),words=chunks.Sum(c=>c.Words?.Length??0),memoryMB=model.MemoryMB,text=string.Join(" ",chunks.Select(c=>c.Text))}));
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
