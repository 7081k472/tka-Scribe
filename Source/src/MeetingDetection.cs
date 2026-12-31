using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
namespace TkaScribe;
// 0.12.8.9 (user choice 2026-12-06, O3): when a call app starts using a microphone, a small notice offers to start a recording; when the call ends
// while a recording runs, it offers to stop it. Nothing starts or stops by itself. Windows lists the programs that capture from each microphone
// (audio sessions); only their process names are read, every PollSeconds, nothing is recorded for it. Calls in a web browser are not detected
// (a browser uses the microphone for many other things too).
// NoTranscript and Notice use the same small window for a running recording (MainWindow.Safety).
internal enum MeetingCue{None,OfferStart,OfferStop,Ended,NoTranscript,Notice}
// The pure part: what to offer for the call app seen now (null = none) and whether a recording runs.
internal sealed class MeetingWatch
{
    internal static readonly TimeSpan StartAfter=TimeSpan.FromSeconds(3),EndAfter=TimeSpan.FromSeconds(20);
    string? app;DateTime first,last;bool offered,seenWhileRecording;
    // The call app of the current (or the call that has just ended).
    internal string? App {get;private set;}
    internal MeetingCue Feed(string? using_,bool recording,DateTime now){
        if(!recording)seenWhileRecording=false;
        if(using_!=null){
            if(app==null){app=using_;first=now;offered=false;}
            App=app;last=now;
            // A recording that already runs (or was started from the notice) is not offered again for this call.
            if(recording){seenWhileRecording=true;offered=true;return MeetingCue.None;}
            if(!offered&&now-first>=StartAfter){offered=true;return MeetingCue.OfferStart;}
            return MeetingCue.None;
        }
        // Short gaps (a device change, a moment without stream) do not end the call.
        if(app==null||now-last<EndAfter)return MeetingCue.None;
        App=app;app=null;bool stop=recording&&seenWhileRecording;seenWhileRecording=false;
        return stop?MeetingCue.OfferStop:MeetingCue.Ended;
    }
}
internal sealed class MeetingDetector : IDisposable
{
    internal const int PollSeconds=3;
    // Process name (without .exe) → name shown in the notice.
    internal static readonly Dictionary<string,string> Apps=new(StringComparer.OrdinalIgnoreCase){
        ["ms-teams"]="Microsoft Teams",["teams"]="Microsoft Teams",["zoom"]="Zoom",["ciscocollabhost"]="Webex",["webex"]="Webex",["atmgr"]="Webex",
        ["slack"]="Slack",["skype"]="Skype",["g2mcomm"]="GoTo Meeting",["gotomeeting"]="GoTo Meeting"};
    internal static string? MeetingApp(IEnumerable<string> processes){foreach(string p in processes)if(Apps.TryGetValue(p,out var name))return name;return null;}
    // Names of the other processes that capture from an active microphone right now.
    internal static List<string> CaptureProcesses(){
        var names=new List<string>();int own=Environment.ProcessId;
        using var devices=new MMDeviceEnumerator();
        foreach(var device in devices.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active)){
            try{
                var manager=device.AudioSessionManager;manager.RefreshSessions();var sessions=manager.Sessions;
                for(int i=0;i<sessions.Count;i++){
                    using var session=sessions[i];if(session.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)continue;
                    int pid=(int)session.GetProcessID;if(pid==0||pid==own)continue;
                    try{using var process=Process.GetProcessById(pid);names.Add(process.ProcessName);}catch(Exception){}
                }
            }catch(Exception fault){Faults.Note("call detection",fault);}
            finally{device.Dispose();}
        }
        return names;
    }
    readonly Timer timer;readonly Action<string?> report;readonly Func<IEnumerable<string>> probe;int busy;
    internal MeetingDetector(Action<string?> report,Func<IEnumerable<string>>? probe=null){this.report=report;this.probe=probe??CaptureProcesses;timer=new(_=>Poll(),null,TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(PollSeconds));}
    void Poll(){if(Interlocked.Exchange(ref busy,1)==1)return;try{report(MeetingApp(probe()));}catch(Exception fault){Faults.Note("call detection",fault);}finally{Volatile.Write(ref busy,0);}}
    public void Dispose()=>timer.Dispose();
}
// The notice: bottom right of the screen, on top, without taking the focus from the call; closes itself after CloseAfter.
internal static class MeetingPrompt
{
    internal static readonly TimeSpan CloseAfter=TimeSpan.FromSeconds(90);internal const double LogoSize=24;
    static Window? open;
    internal static Window? Current=>open;
    internal static MeetingCue Kind {get;private set;}
    internal static Window Show(MeetingCue kind,string mode,string title,string text,string primary,string? secondary,Action onPrimary,bool keepOpen=false){
        Close();Kind=kind;
        var window=new Window{Title=title,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,Width=360,ShowActivated=false,Topmost=true,ShowInTaskbar=false};
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(window,mode);
        var frame=new Border{BorderThickness=new Thickness(1),Padding=new Thickness(16,14,16,14)};AppTheme.Bind(frame,Border.BackgroundProperty,"Bg");AppTheme.Bind(frame,Border.BorderBrushProperty,"Line");window.Content=frame;
        var root=new StackPanel();frame.Child=root;
        // 0.14.0.0 (user request 2026-12-09): the app logo before the title, so it is clear which program asks.
        var head=new DockPanel{Margin=new Thickness(0,0,0,6)};var logo=new System.Windows.Controls.Image{Name="MeetingPromptLogo",Source=Iconography.Logo(),Width=LogoSize,Height=LogoSize,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(logo,Dock.Left);head.Children.Add(logo);
        var heading=new TextBlock{Text=title,FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(heading,TextBlock.ForegroundProperty,"Ink");head.Children.Add(Titles.Mark(heading));root.Children.Add(head);
        var body=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14,Margin=new Thickness(0,0,0,12)};AppTheme.Bind(body,TextBlock.ForegroundProperty,"Ink");root.Children.Add(body);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};root.Children.Add(buttons);
        if(secondary!=null){var later=new Button{Content=secondary,Margin=new Thickness(0,0,8,0),Name="MeetingPromptLater"};later.Click+=(_,_)=>Close();buttons.Children.Add(later);}
        var main=new Button{Content=primary,Name="MeetingPromptPrimary"};main.SetResourceReference(FrameworkElement.StyleProperty,"PrimaryButton");main.Click+=(_,_)=>{Close();onPrimary();};buttons.Children.Add(main);
        var timer=new DispatcherTimer{Interval=CloseAfter};timer.Tick+=(_,_)=>{timer.Stop();if(ReferenceEquals(open,window))Close();};
        window.Loaded+=(_,_)=>{var area=SystemParameters.WorkArea;window.Left=area.Right-window.ActualWidth-16;window.Top=area.Bottom-window.ActualHeight-16;if(!keepOpen)timer.Start();};
        window.Closed+=(_,_)=>{timer.Stop();if(ReferenceEquals(open,window))open=null;};
        window.Left=SystemParameters.WorkArea.Right-16-360*TextSize.Scale;window.Top=SystemParameters.WorkArea.Bottom-200;
        open=window;window.Show();return window;
    }
    internal static void Close(){var w=open;open=null;Kind=MeetingCue.None;try{w?.Close();}catch(Exception){}}
}
