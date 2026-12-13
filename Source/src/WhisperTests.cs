using System.Text.Json;

namespace TkaScribe;
internal static class WhisperTests
{
    internal static void Run(){
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        var config=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(new ModelOptions{SelectedModel="whisper",Whisper=new(){WindowSeconds=15,CpuThreads=6,EndpointSilenceMs=600}}))!;config.Validate();Check(config.Whisper.WindowSeconds==15&&config.Whisper.CpuThreads==6&&Models.IdFor(Models.PathFor("whisper"))=="whisper","Whisper selection/parameters roundtrip and model identity");
        string persisted=Path.Combine(Path.GetTempPath(),"tka-whisper-settings-"+Guid.NewGuid()+".json");try{File.WriteAllText(persisted,JsonSerializer.Serialize(new AppSettings{Recognition=config}));var restored=AppSettings.Load([persisted]);Check(restored.Recognition.SelectedModel=="whisper"&&restored.Recognition.Whisper.CpuThreads==6,"Whisper selection survives application settings reload");}finally{File.Delete(persisted);}
        var baseConfig=new ModelOptions{SelectedModel="whisper-base"};baseConfig.Validate();
        Check(Models.IsWhisper("whisper-base")&&Models.IdFor(Models.PathFor("whisper-base"))=="whisper-base"&&baseConfig.TranslationOptions.WindowSeconds==4&&baseConfig.Whisper.WindowSeconds==6,"Independent Base/Medium defaults and model identities");
        var baseRestored=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(baseConfig))!;baseRestored.Validate();Check(baseRestored.SelectedModel=="whisper-base"&&baseRestored.Acceleration=="automatic"&&baseRestored.TranslationOptions.CpuThreads==0,"Base and automatic acceleration persist");
        Check(Acceleration.Best(new[]{new AccelerationPlan("cpu",4,100),new AccelerationPlan("vulkan",4,150)}).Backend=="cpu","Slower GPU never outranks faster CPU");
        Check(Acceleration.Best(new[]{new AccelerationPlan("cpu",4,200),new AccelerationPlan("vulkan",4,50)}).Backend=="vulkan","Fast verified GPU wins");
        Check(Acceleration.ThreadCandidates(6).SequenceEqual(new[]{6})&&Acceleration.ThreadCandidates(0).All(t=>t>0&&t<=Environment.ProcessorCount),"Explicit CPU limit and automatic candidate bounds");
        Check(Acceleration.Sample().Length>16000,"Embedded calibration fixture is available offline without microphone access");
        Check(WhisperSpeech.Clean("[BLANK_AUDIO]")==""&&WhisperSpeech.Clean(" [silence]. ")==""&&WhisperSpeech.Clean("[MUSIC] [NO_SPEECH]")=="","Non-speech markers never become transcript paragraphs");
        Check(WhisperSpeech.Clean("Thank you for watching.")=="Thank you for watching."&&WhisperSpeech.Clean("Hello. [BLANK_AUDIO]")=="Hello.","Spoken sentences are not blacklisted and real text survives adjacent metadata");
        using(var empty=JsonDocument.Parse("{\"segments\":[]}"))Check(WhisperTranslation.ReadSegments(empty.RootElement).Count==0,"No-speech response after VAD is a valid empty result");
        Check(WhisperQuality.Suspicious([(0,4000,string.Concat(Enumerable.Repeat("hahaha",150)))],4),"Character loop is rejected");
        Check(WhisperQuality.Suspicious(Enumerable.Range(0,14).Select(i=>((double)i*200, (double)(i+1)*200,"See you in the next video, thank you very much for watching.")).ToList(),4),"Phrase loops across native segments are rejected");
        Check(!WhisperQuality.Suspicious([(0,3000,"Thank you for watching.")],3)&&!WhisperQuality.Suspicious([(0,3000,"Ha ha ha! Yes, yes, yes, that is correct.")],3),"Genuine outro and short repetitions remain valid");
        Check(!WhisperQuality.Suspicious([(0,10000,"Please send the updated meeting notes to the team tomorrow. We should review the budget, confirm the delivery date and discuss the remaining technical issues together.")],10),"Ordinary connected speech remains valid");
        var failedLoop=new List<(double,double,string)>{(0,4000,string.Concat(Enumerable.Repeat("See you in the next video, thank you for watching. ",12)))};
        Check(WhisperQuality.RepeatsFailedLoop(failedLoop,[(0,4000,"See you in the next video, thank you for watching.")]),"Shortened failed refrain is not accepted as recovered speech");
        Check(!WhisperQuality.RepeatsFailedLoop(failedLoop,[(0,4000,"We agreed to send the notes on Monday.")]),"Unrelated recovered speech survives retry");
        using(var silence=JsonDocument.Parse("{\"segments\":[{\"start\":0,\"end\":3,\"text\":\"Uncertain noise\",\"avg_logprob\":-1.5,\"no_speech_prob\":0.9}]}"))Check(WhisperTranslation.ReadSegments(silence.RootElement).Count==0,"High no-speech probability with weak confidence is discarded");
        string spoolFile;using(var spool=new RecognitionSpool()){
            spoolFile=spool.FileName;for(int i=0;i<500;i++)spool.Enqueue(new(i%2,i,i*320_000_000L,Enumerable.Repeat(i/1000f,5120).ToArray(),Reset:i==7,Finish:i==499,GapStartNs:i==7?1: null));
            Check(spool.BufferedSamples==500*5120,"Disk backlog retains more than the old 120-second limit without overflow");
            for(int i=0;i<500;i++){Check(spool.TryDequeue(out var frame)&&frame!.Sequence==i&&frame.Stream==i%2&&frame.Samples[0]==i/1000f&&frame.Reset==(i==7)&&frame.Finish==(i==499)&&frame.GapStartNs==(i==7?1L:null),"Disk spool preserves audio, source, timestamps and discontinuities in order");}Check(spool.IsEmpty&&spool.BufferedSamples==0,"Consumed spool releases storage");}
        Check(!File.Exists(spoolFile),"Temporary recognition audio is removed on disposal");
        var wave=WhisperTranslation.Wave([0,.5f,-.5f,1,-1]);Check(wave.Length==54&&BitConverter.ToInt32(wave,24)==16000&&BitConverter.ToInt16(wave,22)==1&&BitConverter.ToInt32(wave,40)==10,"Whisper receives 16kHz mono PCM WAV in memory");
        int calls=0;var events=new List<TranscriptEvent>();var id=Guid.NewGuid();var options=new WhisperOptions{WindowSeconds=10,EndpointSilenceMs=600};
        List<(double,double,string)> Translate(float[] samples){calls++;return [(0,samples.Length/16.0,"English translation.")];}
        var mic=new WhisperWindow(id,0,5000,options,Translate,events.Add);var computer=new WhisperWindow(id,1,9000,options,Translate,events.Add);
        mic.Push(new float[16000]);Check(calls==0,"Silence does not invoke Whisper and hallucinate text");
        for(int i=0;i<3;i++)mic.Push(Enumerable.Repeat(.1f,16000).ToArray());mic.Push(new float[16000]);
        Check(calls==1&&events.Single().streamId==0&&events[0].startMs==6000&&events[0].languageTag=="en","Speech completes at pause; skipped silence preserves absolute time; output is tagged English");
        computer.Push(Enumerable.Repeat(.2f,16000).ToArray());computer.Finish();computer.Finish();Check(calls==2&&events[^1].streamId==1&&events[^1].startMs==9000,"Other source is independent and final speech is emitted once");
        for(int i=0;i<10;i++)mic.Push(Enumerable.Repeat(.1f,16000).ToArray());Check(calls==3&&events[^1].segmentId==1,"Long speech completes at the configured maximum without duplicated overlap");mic.Finish();
        Console.WriteLine("PASS: Whisper settings, WAV transport, silence filtering, source isolation, timestamps, pause/max-window boundaries and finalization");
    }
    internal static async Task<int> Inference(string english,string german,string model="whisper"){
        float[] Load(string file){using var wav=new NAudio.Wave.WaveFileReader(file);var bytes=new byte[wav.Length];int read=0,n;while((n=wav.Read(bytes,read,bytes.Length-read))>0)read+=n;var resampler=new Resampler(wav.WaveFormat.SampleRate);return resampler.Push(Capture.Decode(bytes,read,wav.WaveFormat)).Concat(resampler.Finish()).ToArray();}
        var audio=new[]{Load(english),Load(german)};var events=new System.Collections.Concurrent.ConcurrentQueue<TranscriptEvent>();
        await using var engine=new Engine(events.Enqueue,_=>{},composeParagraphs:false);await engine.Start(Models.PathFor(model),false,false,true,configuration:new(){SelectedModel=model});long sequence=0;
        for(int i=0;i<audio.Max(a=>a.Length);i+=5120)for(int stream=0;stream<2;stream++)if(i<audio[stream].Length)engine.Enqueue(new(stream,sequence++,engine.OriginNs+(long)(i/16000.0*1e9),audio[stream][i..Math.Min(i+5120,audio[stream].Length)]));
        await engine.DisposeAsync();if(engine.Failed||events.Any(e=>e.errorCode=="QUEUE_OVERFLOW"))throw new Exception("Whisper finalization or queue failed");
        var texts=Enumerable.Range(0,2).Select(stream=>string.Join(" ",events.Where(e=>e.streamId==stream&&e.kind=="final").OrderBy(e=>e.segmentId).Select(e=>e.text))).ToArray();
        if(!texts[0].Contains("Monday",StringComparison.OrdinalIgnoreCase)||!texts[1].Contains("Friday",StringComparison.OrdinalIgnoreCase)||texts[0].Contains("Friday",StringComparison.OrdinalIgnoreCase)||texts[1].Contains("Monday",StringComparison.OrdinalIgnoreCase))throw new Exception("Different-content source isolation failed: "+string.Join(" | ",texts));
        Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,synthetic=true,test="whisper_offline_english_translation_distinct_sources",model,backend=engine.PerformanceDescription,modelSha256=Models.Hash(model),microphoneEnglish=texts[0],computerGermanTranslatedToEnglish=texts[1],sourceIsolation=true,stopWaitedForSlowModel=true}));return 0;
    }

}
