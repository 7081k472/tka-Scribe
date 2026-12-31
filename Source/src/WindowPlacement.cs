using System.Runtime.InteropServices;
namespace TkaScribe;

// Position and size of the main window as last seen (physical pixels, window without the summary column) and whether it was maximized.
public sealed class SavedWindow
{
    public int Left {get;set;}public int Top {get;set;}public int Width {get;set;}public int Height {get;set;}public bool Maximized {get;set;}
}

// Restores the window where it was. The saved place is used only when the monitor it was on is still there; otherwise the window opens
// in its default place and size on the primary monitor. A window larger than the monitor is made to fit.
internal static class WindowPlacement
{
    internal readonly record struct Area(int Left,int Top,int Right,int Bottom){internal int Width=>Right-Left;internal int Height=>Bottom-Top;}
    // The saved place is sensible: not tiny, not absurd, and its title bar (top centre) lies on a monitor that exists now.
    internal static bool Usable(SavedWindow? saved,Func<int,int,Area?> workAreaAt)=>saved!=null&&saved.Width>=300&&saved.Height>=200&&saved.Width<=20000&&saved.Height<=20000&&workAreaAt(saved.Left+saved.Width/2,saved.Top+16)!=null;
    // Keeps the window inside the work area of its monitor.
    internal static SavedWindow Fit(SavedWindow saved,Area work){
        int width=Math.Min(saved.Width,work.Width),height=Math.Min(saved.Height,work.Height);
        int left=Math.Clamp(saved.Left,work.Left,Math.Max(work.Left,work.Right-width)),top=Math.Clamp(saved.Top,work.Top,Math.Max(work.Top,work.Bottom-height));
        return new(){Left=left,Top=top,Width=width,Height=height,Maximized=saved.Maximized};
    }
    // The window without the summary column: its right edge stays, the column's width is taken off on the left.
    internal static SavedWindow WithoutSummary(SavedWindow normal,int summaryPixels)=>summaryPixels<=0||summaryPixels>=normal.Width-300?normal:new(){Left=normal.Left+summaryPixels,Top=normal.Top,Width=normal.Width-summaryPixels,Height=normal.Height,Maximized=normal.Maximized};

