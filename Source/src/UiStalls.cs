using System.Runtime.InteropServices;
namespace TkaScribe;

// 0.15.6.1: how long the window did not react while a recording ran. Measured with the clock of the window, which should tick every 100 ms: a tick
// that comes late means that the window was busy. Once a minute one line of numbers goes to the session log, never any content.
internal sealed class UiStalls
{
    internal const double Tick=.1,Limit=.25,Interval=60;
    internal sealed record Minute(string kind,string at,int paragraphs,int stalls,double longestMs,double lateMs);
    double last=-1,since;int count;double longest,late;
    internal void Reset(){last=-1;count=0;longest=late=0;}
    // "now" in seconds. Returns the numbers of the last minute when it is over.
    internal Minute? Feed(double now,int paragraphs){
        if(last<0){last=since=now;return null;}
        double delay=now-last-Tick;last=now;
        if(delay>0){late+=delay;if(delay>longest)longest=delay;if(delay>=Limit)count++;}
        if(now-since<Interval)return null;
        var minute=new Minute("window",Diagnostics.Now(),paragraphs,count,Math.Round(longest*1000),Math.Round(late*1000));since=now;count=0;longest=late=0;return minute;
    }
    [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong time);
    // Seconds since the start of Windows without the time in sleep mode.
    internal static double Now=>QueryUnbiasedInterruptTime(out ulong time)?time/1e7:Environment.TickCount64/1000.0;
}
internal sealed partial class MainWindow
{
    readonly UiStalls stalls=new();
    // Every tick of the window clock.
    void WatchStalls(){if(!capturing)stalls.Reset();else if(stalls.Feed(UiStalls.Now,rows.Count) is {} minute)Diagnostics.Current?.Record(minute);}
}
