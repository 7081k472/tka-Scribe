using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace TkaScribe;

internal sealed class ScreenshotOptions
{
    internal static readonly int[] Intervals=[2,5,10,15,30,60,120];
    internal static readonly int[] Qualities=[35,50,60,75,90];
    internal static readonly int[] TextBudgets=[1500,3000,6000];
    public bool Enabled {get;set;}=false;
    // 0.15.0.1: the displays recorded (numbers 1 to 4, left to right); null (settings of earlier versions) means all when Enabled.
    // Enabled is true exactly when at least one display is chosen.
    public List<int>? Screens {get;set;}
    public int IntervalSeconds {get;set;}=15;
    public int JpegQuality {get;set;}=50;
    // Text on screen: recognized locally (OCR) into "<name>.screen-ocr.txt" and, when SummaryText is on, supplied to the summary.
    public bool Ocr {get;set;}=true;
    public bool SummaryText {get;set;}=true;
    public int SummaryTextChars {get;set;}=3000;
    // After each recording the screenshots of every part are also encoded into one H.265 video beside the transcript.
    public bool Video {get;set;}=true;
    public int VideoQuality {get;set;}=26;
    // Off by default: delete the screenshot folder of a part once its video exists and its text has been read.
    public bool DeleteAfterVideo {get;set;}=false;
    public void Normalize(){
        Screens=Screens==null?(Enabled?[1,2,3,4]:[]):Screens.Where(n=>n is>=1 and <=4).Distinct().Order().ToList();Enabled=Screens.Count>0;
        if(!Intervals.Contains(IntervalSeconds))IntervalSeconds=15;
        if(!Qualities.Contains(JpegQuality))JpegQuality=50;
        if(!TextBudgets.Contains(SummaryTextChars))SummaryTextChars=3000;
        if(!ScreenVideo.Qualities.Contains(VideoQuality))VideoQuality=26;
    }
    internal static string IntervalLabel(int seconds)=>seconds<60?$"{seconds} seconds":seconds==60?"1 minute":$"{seconds/60} minutes";
    internal static string QualityLabel(int quality)=>quality switch{35=>"35 · smallest files, small text may blur",50=>"50 · small files, small text readable (default)",60=>"60 · balanced",75=>"75 · sharper, larger files",_=>"90 · near lossless, largest files"};
}

internal sealed record ScreenShot(string Path,DateTimeOffset Time,int Display);

