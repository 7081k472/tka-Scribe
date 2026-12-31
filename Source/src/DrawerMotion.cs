using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
namespace TkaScribe;
// Resize and move in one native operation so the right edge never shifts between frames.
internal sealed class DrawerMotion
{
    [StructLayout(LayoutKind.Sequential)]struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct MonitorInfo {public int Size;public Rect Monitor,Work;public uint Flags;}
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    readonly IntPtr handle;readonly Rect bounds;readonly double dpi;readonly bool resize,both;readonly Rect work;
    public double Width=> (bounds.Right-bounds.Left)/dpi;
    public double AvailableWidth {get;}
    // both: when the room on the left of the screen is used up, the window grows to the right (window layout "Sheet", which is wider).
    public DrawerMotion(Window window,bool both=false){this.both=both;
        handle=new WindowInteropHelper(window).Handle;GetWindowRect(handle,out bounds);dpi=VisualTreeHelper.GetDpi(window).DpiScaleX;resize=window.WindowState==WindowState.Normal;
        var monitor=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};GetMonitorInfo(MonitorFromWindow(handle,2),ref monitor);work=monitor.Work;AvailableWidth=resize?Math.Max(Width,((both?work.Right:bounds.Right)-work.Left)/dpi):Width;
    }
    public void Apply(double width){if(!resize||!IsWindow(handle))return;int pixels=(int)Math.Round(width*dpi);if(!SetWindowPos(handle,IntPtr.Zero,both?Math.Max(Math.Min(bounds.Left,work.Left),bounds.Right-pixels):bounds.Right-pixels,bounds.Top,pixels,bounds.Bottom-bounds.Top,0x14))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
    internal static int Right(Window window){GetWindowRect(new WindowInteropHelper(window).Handle,out var rect);return rect.Right;}
}
