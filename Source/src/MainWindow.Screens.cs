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
// 0.15.1.3 (user request 2026-12-14): smaller and quieter symbols close together, each with its display number inside; while the
// pointer rests on a symbol, the number of that display stays in its middle (left out of screen captures). 0.15.1.4 (user report
// 2026-12-14): the 0.15.1.3 frame around the whole display landed partly on other displays with mixed scaling; the number alone is enough.
internal sealed partial class MainWindow
{
    internal const int MaxScreens=4;
    readonly StackPanel screenPicker=new(){Name="ScreenCapture",Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)};
    internal const double ScreenButtonSize=26,ScreenSymbolSize=18;
    ScreenNumberWindow? screenHover;
    internal Action<int>? ScreenHoverShown;
    readonly List<Button> screenButtons=new();
    internal IReadOnlyList<Button> ScreenButtons=>screenButtons;
    internal bool ScreensOn=>settings.Screenshots.Enabled;
    internal Action<int>? ScreenNumberShown;
    void BuildScreenPicker(){
        screenPicker.Children.Clear();screenButtons.Clear();
        int count=Math.Clamp(ScreenRecorder.PhysicalDisplays().Count,1,MaxScreens);
        for(int n=1;n<=count;n++){
            int number=n;var button=IconButton("",$"Screen {n} · click to record images of this display (interval and quality in Settings)");
            button.Name="Screen"+n;button.Width=button.Height=ScreenButtonSize;button.Padding=new Thickness(3);button.Margin=new Thickness(0);button.Cursor=System.Windows.Input.Cursors.Hand;
            if(button.Content is Viewbox{Child:Canvas canvas} symbol){
                symbol.Width=symbol.Height=ScreenSymbolSize;symbol.Margin=new Thickness(0);
                // the number sits in the screen area of the symbol (x 4–20, y 5–15.6 of the 24 x 24 view box)
                var digit=new TextBlock{Name="ScreenDigit",Text=n.ToString(),FontSize=12,FontWeight=FontWeights.SemiBold,FontFamily=AppTheme.UiFont,Width=16,Height=10.6,TextAlignment=TextAlignment.Center,LineHeight=10.6,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
                Localization.Keep(digit);Canvas.SetLeft(digit,4);Canvas.SetTop(digit,5);canvas.Children.Add(digit);
            }
            button.MouseEnter+=(_,_)=>ShowScreenHover(number);button.MouseLeave+=(_,_)=>HideScreenHover();
            button.Click+=(_,_)=>ToggleScreen(number);screenButtons.Add(button);screenPicker.Children.Add(button);
        }
        TintScreens();
    }
    void TintScreens(){
        var chosen=settings.Screenshots.Screens??[];
        for(int i=0;i<screenButtons.Count;i++){
            var button=screenButtons[i];bool on=chosen.Contains(i+1);
            if(button.Content is FrameworkElement symbol)Iconography.Fill(symbol,on);
            if(on){AppTheme.Bind(button,BackgroundProperty,"Selection");AppTheme.Bind(button,ForegroundProperty,"AccentLabel");button.Opacity=1;}
            else{button.ClearValue(BackgroundProperty);AppTheme.Bind(button,ForegroundProperty,"Muted");button.Opacity=.8;}
            // the digit: in the symbol's colour on the outline, cut out of the filled screen when the display is recorded
            if(ScreenDigit(button) is {} digit){if(on)AppTheme.Bind(digit,TextBlock.ForegroundProperty,"Selection");else digit.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=button});}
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
    internal static TextBlock? ScreenDigit(Button button)=>button.Content is Viewbox{Child:Canvas canvas}?canvas.Children.OfType<TextBlock>().FirstOrDefault():null;
    // While the pointer rests on a symbol: the number in the middle of that display, until the pointer leaves.
    void ShowScreenHover(int number){
        HideScreenHover();ScreenHoverShown?.Invoke(number);if(ScreenHoverShown!=null||Opacity==0)return;
        try{screenHover=ScreenNumberWindow.Show(this,number,hold:true);}catch(Exception ex){Faults.Note("screen number",ex);}
    }
    void HideScreenHover(){var w=screenHover;screenHover=null;try{w?.Close();}catch(InvalidOperationException){}}
    void ShowScreenNumber(int number){
        ScreenNumberShown?.Invoke(number);if(ScreenNumberShown!=null||Opacity==0)return; // tests and previews show nothing on the displays
        if(screenHover!=null)return; // the number is shown already while the pointer rests on its symbol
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
        var badge=new Border{Name="ScreenNumber",CornerRadius=new CornerRadius(16),Background=(Brush)owner.FindResource("Accent"),Padding=new Thickness(24),Child=new Viewbox{Child=text}};
        Content=badge;
        SourceInitialized+=(_,_)=>Place();Loaded+=(_,_)=>Place();
    }
    internal static ScreenNumberWindow? Show(Window owner,int number,bool hold=false){
        var displays=ScreenRecorder.PhysicalDisplays();if(number<1||number>displays.Count)return null;
        var window=new ScreenNumberWindow(owner,number,displays[number-1]);window.Show();
        if(hold)return window; // closed by the caller when the pointer leaves the symbol
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.5)};timer.Tick+=(_,_)=>{timer.Stop();window.Close();};timer.Start();return window;
    }
    internal (int Left,int Top,int Right,int Bottom) PhysicalBounds{get{Rect r=default;ScreenRecorder.InPhysicalPixels(()=>GetWindowRect(new WindowInteropHelper(this).Handle,out r));return (r.Left,r.Top,r.Right,r.Bottom);}}
    void Place(){
        IntPtr hwnd=new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x20|0x80|0x08000000); // transparent to clicks, tool window, no activation
        try{SetWindowDisplayAffinity(hwnd,0x11);}catch(EntryPointNotFoundException){} // WDA_EXCLUDEFROMCAPTURE
        // Physical pixels: move onto the display first (the window takes that display's scale), then centre it with its real size. 0.15.2.2 (user
        // report 2026-12-23): the program thinks in the scale of the main display, so on displays with another scale its coordinates are not the
        // physical ones of PhysicalDisplays, and the number stood beside the middle there. Measured and moved in physical pixels now.
        ScreenRecorder.InPhysicalPixels(()=>{for(int pass=0;pass<2;pass++){
            GetWindowRect(hwnd,out var r);int w=r.Right-r.Left,h=r.Bottom-r.Top;
            SetWindowPos(hwnd,new IntPtr(-1),display.Left+(display.Width-w)/2,display.Top+(display.Height-h)/2,0,0,0x0001|0x0010);
        }});
    }
}