// Periodically stores every connected display as a full-resolution JPEG. No
// downscaling: small on-screen text has to stay legible for later image models.
// Capture runs on its own thread and never blocks audio or recognition.
internal sealed class ScreenRecorder : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Rect{public int Left,Top,Right,Bottom;}
    delegate bool MonitorProc(IntPtr monitor,IntPtr dc,ref Rect area,IntPtr data);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorProc callback,IntPtr data);
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    readonly ScreenshotOptions options;readonly Func<DateTimeOffset,string?> folderFor;readonly Action<string> status;
    readonly CancellationTokenSource stop=new();readonly Thread thread;readonly object gate=new();readonly List<ScreenShot> shots=new();
    readonly Dictionary<int,byte[]> previous=new();bool reported;string lastFolder="";
    internal Func<bool> Active=()=>true;
    // Called after each image is stored; the window hands it to the text recognition worker.
    internal Action<ScreenShot>? Saved;
    internal ScreenShot[] Shots {get{lock(gate)return shots.ToArray();}}
    internal int Count {get{lock(gate)return shots.Count;}}
    internal ScreenRecorder(ScreenshotOptions options,Func<DateTimeOffset,string?> folderFor,Action<string> status){
        this.options=options;this.folderFor=folderFor;this.status=status;
        thread=new Thread(Loop){IsBackground=true,Name="Screenshots",Priority=ThreadPriority.BelowNormal};thread.Start();
    }
    void Loop(){
        // Physical pixels on every monitor, independent of the UI thread's DPI mode.
        try{SetThreadDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
        while(!stop.IsCancellationRequested){
            if(options.Enabled&&Active())try{CaptureAll(DateTimeOffset.UtcNow);reported=false;}
                catch(Exception ex){if(!reported){reported=true;status("Screen image skipped: "+ex.Message);}}
            if(stop.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Clamp(options.IntervalSeconds,2,120))))break;
        }
    }
    internal static List<(int Left,int Top,int Width,int Height)> Displays(){
        var list=new List<(int,int,int,int)>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(IntPtr _,IntPtr _,ref Rect r,IntPtr _)=>{if(r.Right>r.Left&&r.Bottom>r.Top)list.Add((r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top));return true;},IntPtr.Zero);
        return list.OrderBy(x=>x.Item1).ThenBy(x=>x.Item2).ToList();
    }
    // The same numbering on the UI thread (the monitor symbols and the number shown on each display).
    // Runs with the physical pixels of every display, whatever its scale.
    internal static void InPhysicalPixels(Action work){
        IntPtr before=IntPtr.Zero;try{before=SetThreadDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
        try{work();}finally{if(before!=IntPtr.Zero)SetThreadDpiAwarenessContext(before);}
    }
    internal static List<(int Left,int Top,int Width,int Height)> PhysicalDisplays(){
        IntPtr before=IntPtr.Zero;try{before=SetThreadDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
        try{return Displays();}finally{if(before!=IntPtr.Zero)SetThreadDpiAwarenessContext(before);}
    }
    internal int CaptureAll(DateTimeOffset utc){
        string? folder=folderFor(utc);if(folder==null)return 0;int saved=0;
        // Monitor rectangles and the screen copy must use the same physical-pixel coordinates.
        // Without per-monitor awareness, displays with a different scale are captured black.
        IntPtr before=IntPtr.Zero;try{before=SetThreadDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
        try{
            var displays=Displays();var chosen=options.Screens;
            for(int i=0;i<displays.Count;i++){
                if(chosen!=null&&!chosen.Contains(i+1))continue;
                var d=displays[i];using var bitmap=new System.Drawing.Bitmap(d.Width,d.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.CopyFromScreen(d.Left,d.Top,0,0,new System.Drawing.Size(d.Width,d.Height),System.Drawing.CopyPixelOperation.SourceCopy);
                if(Store(bitmap,i+1,utc,folder)!=null)saved++;
            }
        }finally{if(before!=IntPtr.Zero)SetThreadDpiAwarenessContext(before);}
        return saved;
    }
    // An unchanged display is not written again: the previous image still describes it.
    internal string? Store(System.Drawing.Bitmap bitmap,int display,DateTimeOffset utc,string folder){
        if(!string.Equals(lastFolder,folder,StringComparison.OrdinalIgnoreCase)){previous.Clear();lastFolder=folder;}
        byte[] hash;var area=new System.Drawing.Rectangle(0,0,bitmap.Width,bitmap.Height);var data=bitmap.LockBits(area,System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try{unsafe{hash=SHA256.HashData(new ReadOnlySpan<byte>((void*)data.Scan0,Math.Abs(data.Stride)*data.Height));}}finally{bitmap.UnlockBits(data);}
        if(previous.TryGetValue(display,out var last)&&last.AsSpan().SequenceEqual(hash))return null;
        Directory.CreateDirectory(folder);string path=System.IO.Path.Combine(folder,"S_"+utc.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss")+"_display"+display+".jpg"); // "S_" sorts the screenshots after the other files of the part
        Save(bitmap,path+".tmp",options.JpegQuality);File.Move(path+".tmp",path,true);previous[display]=hash;
        ScreenShot shot=new(path,utc,display);lock(gate)shots.Add(shot);try{Saved?.Invoke(shot);}catch(Exception fault){Faults.Note("screen image",fault);}return path;
    }
    internal static void Save(System.Drawing.Bitmap bitmap,string path,int quality){
        var codec=System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
        using var parameters=new System.Drawing.Imaging.EncoderParameters(1);parameters.Param[0]=new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality,(long)Math.Clamp(quality,1,100));
        using var stream=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);bitmap.Save(stream,codec,parameters);
    }
    int disposed;
    // Safe to call repeatedly: the window disposes the previous recorder again when the next recording starts.
    public void Dispose(){
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        stop.Cancel();bool finished=Thread.CurrentThread==thread||thread.Join(TimeSpan.FromSeconds(5));
        if(finished)stop.Dispose();
    }
}
