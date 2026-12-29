using System.Runtime.InteropServices;

namespace TkaScribe;

// C ABI from the shipped NVIDIA v0.4.0 include/nemo_speech/asr.h. The number in the DLL name is the ABI version: a new one means the structures below have to be compared with the header.
internal static class N
{
    internal const string D = "nemo_speech_asr_c-3";
    [StructLayout(LayoutKind.Sequential)] internal struct Backend { public nuint size; public int gpu, reserved, cpu_threads; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int AbiMarker();
    internal static bool CpuThreadsSupported {
        get {
            if(!NativeLibrary.TryLoad(D,typeof(N).Assembly,DllImportSearchPath.ApplicationDirectory,out var library))return false;
            try{return NativeLibrary.TryGetExport(library,"nemo_speech_asr_live_cpu_threads_abi",out var marker)&&Marshal.GetDelegateForFunctionPointer<AbiMarker>(marker)()==1;}
            finally{NativeLibrary.Free(library);}
        }
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Model { public nuint size; public IntPtr path, name; }
    [StructLayout(LayoutKind.Sequential)] internal struct Endpoint { public nuint size; public byte enable, vad_based; public int silenceMs; }
    [StructLayout(LayoutKind.Sequential)] internal struct Streaming {public nuint size;public float chunk,left,right;public int rightContext;}
    [StructLayout(LayoutKind.Sequential)] internal struct Config
    { public nuint size; public IntPtr backend, model, streaming, decoder, vad, endpointing, postproc, diar, batching; }
    [StructLayout(LayoutKind.Sequential)] internal struct Options
    {
        public nuint size; public IntPtr request_id, language_code;
        public byte interim_results, enable_word_time_offsets, enable_automatic_punctuation, verbatim_transcripts, profanity_filter;
        public int stop_history_eou_ms; public IntPtr speech_contexts; public nuint speech_context_count;
        public int max_alternatives; public byte enable_speaker_diarization; public int max_speaker_count; public IntPtr target_language;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct SpeechContext {public nuint size;public IntPtr phrases;public nuint count;public float boost;}
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_create(ref Config c, out IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern void nemo_speech_asr_destroy(IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern Options nemo_speech_asr_recognition_options_default();
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_streaming_recognize(IntPtr r, ref Options o, out IntPtr s);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_stream_push_f32(IntPtr s, float[] f, nuint n, int rate);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_stream_next(IntPtr s, out IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_stream_finish(IntPtr s);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_recognize_f32(IntPtr recognizer,ref Options options,float[] samples,nuint count,int sampleRate,out IntPtr result);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern nuint nemo_speech_asr_result_word_count(IntPtr result,nuint alternative);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr nemo_speech_asr_result_word_text(IntPtr result,nuint alternative,nuint i);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_result_word_start_time(IntPtr result,nuint alternative,nuint i);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern int nemo_speech_asr_result_word_end_time(IntPtr result,nuint alternative,nuint i);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern void nemo_speech_asr_stream_close(IntPtr s);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern void nemo_speech_asr_result_destroy(IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] [return:MarshalAs(UnmanagedType.I1)] internal static extern bool nemo_speech_asr_result_is_final(IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr nemo_speech_asr_result_transcript(IntPtr r, nuint alt);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern float nemo_speech_asr_result_audio_processed(IntPtr r);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern nuint nemo_speech_asr_result_language_count(IntPtr r, nuint alt);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr nemo_speech_asr_result_language_code(IntPtr r, nuint alt, nuint i);
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr nemo_speech_asr_last_error();
    [DllImport(D, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr nemo_speech_asr_version();
    internal static void Check(int status) { if(status != 0) throw new InvalidOperationException(Marshal.PtrToStringUTF8(nemo_speech_asr_last_error()) ?? $"ASR {status}"); }
}

internal sealed class Recognizer : IDisposable
{
    public IntPtr Handle;
    string[] glossary;
    public void SetGlossary(string[] phrases)=>glossary=Glossary.Parse(string.Join("\n",phrases));
    public Recognizer(string path,int cpuThreads=0,string[]? glossary=null,ModelOptions? configuration=null)
    {
        this.glossary=Glossary.Parse(string.Join("\n",glossary??[]));
        if(cpuThreads is <0 or >32)throw new ArgumentOutOfRangeException(nameof(cpuThreads));
        if(cpuThreads!=0&&!N.CpuThreadsSupported)throw new NotSupportedException("This native runtime does not export CPU thread control. Use scripts/compare-threads.ps1 for comparison; the ABI extension requires scripts/build-native.ps1.");
        NativeMemory.Apply(configuration?.SchedulerNodes??NativeMemory.DefaultNodes);
        IntPtr p = Marshal.StringToCoTaskMemUTF8(path);
        var b = new N.Backend { size = (nuint)Marshal.SizeOf<N.Backend>(), gpu = Acceleration.CurrentBackend=="vulkan"?0:-1,cpu_threads=cpuThreads };
        var m = new N.Model { size = (nuint)Marshal.SizeOf<N.Model>(), path = p };
        configuration??=new(){SelectedModel=Models.IdFor(path)};configuration.Validate();
        var endpoint=new N.Endpoint{size=(nuint)Marshal.SizeOf<N.Endpoint>(),enable=(byte)(configuration.SelectedModel=="nemotron"?1:0),silenceMs=configuration.Nemotron.EndpointSilenceMs};
        var streaming=new N.Streaming{size=(nuint)Marshal.SizeOf<N.Streaming>(),chunk=.16f,left=1.6f,right=1.6f,rightContext=configuration.Nemotron.RightContextFrames};
        IntPtr sp=Marshal.AllocHGlobal(Marshal.SizeOf<N.Streaming>());
        IntPtr bp = Marshal.AllocHGlobal(Marshal.SizeOf<N.Backend>()), mp = Marshal.AllocHGlobal(Marshal.SizeOf<N.Model>()), ep=Marshal.AllocHGlobal(Marshal.SizeOf<N.Endpoint>());
        try {
            Marshal.StructureToPtr(b,bp,false); Marshal.StructureToPtr(m,mp,false);Marshal.StructureToPtr(endpoint,ep,false);
            Marshal.StructureToPtr(streaming,sp,false);
            var c = new N.Config { size=(nuint)Marshal.SizeOf<N.Config>(), backend=bp, model=mp, endpointing=ep,streaming=sp };
            N.Check(N.nemo_speech_asr_create(ref c, out Handle));
        } finally { Marshal.FreeCoTaskMem(p); Marshal.FreeHGlobal(bp); Marshal.FreeHGlobal(mp);Marshal.FreeHGlobal(ep);Marshal.FreeHGlobal(sp); }
    }
    public IntPtr Open(string language="auto")
    {
        using var context=new SpeechContextMemory(glossary);
        var o = N.nemo_speech_asr_recognition_options_default();
        context.Apply(ref o);
        o.interim_results=1; o.enable_word_time_offsets=1;o.enable_automatic_punctuation=1;
        var lang=Marshal.StringToCoTaskMemUTF8(language);
        try { o.language_code=lang; N.Check(N.nemo_speech_asr_streaming_recognize(Handle,ref o,out var s)); return s; }
        finally { Marshal.FreeCoTaskMem(lang); }
    }
    public List<(double Start,double End,string Text)> Refine(float[] samples,string language)
    {
        using var context=new SpeechContextMemory(glossary);
        var o=N.nemo_speech_asr_recognition_options_default();o.enable_word_time_offsets=1;o.enable_automatic_punctuation=1;var lang=Marshal.StringToCoTaskMemUTF8(language);
        context.Apply(ref o);
        try {
            o.language_code=lang;N.Check(N.nemo_speech_asr_recognize_f32(Handle,ref o,samples,(nuint)samples.Length,16000,out var result));
            try {var words=new List<(double,double,string)>();for(nuint i=0;i<N.nemo_speech_asr_result_word_count(result,0);i++)words.Add((N.nemo_speech_asr_result_word_start_time(result,0,i),N.nemo_speech_asr_result_word_end_time(result,0,i),Marshal.PtrToStringUTF8(N.nemo_speech_asr_result_word_text(result,0,i))??""));return words;}
            finally {N.nemo_speech_asr_result_destroy(result);}
        }finally {Marshal.FreeCoTaskMem(lang);}
    }
    public void Dispose() { if(Handle!=IntPtr.Zero) N.nemo_speech_asr_destroy(Handle); Handle=IntPtr.Zero; }
}

// The C API copies strings into native request options synchronously.
internal sealed class SpeechContextMemory : IDisposable
{
    readonly List<IntPtr> strings=[];IntPtr array,context;
    public SpeechContextMemory(string[] phrases){
        if(phrases.Length==0)return;
        try{
            array=Marshal.AllocHGlobal(checked(phrases.Length*IntPtr.Size));
            for(int i=0;i<phrases.Length;i++){var p=Marshal.StringToCoTaskMemUTF8(phrases[i]);strings.Add(p);Marshal.WriteIntPtr(array,i*IntPtr.Size,p);}
            context=Marshal.AllocHGlobal(Marshal.SizeOf<N.SpeechContext>());
            Marshal.StructureToPtr(new N.SpeechContext{size=(nuint)Marshal.SizeOf<N.SpeechContext>(),phrases=array,count=(nuint)phrases.Length,boost=2f},context,false);
        }catch{Dispose();throw;}
    }
    public void Apply(ref N.Options options){options.speech_contexts=context;options.speech_context_count=context==IntPtr.Zero?0u:1u;}
    public void Dispose(){foreach(var p in strings)Marshal.FreeCoTaskMem(p);strings.Clear();if(array!=IntPtr.Zero){Marshal.FreeHGlobal(array);array=IntPtr.Zero;}if(context!=IntPtr.Zero){Marshal.FreeHGlobal(context);context=IntPtr.Zero;}}
}
