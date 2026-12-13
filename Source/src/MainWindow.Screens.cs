using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// 0.15.0.1 (user request 2026-12-12): instead of the "Screens" switch the control row shows one monitor symbol per connected display
// (at most four). All are grey by default; a click turns a display on (accent colour, filled symbol) and its number appears on that
// display for a moment, so it is clear which screen is recorded. Any combination of displays can be recorded.
internal sealed partial class MainWindow
{
    internal const int MaxScreens=4;
    readonly StackPanel screenPicker=new(){Name="ScreenCapture",Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0)};
    readonly List<Button> screenButtons=new();
    internal IReadOnlyList<Button> ScreenButtons=>screenButtons;
    internal bool ScreensOn=>settings.Screenshots.Enabled;
    internal Action<int>? ScreenNumberShown;
    void BuildScreenPicker(){
        screenPicker.Children.Clear();screenButtons.Clear();
        int count=Math.Clamp(ScreenRecorder.PhysicalDisplays().Count,1,MaxScreens);
        for(int n=1;n<=count;n++){
            int number=n;var button=IconButton("",$"Screen {n} · click to record images of this display (interval and quality in Settings)");
            button.Name="Screen"+n;button.Margin=new Thickness(0,0,n==count?0:2,0);button.Cursor=System.Windows.Input.Cursors.Hand;
            button.Click+=(_,_)=>ToggleScreen(number);screenButtons.Add(button);screenPicker.Children.Add(button);
        }
        TintScreens();
    }
    void TintScreens(){
        var chosen=settings.Screenshots.Screens??[];
        for(int i=0;i<screenButtons.Count;i++){
            var button=screenButtons[i];bool on=chosen.Contains(i+1);
            if(button.Content is FrameworkElement symbol)Iconography.Fill(symbol,on);
            if(on){AppTheme.Bind(button,BackgroundProperty,"Selection");AppTheme.Bind(button,ForegroundProperty,"AccentLabel");}
            else{button.ClearValue(BackgroundProperty);AppTheme.Bind(button,ForegroundProperty,"Muted");}
            button.Tag=on;System.Windows.Automation.AutomationProperties.SetName(button,$"Screen {i+1} · {(on?"recorded":"not recorded")}");
        }
    }
    internal void ToggleScreen(int number){
        var chosen=(settings.Screenshots.Screens??[]).ToList();bool add=!chosen.Remove(number);if(add)chosen.Add(number);
        SetScreens(chosen);if(add)ShowScreenNumber(number);
    }
    // Tray menu, taskbar list and start commands: all displays on or off.
    internal void SetAllScreens(bool on){
        SetScreens(on?Enumerable.Range(1,screenButtons.Count).ToList():[]);
        if(on)foreach(int n in Enumerable.Range(1,screenButtons.Count))ShowScreenNumber(n);
    }
    void SetScreens(List<int> chosen){
        // a new list each time: the capture thread reads the current list without a lock
        settings.Screenshots.Screens=chosen.Distinct().Order().ToList();settings.Screenshots.Enabled=settings.Screenshots.Screens.Count>0;TintScreens();
        try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);return;}
        var list=settings.Screenshots.Screens;
        SetStatus(list.Count==0?"Screen images off":(list.Count==1?"Screen ":"Screens ")+string.Join(", ",list)+" · an image every "+ScreenshotOptions.IntervalLabel(settings.Screenshots.IntervalSeconds)+(capturing&&files?.Folder.Length==0?" · starts with the next recording":""));
        UpdateExtrasNote();
    }
    void ShowScreenNumber(int number){
        ScreenNumberShown?.Invoke(number);if(ScreenNumberShown!=null||Opacity==0)return; // tests and previews show nothing on the displays
        try{ScreenNumberWindow.Show(this,number);}catch(Exception ex){Faults.Note("screen number",ex);}
    }
}

// The display number shown in the middle of that display for 1.5 seconds. It takes no clicks and no focus and is left out of screen captures.
internal sealed class ScreenNumberWindow : Window
{
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [StructLayout(LayoutKind.Sequential)] struct Rect{public int Left,Top,Right,Bottom;}
    readonly (int Left,int Top,int Width,int Height) display;
    ScreenNumberWindow(Window owner,int number,(int,int,int,int) display){
        this.display=display;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;IsHitTestVisible=false;ResizeMode=ResizeMode.NoResize;
        Width=Height=160;Left=-32000;Top=-32000;WindowStartupLocation=WindowStartupLocation.Manual;
        var text=new TextBlock{Text=number.ToString(),FontSize=20,FontWeight=FontWeights.SemiBold,FontFamily=AppTheme.UiFont,Foreground=(Brush)owner.FindResource("OnAccent")};
        Content=new Border{Name="ScreenNumber",CornerRadius=new CornerRadius(16),Background=(Brush)owner.FindResource("Accent"),Padding=new Thickness(24),Child=new Viewbox{Child=text}};
        SourceInitialized+=(_,_)=>Place();
    }
    internal static ScreenNumberWindow? Show(Window owner,int number){
        var displays=ScreenRecorder.PhysicalDisplays();if(number<1||number>displays.Count)return null;
        var window=new ScreenNumberWindow(owner,number,displays[number-1]);window.Show();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.5)};timer.Tick+=(_,_)=>{timer.Stop();window.Close();};timer.Start();return window;
    }
    internal (int Left,int Top,int Right,int Bottom) PhysicalBounds{get{GetWindowRect(new WindowInteropHelper(this).Handle,out var r);return (r.Left,r.Top,r.Right,r.Bottom);}}
    void Place(){
        IntPtr hwnd=new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x20|0x80|0x08000000); // transparent to clicks, tool window, no activation
        try{SetWindowDisplayAffinity(hwnd,0x11);}catch(EntryPointNotFoundException){} // WDA_EXCLUDEFROMCAPTURE
        // Physical pixels: move onto the display first (the window takes that display's scale), then centre it with its real size.
        for(int pass=0;pass<2;pass++){
            GetWindowRect(hwnd,out var r);int w=r.Right-r.Left,h=r.Bottom-r.Top;
            SetWindowPos(hwnd,new IntPtr(-1),display.Left+(display.Width-w)/2,display.Top+(display.Height-h)/2,0,0,0x0001|0x0010);
        }
    }
}
