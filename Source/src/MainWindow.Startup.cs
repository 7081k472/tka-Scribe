using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;
// Start with Windows (--startup). The window used to be shown at opacity 0 and hidden once loaded: a WPF window without transparency
// shows a black rectangle until its first frame, and right after logon that frame can be late or never come (2026-11-23: the graphics
// driver wrote several live kernel dumps in the first minutes after boot while the autostart apps started), so a black window stayed.
// Now the window is shown minimized, which draws nothing on the desktop, the Loaded set-up (taskbar, tray icon, recovery) runs, and the
// window is hidden right away. Without a tray icon it opens normally instead. The first time the window is opened from the tray after
// such a start, after waking up or after a display change, its render target is rebuilt once, the usual remedy for a WPF window that
// stays black after the graphics device was reset.
internal sealed partial class MainWindow
{
    internal bool StartHidden {get;private set;}
    bool restoreMaximized,renderRefreshPending;
    internal bool RenderRefreshPending=>renderRefreshPending;
    bool loadedMinimized;
    internal void PrepareHiddenStart(){
        StartHidden=true;renderRefreshPending=true;ShowActivated=false;WindowState=WindowState.Minimized;
        Loaded+=(_,_)=>{loadedMinimized=WindowState==WindowState.Minimized;Dispatcher.BeginInvoke(new Action(FinishHiddenStart),DispatcherPriority.Loaded);};
    }
    // --startup-test: the start with Windows path in a real window (also run by the release).
    internal async Task CheckHiddenStart(){
        for(int i=0;i<100&&StartHidden;i++)await Task.Delay(20);
        if(StartHidden||!loadedMinimized)throw new Exception("The start with Windows shows the window minimized while it loads (no black window on the desktop)");
        if(tray==null||!minimizeOnClose)throw new Exception("The tray icon initializes at the start with Windows");
        if(IsVisible||!RenderRefreshPending)throw new Exception("After the start with Windows the window waits hidden in the tray with one render refresh pending");
        RestoreFromTray(false);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(100);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        // The native state counts (2026-11-23: WPF reported Normal while Windows still showed the window minimized).
        if(!IsVisible||WindowState!=WindowState.Normal||NativeMinimized||RenderRefreshPending||PresentationSource.FromVisual(this) is not HwndSource source||source.CompositionTarget.RenderMode!=RenderMode.Default)throw new Exception("Opening from the tray shows the window and rebuilds its rendering once, back on the graphics chip");
        Console.WriteLine("PASS: start with Windows loads minimized, waits hidden in the tray and rebuilds the rendering once when it is opened");
        RequestQuit();
    }
    void FinishHiddenStart(){
        if(!StartHidden)return;StartHidden=false;
        // Tray icon available: wait in the tray. The window stays minimized while hidden (WPF does not apply a new state to a hidden
        // window: the native window stayed iconic when it was opened), RestoreFromTray brings it back to normal or maximized.
        if(minimizeOnClose){Hide();return;}
        WindowState=restoreMaximized?WindowState.Maximized:WindowState.Normal;restoreMaximized=false;
    }
    // State for a window that comes back from the minimized hidden start (or from being minimized).
    WindowState Restored(){var state=restoreMaximized?WindowState.Maximized:WindowState.Normal;restoreMaximized=false;return state;}
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    internal bool NativeMinimized=>IsIconic(new WindowInteropHelper(this).Handle);
    // Saved maximized state at a hidden start is applied when the window first opens, not while it starts minimized.
    bool KeepMaximizedForLater(){if(!StartHidden)return false;restoreMaximized=true;return true;}
    void WatchGraphics(){
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerForRendering;
        Closed+=(_,_)=>{Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=OnDisplayChanged;Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerForRendering;};
    }
    void OnDisplayChanged(object? sender,EventArgs e){renderRefreshPending=true;Dispatcher.BeginInvoke(new Action(BuildScreenPicker));}
    void OnPowerForRendering(object? sender,Microsoft.Win32.PowerModeChangedEventArgs e){if(e.Mode==Microsoft.Win32.PowerModes.Resume)renderRefreshPending=true;}
    // One frame in software, then hardware again: WPF creates a new render target for the window.
    internal void RefreshRendering(){
        if(!renderRefreshPending)return;renderRefreshPending=false;
        if(PresentationSource.FromVisual(this) is not HwndSource source||source.CompositionTarget==null)return;
        try{source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;InvalidateVisual();
            Dispatcher.BeginInvoke(new Action(()=>{try{source.CompositionTarget.RenderMode=RenderMode.Default;InvalidateVisual();}catch(Exception fault){Faults.Note("graphics refresh",fault);}}),DispatcherPriority.ApplicationIdle);}
        catch(Exception ex){SetStatus("Display refresh: "+ex.Message);}
    }
}
