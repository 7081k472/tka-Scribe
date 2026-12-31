using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace TkaScribe;

// 0.15.0.0: Cohere Transcribe 2 (2.1B, Q8_0) runs in transcribe.cpp (Program/Transcribe/transcribe.dll), a library without a server of its own.
// tka-Scribe.exe therefore starts itself once more as "--transcribe-host": that process loads only transcribe.cpp, because its ggml DLLs have
// the same names as those of whisper.cpp (speech detector in the worker) and NeMo-Speech.cpp and must not meet them in one process.
// Audio goes over the private stdin pipe, text and word times come back as one line per chunk; nothing is stored and nothing is sent.
internal sealed record SpeechChunk(double Start,double End,string Text,WordTime[]? Words=null,string? Language=null);

internal static class TranscribeHost
{
    const string Ready="TKA-READY ",Result="TKA-RESULT ",Failed="TKA-ERROR ";
    internal static string Folder=>Path.Combine(AppContext.BaseDirectory,"Transcribe");
    internal static string Library=>Path.Combine(Folder,"transcribe.dll");
    internal sealed record Answer(string Text,WordTime[] Words);

    // ---- the native interface (transcribe.h 0.6.0); the struct sizes are checked against the library before use ----
    [StructLayout(LayoutKind.Sequential)]struct LoadParams{public ulong Size;public int Backend;public IntPtr Device;[MarshalAs(UnmanagedType.I1)]public bool NoMmap;[MarshalAs(UnmanagedType.I1)]public bool MetadataOnly;}
    [StructLayout(LayoutKind.Sequential)]struct SessionParams{public ulong Size;public int Threads,KvType,Context;}
    [StructLayout(LayoutKind.Sequential)]struct RunParams{public ulong Size;public int Task,Timestamps,Pnc,Itn,Diarize;public IntPtr Language,TargetLanguage;[MarshalAs(UnmanagedType.I1)]public bool KeepTags;public IntPtr Family;public int Drafts;public IntPtr Vocabulary;public int VocabularyCount;public IntPtr Prompt,Prefix;public int Style;}
    [StructLayout(LayoutKind.Sequential)]struct Word{public ulong Size;public long Start,End;public int Segment,FirstToken,Tokens;public IntPtr Text;}
    const int AbiLoad=0,AbiSession=1,AbiRun=2,AbiWord=7,BackendCpu=1,BackendVulkan=3,TimestampsWord=3,StatusTruncated=18,StatusTooShort=21;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate IntPtr Version();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate nuint StructSize(int which);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate IntPtr StatusText(int status);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int InitBackends([MarshalAs(UnmanagedType.LPUTF8Str)]string folder);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void InitLoad(ref LoadParams value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void InitSession(ref SessionParams value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void InitRun(ref RunParams value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void InitWord(ref Word value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Open([MarshalAs(UnmanagedType.LPUTF8Str)]string path,ref LoadParams load,ref SessionParams session,out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void Close(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate IntPtr OfSession(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int RunAudio(IntPtr session,float[] samples,int count,ref RunParams value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CountOf(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int GetWord(IntPtr session,int index,ref Word value);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);

    // Entry point of the host process: --transcribe-host check | --transcribe-host <model> <cpu|vulkan> <threads>
    internal static int Run(string[] args){
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};IntPtr session=IntPtr.Zero;Close? close=null;
        try{
            var library=LoadLibraryEx(Library,IntPtr.Zero,0x100|0x1000);if(library==IntPtr.Zero)throw new IOException("The transcribe.cpp runtime could not load. Extract the complete portable package.");
            T Api<T>(string name) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library,"transcribe_"+name));
            var size=Api<StructSize>("abi_struct_size");
            foreach(var (which,own) in new[]{(AbiLoad,Marshal.SizeOf<LoadParams>()),(AbiSession,Marshal.SizeOf<SessionParams>()),(AbiRun,Marshal.SizeOf<RunParams>()),(AbiWord,Marshal.SizeOf<Word>())})if((int)size(which)!=own)throw new InvalidDataException($"The transcribe.cpp runtime does not match this app (structure {which}: {size(which)} instead of {own} bytes).");
            string version=Marshal.PtrToStringUTF8(Api<Version>("version")())??"";
            if(args.Length==1&&args[0]=="check"){output.WriteLine(Ready+version);return 0;}
            string model=args[0];bool vulkan=args[1]=="vulkan";int threads=int.Parse(args[2],CultureInfo.InvariantCulture);
            var statusText=Api<StatusText>("status_string");void Check(int status,string what){if(status!=0)throw new IOException(what+": "+(Marshal.PtrToStringUTF8(statusText(status))??status.ToString(CultureInfo.InvariantCulture)));}
            Check(Api<InitBackends>("init_backends")(Folder),"Starting the compute backend");
            var load=new LoadParams();Api<InitLoad>("model_load_params_init")(ref load);load.Backend=vulkan?BackendVulkan:BackendCpu;
            var sessionParams=new SessionParams();Api<InitSession>("session_params_init")(ref sessionParams);if(threads>0)sessionParams.Threads=threads;
            Check(Api<Open>("open")(model,ref load,ref sessionParams,out session),"Loading the model");close=Api<Close>("close");
            string backend=Marshal.PtrToStringUTF8(Api<OfSession>("model_backend")(Api<OfSession>("get_model")(session)))??"";
            var run=new RunParams();Api<InitRun>("run_params_init")(ref run);run.Timestamps=TimestampsWord; // language stays automatic, style verbatim
            var transcribe=Api<RunAudio>("run");var fullText=Api<OfSession>("full_text");var count=Api<CountOf>("n_words");var initWord=Api<InitWord>("word_init");var getWord=Api<GetWord>("get_word");
            output.WriteLine(Ready+version+" "+backend);
            using var input=new BinaryReader(Console.OpenStandardInput());
            while(true){
                int samples;try{samples=input.ReadInt32();}catch(EndOfStreamException){break;}
                if(samples<0)break;if(samples>MaxSamples)throw new InvalidDataException("Invalid audio length.");
                var raw=input.ReadBytes(samples*4);if(raw.Length!=samples*4)break;var audio=new float[samples];Buffer.BlockCopy(raw,0,audio,0,raw.Length);
                int status=samples<MinSamples?StatusTooShort:transcribe(session,audio,samples,ref run);
                // Too short: nothing to say. Truncated: the decoder ran into its limit (a repeating loop); such text is withheld.
                if(status is StatusTooShort or StatusTruncated){output.WriteLine(Result+JsonSerializer.Serialize(new Answer("",[])));continue;}
                Check(status,"Transcription");
                var words=new List<WordTime>();int n=count(session);
                for(int i=0;i<n;i++){var word=new Word();initWord(ref word);if(getWord(session,i,ref word)==0)words.Add(new((Marshal.PtrToStringUTF8(word.Text)??"").Trim(),word.Start,word.End));}
                output.WriteLine(Result+JsonSerializer.Serialize(new Answer(Marshal.PtrToStringUTF8(fullText(session))??"",words.ToArray())));
            }
            return 0;
        }catch(Exception ex){try{output.WriteLine(Failed+ex.Message.ReplaceLineEndings(" "));}catch(IOException){}return 1;}
        finally{if(session!=IntPtr.Zero)close?.Invoke(session);}
    }
    internal const int MinSamples=320,MaxSamples=16000*60;

    // Reads lines up to the next one of the protocol; anything else (a message a driver prints) is skipped.
    internal static (string Kind,string Text) Next(TextReader reader){
        while(true){
            string line=reader.ReadLine()??throw new IOException("The transcription runtime stopped unexpectedly.");
            if(line.StartsWith(Failed,StringComparison.Ordinal))throw new IOException(line[Failed.Length..]);
            if(line.StartsWith(Ready,StringComparison.Ordinal))return("ready",line[Ready.Length..]);
            if(line.StartsWith(Result,StringComparison.Ordinal))return("result",line[Result.Length..]);
        }
    }
    internal static ProcessStartInfo StartInfo(params string[] arguments){
        var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=new UTF8Encoding(false)};
        info.ArgumentList.Add("--transcribe-host");foreach(string argument in arguments)info.ArgumentList.Add(argument);return info;
    }
}

internal sealed class CohereTranscription : IDisposable
{
    readonly Process process;readonly ProcessJob? job;readonly BinaryWriter input;readonly WhisperVad? vad;
    internal string Device {get;private set;}="";
    internal long MemoryMB{get{process.Refresh();return process.PeakWorkingSet64/1048576;}}
    internal CohereTranscription(string model,WhisperOptions options,bool vulkan){
        if(!File.Exists(TranscribeHost.Library))throw new FileNotFoundException("The transcribe.cpp runtime (Program/Transcribe) is missing. Extract the complete portable package.");
        process=Process.Start(TranscribeHost.StartInfo(model,vulkan?"vulkan":"cpu",(options.CpuThreads>0?options.CpuThreads:4).ToString(CultureInfo.InvariantCulture)))??throw new IOException("Could not start the local transcription runtime.");
        input=new BinaryWriter(process.StandardInput.BaseStream);_=Task.Run(async()=>{try{while(await process.StandardError.ReadLineAsync()!=null){}}catch(Exception ex) when(ex is ObjectDisposedException or InvalidOperationException or IOException){}});
        try{
            job=new ProcessJob(process);vad=new WhisperVad();
            var ready=Task.Run(()=>TranscribeHost.Next(process.StandardOutput));if(!ready.Wait(TimeSpan.FromMinutes(3)))throw new TimeoutException("The transcription model did not start in time.");
            Device=ready.Result.Text;
            // A GPU request the runtime answers with another backend is not a GPU start: the engine then starts the CPU variant.
            if(vulkan&&!Device.Contains("vulkan",StringComparison.OrdinalIgnoreCase))throw new IOException("The GPU runtime did not start.");
        }catch(AggregateException ex){Dispose();throw ex.InnerException??ex;}
        catch{Dispose();throw;}
    }
    internal List<SpeechChunk> Transcribe(float[] audio){
        double offset=0,length;
        if(vad!=null){var range=vad.SpeechRange(audio);if(range==null)return [];offset=range.Value.Start/16.0;audio=audio[range.Value.Start..range.Value.End];}
        if(audio.Length<TranscribeHost.MinSamples)return [];length=audio.Length/16.0;
        var raw=new byte[audio.Length*4];Buffer.BlockCopy(audio,0,raw,0,raw.Length);input.Write(audio.Length);input.Write(raw);input.Flush();
        return Chunk(JsonSerializer.Deserialize<TranscribeHost.Answer>(TranscribeHost.Next(process.StandardOutput).Text)!,offset,length);
    }
    // Word times are passed on only when they belong to the words of the text (not for Chinese and Japanese, which are written without spaces).
    internal static List<SpeechChunk> Chunk(TranscribeHost.Answer answer,double offset,double length){
        string text=WhisperSpeech.Clean(answer.Text);if(text.Length==0)return [];
        var words=answer.Words.Where(w=>w.text.Length>0).Select(w=>new WordTime(w.text,offset+w.startMs,offset+w.endMs)).ToArray();
        bool timed=words.Length>0&&text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length==words.Length&&words.All(w=>w.endMs>=w.startMs);
        return timed?[new(words[0].startMs,words[^1].endMs,text,words)]:[new(offset,offset+length,text)];
    }
    public void Dispose(){
        vad?.Dispose();try{if(!process.HasExited){input.Write(-1);input.Flush();if(!process.WaitForExit(2000))process.Kill(true);}}catch(Exception ex) when(ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception){try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}}
        process.WaitForExit(5000);job?.Dispose();process.Dispose();
    }
}