    [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public Rect Monitor,Work;public uint Flags;}
    [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(Point point,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect rect);
    // Corner of the work area nearest to a point, with a margin: where a small window is shown "next to the taskbar".
    internal static (int X,int Y) Corner(Area work,int pointX,int pointY,int width,int height,int margin=12){
        int x=pointX>=work.Left+work.Width/2?work.Right-width-margin:work.Left+margin,y=pointY>=work.Top+work.Height/2?work.Bottom-height-margin:work.Top+margin;
        return (Math.Max(work.Left,x),Math.Max(work.Top,y));
    }
    internal static bool MoveTo(IntPtr window,int x,int y)=>window!=IntPtr.Zero&&SetWindowPos(window,IntPtr.Zero,x,y,0,0,0x0015); // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    // Work area (without taskbar) of the monitor at a screen point, or null when no monitor is there.
    internal static Area? WorkAreaAt(int x,int y){
        IntPtr monitor=MonitorFromPoint(new Point{X=x,Y=y},0);if(monitor==IntPtr.Zero)return null;
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};if(!GetMonitorInfo(monitor,ref info))return null;
        return new(info.Work.Left,info.Work.Top,info.Work.Right,info.Work.Bottom);
    }
    // Work area of the monitor a window is on (or nearest to), physical pixels.
    internal static Area? WorkAreaOf(IntPtr window){
        if(window==IntPtr.Zero)return null;IntPtr monitor=MonitorFromWindow(window,2);if(monitor==IntPtr.Zero)return null;
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};if(!GetMonitorInfo(monitor,ref info))return null;
        return new(info.Work.Left,info.Work.Top,info.Work.Right,info.Work.Bottom);
    }
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    // 0.12.7 (user request 2026-12-03): where a window opened from the main window goes (physical pixels). Always inside the work area of the
    // main window's monitor (SystemParameters.WorkArea is only the primary monitor, which put windows on another screen). With an anchor
    // (the button that opened it) centred below it, or above it when there is no room below; otherwise centred on the main window.
    internal static (int X,int Y) Near(Area work,Area owner,Area? anchor,int width,int height,int gap=8){
        int x,y;
        if(anchor is {} a){x=a.Left+a.Width/2-width/2;y=a.Bottom+gap;if(y+height>work.Bottom&&a.Top-gap-height>=work.Top)y=a.Top-gap-height;}
        else{x=owner.Left+(owner.Width-width)/2;y=owner.Top+(owner.Height-height)/2;}
        return (Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-width)),Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-height)));
    }
    // Shows a window of the main window near its anchor on the main window's monitor: moved before it becomes visible, and once more after
    // its first layout (a window that sizes to its content, or one created at another DPI, has its final size only then).
    internal static void PlaceNear(System.Windows.Window window,System.Windows.Window owner,System.Windows.FrameworkElement? anchor=null){
        window.WindowStartupLocation=System.Windows.WindowStartupLocation.Manual;
        if(!double.IsNaN(owner.Left)&&!double.IsNaN(owner.Top)){window.Left=owner.Left+24;window.Top=owner.Top+24;} // created on the owner's monitor
        Area? AnchorArea(){
            try{if(anchor==null||!anchor.IsVisible||System.Windows.PresentationSource.FromVisual(anchor)==null)return null;var a=anchor.PointToScreen(new System.Windows.Point(0,0));var b=anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth,anchor.ActualHeight));return new((int)Math.Round(a.X),(int)Math.Round(a.Y),(int)Math.Round(b.X),(int)Math.Round(b.Y));}catch(InvalidOperationException){return null;}
        }
        var anchorArea=AnchorArea(); // taken now: the anchor may be in a menu or panel that closes
        void Apply(bool keepNear){
            IntPtr handle=new System.Windows.Interop.WindowInteropHelper(window).Handle,main=new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            if(handle==IntPtr.Zero||WorkAreaOf(main) is not {} work||!GetWindowRect(handle,out var r)||!GetWindowRect(main,out var o))return;
            int width=Math.Min(r.Right-r.Left,work.Width),height=Math.Min(r.Bottom-r.Top,work.Height);bool resize=width!=r.Right-r.Left||height!=r.Bottom-r.Top;
            var (x,y)=keepNear?Near(work,new(o.Left,o.Top,o.Right,o.Bottom),anchorArea,width,height):(Math.Clamp(r.Left,work.Left,Math.Max(work.Left,work.Right-width)),Math.Clamp(r.Top,work.Top,Math.Max(work.Top,work.Bottom-height)));
            if(x!=r.Left||y!=r.Top||resize)SetWindowPos(handle,IntPtr.Zero,x,y,width,height,resize?0x0014u:0x0015u);
        }
        window.SourceInitialized+=(_,_)=>Apply(true);
        void Again(object? s,EventArgs e){window.ContentRendered-=Again;Apply(window.SizeToContent!=System.Windows.SizeToContent.Manual);}window.ContentRendered+=Again;
    }
    internal static SavedWindow? Current(IntPtr window){if(window==IntPtr.Zero||!GetWindowRect(window,out var r))return null;return new(){Left=r.Left,Top=r.Top,Width=r.Right-r.Left,Height=r.Bottom-r.Top};}
    // Makes a window wider (or narrower with a negative value), in device-independent pixels, as far as its screen allows, and returns by how much.
    // The right edge stays (left: the room is added on the left), or the left edge; a maximized window is left as it is.
    internal static double Grow(System.Windows.Window window,double by,bool left=false){
        IntPtr handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if(window.WindowState!=System.Windows.WindowState.Normal||WorkAreaOf(handle) is not {} work||!GetWindowRect(handle,out var r))return 0;
        double dpi=System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;int now=r.Right-r.Left,wanted=Math.Max(300,now+(int)Math.Round(by*dpi));if(by>0)wanted=Math.Max(now,Math.Min(wanted,work.Width));
        if(wanted==now)return 0;int x=left?r.Right-wanted:r.Left;if(by>0)x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-wanted));
        SetWindowPos(handle,IntPtr.Zero,x,r.Top,wanted,r.Bottom-r.Top,0x0014);return GetWindowRect(handle,out var after)?(after.Right-after.Left-now)/dpi:0;
    }
    // Moves and sizes the window (not activating it); returns whether a saved place was applied.
    internal static bool Restore(IntPtr window,SavedWindow? saved){
        if(window==IntPtr.Zero||!Usable(saved,WorkAreaAt))return false;
        var work=WorkAreaAt(saved!.Left+saved.Width/2,saved.Top+16)!.Value;var place=Fit(saved,work);
        return SetWindowPos(window,IntPtr.Zero,place.Left,place.Top,place.Width,place.Height,0x0014); // SWP_NOZORDER | SWP_NOACTIVATE
    }
}
