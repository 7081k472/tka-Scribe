using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace TkaScribe;

// The CPU VAD runs in the isolated Whisper worker, before an ASR HTTP request.
// Only the leading/trailing non-speech envelope is trimmed. Its offset is
// added back to every timestamp; pauses inside the envelope stay intact.
internal sealed class WhisperVad : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]struct ContextOptions{public int Threads;public byte UseGpu;public int Device;}
    [StructLayout(LayoutKind.Sequential)]struct Options{public float Threshold;public int MinSpeech,MinSilence;public float MaxSpeech;public int Pad;public float Overlap;}
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate ContextOptions ContextDefaults();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate Options Defaults();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate IntPtr Create([MarshalAs(UnmanagedType.LPUTF8Str)]string path,ContextOptions options);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate IntPtr Detect(IntPtr context,Options options,float[] samples,int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Count(IntPtr segments);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate float Time(IntPtr segments,int index);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void Free(IntPtr pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void LoadBackends([MarshalAs(UnmanagedType.LPUTF8Str)]string path);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    static readonly IntPtr library=Load();
    static IntPtr Load(){
        string directory=Path.Combine(AppContext.BaseDirectory,"Whisper");
        IntPtr ggml=LoadLibraryEx(Path.Combine(directory,"ggml.dll"),IntPtr.Zero,0x100|0x1000);
        if(ggml==IntPtr.Zero)throw new IOException("Could not load local speech detection backend.");
        Marshal.GetDelegateForFunctionPointer<LoadBackends>(NativeLibrary.GetExport(ggml,"ggml_backend_load_all_from_path"))(directory);
        IntPtr result=LoadLibraryEx(Path.Combine(directory,"whisper.dll"),IntPtr.Zero,0x100|0x1000);
        if(result==IntPtr.Zero)throw new IOException("Could not load local speech detector.");return result;
    }
    static T Api<T>(string name) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library,name));
    readonly Detect detect=Api<Detect>("whisper_vad_segments_from_samples");
    readonly Count count=Api<Count>("whisper_vad_segments_n_segments");
    readonly Time start=Api<Time>("whisper_vad_segments_get_segment_t0"),end=Api<Time>("whisper_vad_segments_get_segment_t1");
    readonly Free freeSegments=Api<Free>("whisper_vad_free_segments"),freeContext=Api<Free>("whisper_vad_free");
    readonly Options options;IntPtr context;
    internal WhisperVad(){
        using(var file=File.OpenRead(WhisperSpeech.ModelPath))if(Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant()!=WhisperSpeech.ModelHash)throw new InvalidDataException("Whisper speech detector checksum mismatch. Extract the complete portable package.");
        var setup=Api<ContextDefaults>("whisper_vad_default_context_params")();setup.Threads=1;setup.UseGpu=0;
        options=Api<Defaults>("whisper_vad_default_params")();options.Threshold=.5f;options.MinSpeech=100;options.MinSilence=250;options.Pad=150;options.Overlap=0;
        context=Api<Create>("whisper_vad_init_from_file_with_params")(WhisperSpeech.ModelPath,setup);
        if(context==IntPtr.Zero)throw new IOException("The local Whisper speech detector could not initialize.");
    }
    internal (int Start,int End)? SpeechRange(float[] audio){
        ObjectDisposedException.ThrowIf(context==IntPtr.Zero,this);if(audio.Length==0)return null;
        // This API resets the Silero recurrent state on EVERY call, including
        // between microphone and computer audio. No cross-source VAD history.
        IntPtr segments=detect(context,options,audio,audio.Length);
        if(segments==IntPtr.Zero)throw new IOException("Local speech detection failed.");
        try{
            int n=count(segments);if(n==0)return null;
            // The pinned C API returns centiseconds, i.e. 160 samples at 16 kHz.
            int first=Math.Clamp((int)Math.Floor(start(segments,0)*160),0,audio.Length);
            int last=Math.Clamp((int)Math.Ceiling(end(segments,n-1)*160),0,audio.Length);
            if(last<=first)throw new InvalidDataException("Speech detector returned an invalid audio interval.");
            return(first,last);
        }finally{freeSegments(segments);}
    }
    public void Dispose(){if(context!=IntPtr.Zero)freeContext(context);context=IntPtr.Zero;}
}
