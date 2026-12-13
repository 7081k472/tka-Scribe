using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TkaScribe;

// 0.14.0.6: NeMo-Speech.cpp (v0.2.0, checked again with v0.3.1) creates every ggml scheduler for 65536 graph nodes. ggml then reserves about 1.26 GB per scheduler (up to four on
// the GPU) that stays almost untouched: the packaged models need at most 2733 nodes. The shipped DLL stays byte-for-byte unchanged; its imported
// ggml_backend_sched_new is redirected in this process to a function that passes a smaller size on. When the import cannot be found (another runtime
// version), nothing is changed and the runtime works as delivered.
internal static class NativeMemory
{
    internal const int RuntimeNodes=65536,DefaultNodes=16384;
    // Settings > Models > Transcription. 8192 is the smallest choice: the models need up to 2733 nodes, a full scheduler would end the worker.
    internal static readonly int[] Choices=[8192,16384,32768,65536];
    static int nodes=DefaultNodes;
    internal static nuint SchedulerNodes(nuint requested,int chosen)=>requested==RuntimeNodes?(nuint)chosen:requested;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr SchedNew(IntPtr backends,IntPtr bufferTypes,int count,nuint nodes,byte parallel,byte offload);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32",SetLastError=true)] static extern bool VirtualProtect(IntPtr address,nuint size,uint protection,out uint previous);
    static readonly object gate=new();static SchedNew? original,replacement;
    // True once the smaller size is in use. Call before the first recognizer is created; the runtime library is loaded here if it is not yet.
    internal static bool Apply(int chosen){
        lock(gate){
            nodes=chosen;if(original!=null)return true;
            try{
                _=N.nemo_speech_asr_version();
                IntPtr module=GetModuleHandle("nemo_speech_asr.dll");if(module==IntPtr.Zero)return false;
                IntPtr slot=ImportSlot(module,"ggml_backend_sched_new");if(slot==IntPtr.Zero)return false;
                var native=Marshal.GetDelegateForFunctionPointer<SchedNew>(Marshal.ReadIntPtr(slot));
                SchedNew smaller=(backends,types,count,requested,parallel,offload)=>native(backends,types,count,SchedulerNodes(requested,nodes),parallel,offload);
                IntPtr target=Marshal.GetFunctionPointerForDelegate(smaller);
                if(!VirtualProtect(slot,(nuint)IntPtr.Size,4,out uint previous))return false;
                replacement=smaller; // native code keeps the address: never collected
                Marshal.WriteIntPtr(slot,target);VirtualProtect(slot,(nuint)IntPtr.Size,previous,out _);
                original=native;return true;
            }catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){return false;}
        }
    }
    // The address of the import-table entry of a loaded 64-bit module for the named function; zero when the module does not import it.
    static IntPtr ImportSlot(IntPtr module,string function){
        int pe=Marshal.ReadInt32(module,0x3c),optional=pe+24;
        if(Marshal.ReadInt32(module,pe)!=0x4550||Marshal.ReadInt16(module,optional)!=0x20b)return IntPtr.Zero;
        int table=Marshal.ReadInt32(module,optional+112+8);if(table==0)return IntPtr.Zero;
        for(;Marshal.ReadInt32(module,table+12)!=0;table+=20){
            int names=Marshal.ReadInt32(module,table),addresses=Marshal.ReadInt32(module,table+16);if(names==0)continue;
            for(int i=0;;i+=8){
                long name=Marshal.ReadInt64(module,names+i);if(name==0)break;
                if(name>0&&Marshal.PtrToStringAnsi(module+(int)name+2)==function)return module+addresses+i;
            }
        }
        return IntPtr.Zero;
    }
    // --test: the pinned runtime still has the import this relies on (without a model).
    internal static void Unit(){
        void Require(bool ok,string what){if(!ok)throw new Exception(what);}
        var options=new ModelOptions();Require(options.SchedulerNodes==16384&&Choices.Contains(DefaultNodes)&&Choices.Min()>=8192,"0.14.0.6: 16384 steps by default");
        foreach(int choice in Choices){options.SchedulerNodes=choice;var saved=System.Text.Json.JsonSerializer.Deserialize<ModelOptions>(System.Text.Json.JsonSerializer.Serialize(options))!;saved.Normalize();saved.Validate();Require(saved.SchedulerNodes==choice,"0.14.0.6: the chosen number of steps survives the settings file");}
        options.SchedulerNodes=100;options.Normalize();Require(options.SchedulerNodes==16384,"0.14.0.6: an invalid number of steps falls back to the default");
        Require(SchedulerNodes(65536,16384)==16384&&SchedulerNodes(65536,8192)==8192&&SchedulerNodes(2048,16384)==2048&&SchedulerNodes(131072,16384)==131072,"0.14.0.6: only the runtime's oversized scheduler is made smaller");
        if(!File.Exists(Path.Combine(AppContext.BaseDirectory,"nemo_speech_asr.dll"))){Console.WriteLine("SKIP: scheduler import (the speech runtime is not next to this build)");return;}
        Require(Apply(DefaultNodes)&&Apply(DefaultNodes),"0.14.0.6: the scheduler import of the packaged speech runtime is found");
        Console.WriteLine("PASS: speech recognition reserves a small scheduler");
    }
    // --memory-test <model> [cpu|vulkan]: a real recognition must stay below the reservation it had before 0.14.0.6 (3.5 GB CPU, 6.5 GB GPU).
    internal static int Check(string model,string backend){
        Environment.SetEnvironmentVariable(Acceleration.BackendVariable,backend);NativeRuntime.Configure();
        using var recognizer=new Recognizer(model);string text=string.Join(" ",recognizer.Refine(Acceleration.Sample(),"auto").Select(x=>x.Text));
        using var process=Process.GetCurrentProcess();long reserved=process.PrivateMemorySize64>>20,limit=backend=="vulkan"?4000:2500;
        bool ok=original!=null&&reserved<limit&&text.Contains("Monday",StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"{(ok?"PASS":"FAIL")}: {backend} reserves {reserved} MB (limit {limit}), smaller scheduler {original!=null}, sample recognized {text.Contains("Monday",StringComparison.OrdinalIgnoreCase)}");
        return ok?0:1;
    }
}
