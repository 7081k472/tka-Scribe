using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace TkaScribe;
internal static class Worker
{
    sealed class State { public IntPtr Handle; public long Segment, StartNs; public int Revision; public double SegmentStart; public DraftWindow? Drafts; public ParakeetWindow? Window; public bool Paused; }
    public static void Run(string pipe,string model,int cpuThreads=0,string language="auto",bool drafts=false,ModelOptions? configuration=null)
    {
        // Both pipe handles belong to this user; no TCP listener and no audio files.
        using var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.None);
        client.Connect(15000);
        using var reader=new BinaryReader(client,Encoding.UTF8,true);
        using var writer=new StreamWriter(client,new UTF8Encoding(false),4096,true){AutoFlush=true};
        try {
            configuration??=new(){SelectedModel=Models.IdFor(model)};configuration.Validate();if(Models.IsWhisper(configuration.SelectedModel)){RunWhisper(reader,writer,model,configuration.TranslationOptions,Models.Translates(configuration.SelectedModel));return;}if(Models.IsQwenAsr(configuration.SelectedModel)){RunQwenAsr(reader,writer,model,configuration.TranslationOptions,configuration.Backend);return;}if(Models.IsCohere(configuration.SelectedModel)){RunCohere(reader,writer,model,configuration.TranslationOptions);return;}if(Models.IsTinyAsr(configuration.SelectedModel)){RunTinyAsr(reader,writer,configuration.Tiny);return;}bool parakeet=Models.IsParakeet(configuration.SelectedModel);
            NativeRuntime.Configure();using var recognizer=new Recognizer(model,cpuThreads,configuration:configuration);
            writer.WriteLine("READY"); var states=new Dictionary<int,State>();
            var session=new Guid(reader.ReadBytes(16));
            long origin=reader.ReadInt64();
            var glossary=Glossary.Parse(string.Join("\n",JsonSerializer.Deserialize<string[]>(reader.ReadString())??[]));
            // Configure one recognizer snapshot for both streaming and retroactive passes.
            recognizer.SetGlossary(parakeet?[]:glossary);
            ParakeetWindow Window(int stream,long start,long segment)=>new(session,stream,(start-origin)/1e6,configuration.Parakeet,samples=>recognizer.Refine(samples,"auto"),e=>writer.WriteLine(JsonSerializer.Serialize(e)),segment);
            // Second pass (Parakeet, "Accurate"): the main program asks for a finished paragraph (stream -2, request id, start ms, stream, end ms); the worker recognises
            // the audio of that range once more in one piece and answers with an event of kind "refined" (empty text when it cannot).
            bool refine=parakeet&&configuration.Parakeet.SecondPass;var audio=new Dictionary<int,RefineAudio>();
            void HandleRefine(long id,double fromMs,int toMs,int stream){
                TranscriptEvent Empty()=>new(1,session,stream,id,1,"refined",fromMs,toMs,"");TranscriptEvent reply;
                try{
                    double begin=fromMs-300;var cut=refine&&audio.TryGetValue(stream,out var kept)?kept.Cut(begin,toMs+300):null;
                    if(cut==null)reply=Empty();
                    else{
                        var words=recognizer.Refine(cut,"auto");var selected=words.Where(w=>!string.IsNullOrWhiteSpace(w.Text)&&begin+(w.Start+w.End)/2>=fromMs-100&&begin+(w.Start+w.End)/2<=toMs+100).ToArray();
                        reply=selected.Length==0?Empty():new TranscriptEvent(1,session,stream,id,1,"refined",begin+selected[0].Start,begin+selected[^1].End,string.Join(" ",selected.Select(w=>w.Text)),timestampQuality:"model",words:selected.Select(w=>new WordTime(w.Text,begin+w.Start,begin+w.End)).ToArray());
                    }
                }catch(Exception){reply=Empty();}
                writer.WriteLine(JsonSerializer.Serialize(reply));
            }
            // 0.15.2.1: a dictation once more in one piece after Stop (stream -3, request id, sample count, audio); answered with an event of kind "whole".
            void HandleWhole(long id,int length){
                if(length<0||length>16000*60*60)throw new InvalidDataException("Invalid audio length");var bytes=reader.ReadBytes(length*4);if(bytes.Length!=length*4)throw new EndOfStreamException();
                string text="";
                if(parakeet)try{var whole=new float[length];Buffer.BlockCopy(bytes,0,whole,0,bytes.Length);text=string.Join(" ",DictationPieces.Split(whole).SelectMany(p=>recognizer.Refine(whole[p.From..(p.From+p.Length)],"auto")).Select(w=>w.Text.Trim()).Where(t=>t.Length>0));}catch(InvalidOperationException){text="";}
                writer.WriteLine(JsonSerializer.Serialize(new TranscriptEvent(1,session,0,id,1,"whole",0,length/16.0,text)));
            }
            void Drain(State state,int stream){
                    while(true) {
                        N.Check(N.nemo_speech_asr_stream_next(state.Handle,out var result)); if(result==IntPtr.Zero) break;
                        try {
                            bool final=N.nemo_speech_asr_result_is_final(result);
                            string text=Marshal.PtrToStringUTF8(N.nemo_speech_asr_result_transcript(result,0))??"";
                            string? lang=N.nemo_speech_asr_result_language_count(result,0)==1?Marshal.PtrToStringUTF8(N.nemo_speech_asr_result_language_code(result,0,0)):null;
                            double processed=N.nemo_speech_asr_result_audio_processed(result)*1000;
                            double basis=(state.StartNs-origin)/1e6;
                            var wordCount=N.nemo_speech_asr_result_word_count(result,0);
                            double onset=wordCount>0?N.nemo_speech_asr_result_word_start_time(result,0,0):state.SegmentStart;
                            var ev=new TranscriptEvent(1,session,stream,state.Segment,++state.Revision,final?"final":"partial",basis+onset,basis+processed,text,lang,timestampQuality:wordCount>0?"model":"estimated");
                            if(final&&state.Drafts!=null)state.Drafts.Complete(ev);else writer.WriteLine(JsonSerializer.Serialize(ev));
                            if(final) {state.Segment++;state.Revision=0;state.SegmentStart=processed;}
                        } finally {N.nemo_speech_asr_result_destroy(result);}
                    }
            }
            try {
                while(true) {
                    int stream=reader.ReadInt32(); if(stream==-1) break;
                    long seq=reader.ReadInt64(), start=reader.ReadInt64();
                    int flags=reader.ReadInt32(), count=reader.ReadInt32();
                    if(stream==-2){HandleRefine(seq,BitConverter.Int64BitsToDouble(start),count,flags);continue;}
                    if(stream==-3){HandleWhole(seq,count);continue;}
                    if(stream<0 || stream>1 || count<0 || count>16000) throw new InvalidDataException("Invalid audio frame");
                    long processingStart=Clock.Ns;
                    var raw=reader.ReadBytes(count*4); if(raw.Length!=count*4) throw new EndOfStreamException();
                    var samples=new float[count]; Buffer.BlockCopy(raw,0,samples,0,raw.Length);
                    if(parakeet){
                        if(!states.TryGetValue(stream,out var offline))states[stream]=offline=new State{Window=Window(stream,start,0)};
                        if((flags&1)!=0||count>0&&offline.Window!.Finished){offline.Window!.Finish();offline.Window=Window(stream,start,offline.Window.NextSegment);}
                        if(refine&&count>0){if(!audio.TryGetValue(stream,out var kept))audio[stream]=kept=new();kept.Add((start-origin)/1e6,samples);}
                        if(count>0)offline.Window!.Push(samples);if((flags&6)!=0)offline.Window!.Finish();
                        if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence=seq,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-processingStart)/1e6}));
                        continue;
                    }
                    if(!states.TryGetValue(stream,out var state)) states[stream]=state=new State{Handle=recognizer.Open(language),StartNs=start,Drafts=drafts?new(e=>writer.WriteLine(JsonSerializer.Serialize(e)),recognizer,language):null};
                    // flags 4 (0.15.6.1): silence, the sentence is finished; the stream is opened again with the next audio.
                    if((flags&4)!=0){if(!state.Paused){state.Paused=true;N.Check(N.nemo_speech_asr_stream_finish(state.Handle));Drain(state,stream);state.Drafts?.Flush();}continue;}
                    if((flags&1)!=0||count>0&&state.Paused) {
                        if(!state.Paused){N.Check(N.nemo_speech_asr_stream_finish(state.Handle));Drain(state,stream);}state.Paused=false;
                        state.Drafts?.Flush();state.Drafts=drafts?new(e=>writer.WriteLine(JsonSerializer.Serialize(e)),recognizer,language):null;
                        N.nemo_speech_asr_stream_close(state.Handle); state.Handle=recognizer.Open(language);
                        state.Segment++; state.Revision=0; state.StartNs=start; state.SegmentStart=0;
                    }
                    if(count>0){state.Drafts?.Audio(samples,(start-origin)/1e6);N.Check(N.nemo_speech_asr_stream_push_f32(state.Handle,samples,(nuint)count,16000));}
                    if((flags&2)!=0&&!state.Paused) N.Check(N.nemo_speech_asr_stream_finish(state.Handle));
                    Drain(state,stream);
                    if((flags&2)!=0)state.Drafts?.Flush();
                    if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence=seq,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-processingStart)/1e6}));
                }
            } finally { foreach(var s in states.Values){s.Window?.Finish();s.Drafts?.Flush();if(s.Handle!=IntPtr.Zero)N.nemo_speech_asr_stream_close(s.Handle);} }
        } catch(Exception ex) { writer.WriteLine("ERROR "+ex.Message.Replace('\n',' ')); Environment.ExitCode=1; }
    }
    static void RunQwenAsr(BinaryReader reader,StreamWriter writer,string model,WhisperOptions options,string? backend){
        using var transcriber=QwenAsrTranscription.Create(model,options,backend);writer.WriteLine("READY");var session=new Guid(reader.ReadBytes(16));long origin=reader.ReadInt64();reader.ReadString();var windows=new Dictionary<int,WhisperWindow>();
        WhisperWindow Window(int stream,long start,long segment)=>new(session,stream,(start-origin)/1e6,options,transcriber.Translate,e=>writer.WriteLine(JsonSerializer.Serialize(e)),segment,null);
        try{while(true){int stream=reader.ReadInt32();if(stream<0)break;long sequence=reader.ReadInt64(),start=reader.ReadInt64();int flags=reader.ReadInt32(),count=reader.ReadInt32();if(stream>1||count<0||count>16000)throw new InvalidDataException("Invalid audio frame");var raw=reader.ReadBytes(count*4);if(raw.Length!=count*4)throw new EndOfStreamException();var samples=new float[count];Buffer.BlockCopy(raw,0,samples,0,raw.Length);long tick=Clock.Ns;
            if(!windows.TryGetValue(stream,out var window))windows[stream]=window=Window(stream,start,0);
            if((flags&1)!=0||count>0&&window.Finished){window.Finish();windows[stream]=window=Window(stream,start,window.NextSegment);}
            if(count>0)window.Push(samples);if((flags&6)!=0)window.Finish();
            if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-tick)/1e6}));
        }}finally{foreach(var window in windows.Values)window.Finish();}
    }
    static void RunCohere(BinaryReader reader,StreamWriter writer,string model,WhisperOptions options){
        using var transcriber=new CohereTranscription(model,options,Acceleration.CurrentBackend=="vulkan");writer.WriteLine("READY");var session=new Guid(reader.ReadBytes(16));long origin=reader.ReadInt64();reader.ReadString();var windows=new Dictionary<int,WhisperWindow>();
        WhisperWindow Window(int stream,long start,long segment)=>new(session,stream,(start-origin)/1e6,options,_=>[],e=>writer.WriteLine(JsonSerializer.Serialize(e)),segment,null){Chunks=transcriber.Transcribe};
        try{while(true){int stream=reader.ReadInt32();if(stream<0)break;long sequence=reader.ReadInt64(),start=reader.ReadInt64();int flags=reader.ReadInt32(),count=reader.ReadInt32();if(stream>1||count<0||count>16000)throw new InvalidDataException("Invalid audio frame");var raw=reader.ReadBytes(count*4);if(raw.Length!=count*4)throw new EndOfStreamException();var samples=new float[count];Buffer.BlockCopy(raw,0,samples,0,raw.Length);long tick=Clock.Ns;
            if(!windows.TryGetValue(stream,out var window))windows[stream]=window=Window(stream,start,0);
            if((flags&1)!=0||count>0&&window.Finished){window.Finish();windows[stream]=window=Window(stream,start,window.NextSegment);}
            if(count>0)window.Push(samples);if((flags&6)!=0)window.Finish();
            if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-tick)/1e6}));
        }}finally{foreach(var window in windows.Values)window.Finish();}
    }
    static void RunTinyAsr(BinaryReader reader,StreamWriter writer,TinyAsrOptions options){
        using var transcriber=new TinyAsrTranscription(options.Languages,options.CpuThreads);writer.WriteLine("READY");var session=new Guid(reader.ReadBytes(16));long origin=reader.ReadInt64();reader.ReadString();var windows=new Dictionary<int,WhisperWindow>();var spoken=new Dictionary<int,string?>();
        // The language heard last is remembered per source: microphone and computer audio may speak different languages.
        List<SpeechChunk> Transcribe(int stream,float[] audio){string? before=spoken.GetValueOrDefault(stream);var chunks=transcriber.Transcribe(audio,ref before);spoken[stream]=before;return chunks;}
        WhisperWindow Window(int stream,long start,long segment)=>new(session,stream,(start-origin)/1e6,options,_=>[],e=>writer.WriteLine(JsonSerializer.Serialize(e)),segment,null){Chunks=audio=>Transcribe(stream,audio)};
        try{while(true){int stream=reader.ReadInt32();if(stream<0)break;long sequence=reader.ReadInt64(),start=reader.ReadInt64();int flags=reader.ReadInt32(),count=reader.ReadInt32();if(stream>1||count<0||count>16000)throw new InvalidDataException("Invalid audio frame");var raw=reader.ReadBytes(count*4);if(raw.Length!=count*4)throw new EndOfStreamException();var samples=new float[count];Buffer.BlockCopy(raw,0,samples,0,raw.Length);long tick=Clock.Ns;
            if(!windows.TryGetValue(stream,out var window))windows[stream]=window=Window(stream,start,0);
            if((flags&1)!=0||count>0&&window.Finished){window.Finish();windows[stream]=window=Window(stream,start,window.NextSegment);}
            if(count>0)window.Push(samples);if((flags&6)!=0)window.Finish();
            if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-tick)/1e6}));
        }}finally{foreach(var window in windows.Values)window.Finish();}
    }
    static void RunWhisper(BinaryReader reader,StreamWriter writer,string model,WhisperOptions options,bool translate=true){
        using var translator=new WhisperTranslation(model,options,translate:translate);writer.WriteLine("READY");var session=new Guid(reader.ReadBytes(16));long origin=reader.ReadInt64();reader.ReadString();var windows=new Dictionary<int,WhisperWindow>();
        WhisperWindow Window(int stream,long start,long segment)=>new(session,stream,(start-origin)/1e6,options,translator.Translate,e=>writer.WriteLine(JsonSerializer.Serialize(e)),segment,translate?"en":null);
        try{while(true){int stream=reader.ReadInt32();if(stream<0)break;long sequence=reader.ReadInt64(),start=reader.ReadInt64();int flags=reader.ReadInt32(),count=reader.ReadInt32();if(stream>1||count<0||count>16000)throw new InvalidDataException("Invalid audio frame");var raw=reader.ReadBytes(count*4);if(raw.Length!=count*4)throw new EndOfStreamException();var samples=new float[count];Buffer.BlockCopy(raw,0,samples,0,raw.Length);long tick=Clock.Ns;
            if(!windows.TryGetValue(stream,out var window))windows[stream]=window=Window(stream,start,0);
            if((flags&1)!=0||count>0&&window.Finished){window.Finish();windows[stream]=window=Window(stream,start,window.NextSegment);}
            if(count>0)window.Push(samples);if((flags&6)!=0)window.Finish();
            if(count>0)writer.WriteLine(JsonSerializer.Serialize(new{type="ack",streamId=stream,sequence,audioEndNs=start+(long)(count/16000.0*1e9),processingMs=(Clock.Ns-tick)/1e6}));
        }}finally{foreach(var window in windows.Values)window.Finish();}
    }

}



