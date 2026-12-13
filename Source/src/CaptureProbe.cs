using System.Diagnostics;
using System.Text.Json;
namespace TkaScribe;
// Measurement helper (--capture-cpu <seconds>): runs the real microphone and loopback capture for a few seconds with the audio discarded
// and reports the CPU time this process used. It stores nothing.
internal static class CaptureProbe
{
    internal static int Run(int seconds){
        long[] frames=new long[2];string? failure=null;
        using var microphone=new Capture(0,false,_=>Interlocked.Increment(ref frames[0]),m=>failure=m);using var loopback=new Capture(1,true,_=>Interlocked.Increment(ref frames[1]),m=>failure=m);
        microphone.Start();loopback.Start();Thread.Sleep(2000);
        var process=Process.GetCurrentProcess();process.Refresh();var cpuStart=process.TotalProcessorTime;long framesStart=frames[0]+frames[1];var watch=Stopwatch.StartNew();
        Thread.Sleep(Math.Max(1,seconds)*1000);process.Refresh();var cpu=process.TotalProcessorTime-cpuStart;watch.Stop();
        Console.WriteLine(JsonSerializer.Serialize(new{seconds=Math.Round(watch.Elapsed.TotalSeconds,1),cpuSeconds=Math.Round(cpu.TotalSeconds,3),percentOfOneCore=Math.Round(100*cpu.TotalSeconds/watch.Elapsed.TotalSeconds,2),microphoneFrames=frames[0],loopbackFrames=frames[1],framesDuringMeasurement=frames[0]+frames[1]-framesStart,threads=process.Threads.Count,failure}));
        return 0;
    }
}