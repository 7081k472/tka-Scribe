using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
namespace TkaScribe;
// Desktop integration: tray and taskbar commands, jump list, thumbnail buttons, recording dot and window placement.
internal sealed partial class MainWindow
{
    // Which of Start, Pause/resume and Stop can be used now (the tray menu greys out the others).
    internal bool ControlAvailable(int command){bool free=!ending&&!closing&&!fileJob;return command==8||free&&!DictationActive&&command switch{2=>pause.IsEnabled,3=>stop.IsEnabled,7=>true,_=>play.IsEnabled};}
    // The start commands of the tray menu and the taskbar list set the switches to what their name says: 4 transcription only, 5 plus screens, 6 plus screens and automatic summary.
    void ApplyStartMode(int command){
        bool screensOn=command!=4,summaryOn=command==6;
        if(ScreensOn!=screensOn)SetAllScreens(screensOn);
        if(settings.Summary.Enabled!=summaryOn){summaryPane.SetAuto(summaryOn);_=SetAutomaticSummary(summaryOn);}
        if(summaryOn&&IsVisible&&!drawerOpen)ToggleSummary(true);
    }
    bool askingTopic;
    internal async void RemoteControl(int command){
        if(command==8){OpenDictationHistory();return;}
        if(command==7){if(!ending&&!closing&&!fileJob)SetAllScreens(!ScreensOn);return;}
        if(command is 4 or 5 or 6){
            if(!play.IsEnabled||ending||closing||fileJob||askingTopic)return;
            // A new recording started from the tray or the taskbar list asks for its topic suffix first (the normal Start button does not).
            if(!paused&&engine==null){
                askingTopic=true;string? answer;try{answer=await TopicPromptWindow.Ask(topic.Text,AppTheme.Mode(this));}finally{askingTopic=false;}
                if(answer==null)return;topic.Text=answer;
                if(!play.IsEnabled||ending||closing||fileJob||capturing||engine!=null)return;
            }
            ApplyStartMode(command);play.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));return;
        }
        Button target=command switch{1=>play,2=>pause,3=>stop,_=>null!};
        if(target==null||!target.IsEnabled||ending||closing||fileJob)return;target.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    // Jump list tasks and the red recording dot on the taskbar button.
    void SetUpTaskbar(){
        try{
            string exe=Environment.ProcessPath??"";var list=new System.Windows.Shell.JumpList{ShowRecentCategory=false,ShowFrequentCategory=false};
            foreach(var (title,argument,note) in new[]{("Start recording","--control start-transcription","Start recording and transcription without screens and summary"),("Start recording with Screens","--control start-screens","Start with screen images of all displays"),("Start recording with Screens and Summary","--control start-summary","Start with screen images and automatic Meeting Summaries"),("Pause / resume","--control pause","Pause the running recording or resume it"),("Stop recording","--control stop","Stop the recording and finish the files")})
                list.JumpItems.Add(new System.Windows.Shell.JumpTask{Title=Localization.T(title),Arguments=argument,Description=Localization.T(note),ApplicationPath=exe,IconResourcePath=exe,IconResourceIndex=0,WorkingDirectory=System.IO.Path.GetDirectoryName(exe)});
            System.Windows.Shell.JumpList.SetJumpList(Application.Current,list);list.Apply();
        }catch(Exception fault){Faults.Note("taskbar jump list",fault);}
    }
    // The same three commands as thumbnail buttons (hover over the taskbar button). They must exist before the window is shown.
    void AddThumbButtons(){
        EnsureTaskbarInfo();
        try{
            var ink=SystemColors.ControlTextColor;System.Windows.Media.ImageSource Glyph(string path){var d=new GeometryDrawing(new SolidColorBrush(ink),null,Geometry.Parse(path));var image=new DrawingImage(new DrawingGroup{Children={new GeometryDrawing(Brushes.Transparent,null,new RectangleGeometry(new Rect(0,0,24,24))),d}});image.Freeze();return image;}
            foreach(var (tip,path,command) in new[]{("Start recording","M 7 4 L 20 12 L 7 20 Z",1),("Pause / resume","M 6 4 L 10 4 L 10 20 L 6 20 Z M 14 4 L 18 4 L 18 20 L 14 20 Z",2),("Stop recording","M 5 5 L 19 5 L 19 19 L 5 19 Z",3)}){var thumb=new System.Windows.Shell.ThumbButtonInfo{Description=Localization.T(tip),ImageSource=Glyph(path),DismissWhenClicked=false};int id=command;thumb.Click+=(_,_)=>RemoteControl(id);TaskbarItemInfo!.ThumbButtonInfos.Add(thumb);}
        }catch(Exception fault){Faults.Note("taskbar buttons",fault);}
    }
    // After a change of the program language: the taskbar list and the tips of the three buttons.
    void TranslateTaskbar(){SetUpTaskbar();string[] tips=["Start recording","Pause / resume","Stop recording"];if(TaskbarItemInfo is {} info)for(int i=0;i<Math.Min(tips.Length,info.ThumbButtonInfos.Count);i++)info.ThumbButtonInfos[i].Description=Localization.T(tips[i]);}
    void EnsureTaskbarInfo(){TaskbarItemInfo??=new System.Windows.Shell.TaskbarItemInfo();}
    static System.Windows.Media.Imaging.BitmapSource SchemeIcon()=>System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri("pack://application:,,,/assets/"+(AppTheme.Scheme=="classic"?"tka-Scribe-classic.ico":"tka-Scribe.ico")),System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames.OrderByDescending(f=>f.PixelWidth).First();
    // The programme icon with a dot in the accent colour at its lower right corner: shown on the taskbar button while a recording runs.
    System.Windows.Media.Imaging.BitmapSource RecordingIcon()=>WithDot(SchemeIcon());
    // 0.12.9.18 (user request 2026-12-08): the dictation icon (colours swapped) gets the same orange dot, like a running transcription.
    internal System.Windows.Media.Imaging.BitmapSource WithDot(System.Windows.Media.Imaging.BitmapSource icon){
        double size=Math.Max(32,icon.PixelWidth);var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){dc.DrawImage(icon,new Rect(0,0,size,size));dc.DrawEllipse(new SolidColorBrush(((SolidColorBrush)FindResource("Signal")).Color),new Pen(Brushes.White,size*.05),new Point(size*.76,size*.76),size*.2,size*.2);}
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)size,(int)size,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
    bool overlayShown;
    // A small dot in the accent colour of the app marks a running recording; no dot while paused or idle.
    void UpdateTaskbarOverlay(){
        bool recording=capturing;if(recording==overlayShown||TaskbarItemInfo==null)return;overlayShown=recording;
        try{var orange=((SolidColorBrush)FindResource("Signal")).Color;tray?.Recording(recording,System.Drawing.Color.FromArgb(orange.R,orange.G,orange.B));}catch(Exception fault){Faults.Note("tray icon",fault);}
        try{Icon=recording?RecordingIcon():SchemeIcon();}catch(Exception fault){Faults.Note("program icon",fault);}TaskbarItemInfo.Description=recording?"tka-Scribe · recording":"";
    }
    // The window opens where it was closed (when that monitor is still there). The place is tracked while the window is in its normal state.
    SavedWindow? lastNormal;bool placementRestored,rememberPlacement;
    void TrackPlacement(){if(!rememberPlacement||WindowState!=WindowState.Normal||drawerAnimating||translationAnimating||!IsLoaded||!IsVisible)return;var now=WindowPlacement.Current(new System.Windows.Interop.WindowInteropHelper(this).Handle);if(now!=null)lastNormal=now;}
    void SavePlacement(){
        if(!rememberPlacement)return;
        try{
            var normal=lastNormal??WindowPlacement.Current(new System.Windows.Interop.WindowInteropHelper(this).Handle);if(normal==null)return;
            int summaryPixels=(int)Math.Round(((drawerOpen?drawerGrowth:0)+(translationOpen?translationGrowth:0))*VisualTreeHelper.GetDpi(this).DpiScaleX);var saved=WindowPlacement.WithoutSummary(normal,summaryPixels);saved.Maximized=WindowState==WindowState.Maximized;
            settings.Window=saved;settings.Save();
        }catch(Exception fault){Faults.Note("window position",fault);}
    }
}
