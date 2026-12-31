using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
namespace TkaScribe;

// Design spec 1.9.0, chapter 3: the text size of Windows (Settings › Accessibility › Text size, 100–225 %). WPF does not follow it, so every
// window scales its whole content with it; the start and minimum sizes grow with it, at most to the work area. At 100 % nothing is changed.
internal static class TextSize
{
    internal static double? Forced; // previews and tests
    internal static double Scale=>Math.Clamp(Forced??Read(),1,2.25);
    static double Read(){
        try{return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility","TextScaleFactor",100) is int percent?percent/100.0:1;}
        catch(Exception ex) when(ex is System.Security.SecurityException or IOException or UnauthorizedAccessException){return 1;}
    }
    sealed class State{internal double Applied=1;}
    static readonly ConditionalWeakTable<Window,State> windows=new();
    // The scale a window is shown at now (its own measures times this give the size of the window).
    internal static double Of(Window window)=>windows.TryGetValue(window,out var state)?state.Applied:1;
    // Called for every window by AppTheme.Apply.
    internal static void Attach(Window window){
        if(!window.Resources.Contains("TextScale"))window.Resources["TextScale"]=Transform.Identity;
        if(windows.TryGetValue(window,out _)){Refresh(window);return;}
        windows.Add(window,new());window.SourceInitialized+=(_,_)=>Refresh(window);
    }
    internal static void Refresh(Window window){
        if(!windows.TryGetValue(window,out var state)||window.Content is not FrameworkElement content)return;
        double scale=Scale,change=scale/state.Applied;if(Math.Abs(change-1)<.001)return;state.Applied=scale;
        var transform=new ScaleTransform(scale,scale);transform.Freeze();window.Resources["TextScale"]=transform;content.LayoutTransform=transform;
        var area=SystemParameters.WorkArea;static bool Set(double value)=>double.IsFinite(value)&&value>0;
        if(Set(window.MinWidth))window.MinWidth=Math.Min(window.MinWidth*change,area.Width);
        if(Set(window.MinHeight))window.MinHeight=Math.Min(window.MinHeight*change,area.Height);
        if(window.WindowState!=WindowState.Normal)return;
        if(window.SizeToContent is SizeToContent.Manual or SizeToContent.Height&&Set(window.Width))window.Width=Math.Min(window.Width*change,area.Width);
        if(window.SizeToContent is SizeToContent.Manual or SizeToContent.Width&&Set(window.Height))window.Height=Math.Min(window.Height*change,area.Height);
    }
    // The setting was changed in Windows while the program runs.
    internal static void RefreshAll(){if(Application.Current is {} app)foreach(Window window in app.Windows)Refresh(window);}
}
