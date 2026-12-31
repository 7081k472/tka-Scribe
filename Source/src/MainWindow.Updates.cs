using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace TkaScribe;

// 0.15.0.2 (user request 2026-12-12): "Check for updates" beside the version. It turns into "Update vX available" when GitHub has a newer
// release; a click shows what is new and installs it (UpdateWindow, Updates). The automatic check runs once a day, 15 s after the start.
partial class MainWindow
{
    Button updateButton=null!;TextBlock updateText=null!;UpdateInfo? update;bool checkingUpdate;
    internal Button UpdateButton=>updateButton;internal string StatusText=>Localization.Original(status.Text);internal UpdateInfo? AvailableUpdate=>update;
    // Tests replace the check; null means: ask GitHub.
    internal Func<CancellationToken,Task<UpdateInfo?>>? UpdateSource;
    internal Action<UpdateWindow>? UpdateWindowShown; // tests: receive the window instead of showing it modally

    FrameworkElement BuildVersionRow(Button versionLink){
        updateText=new TextBlock{Text="Check for updates",FontSize=12,FontWeight=FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
        updateButton=new Button{Name="UpdateCheck",Content=updateText,BorderThickness=new Thickness(0),Padding=new Thickness(8,0,8,0),Height=24,MinHeight=0,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.Hand,ToolTip="Ask GitHub whether a newer version of tka-Scribe is available"};
        updateButton.SetResourceReference(StyleProperty,"IconButton");System.Windows.Automation.AutomationProperties.SetName(updateButton,"Check for updates");
        updateText.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=updateButton});
        updateButton.Click+=async(_,_)=>{if(update!=null)ShowUpdate();else await CheckForUpdates(true);};
        var row=new StackPanel{Name="VersionRow",Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};
        row.Children.Add(updateButton);row.Children.Add(versionLink);
        return row;
    }

    void ShowUpdateState(string text,string tip,bool available){
        updateText.Text=text;updateButton.ToolTip=tip;
        if(available){AppTheme.Bind(updateButton,ForegroundProperty,"AccentLabel");AppTheme.Bind(updateButton,BackgroundProperty,"Selection");}
        else{updateButton.ClearValue(ForegroundProperty);updateButton.ClearValue(BackgroundProperty);}
        updateButton.Tag=available;
    }

    internal async Task CheckForUpdates(bool manual){
        if(checkingUpdate)return;
        string repository=Updates.Repository(settings);
        if(UpdateSource==null&&repository.Length==0){if(manual)SetStatus("Updates are not set up yet: this build has no update source (GitHub repository)");return;}
        checkingUpdate=true;if(manual)ShowUpdateState("Checking …","Asking GitHub for the latest release",false);
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var found=UpdateSource!=null?await UpdateSource(timeout.Token):await Updates.Latest(repository,timeout.Token);
            settings.LastUpdateCheck=DateTimeOffset.Now;if(!previewWindow)settings.Save();
            update=found;
            if(found!=null){ShowUpdateState($"Update v{found.Version} available","A new version is available · click to see what is new and install it",true);if(!manual)SetStatus($"tka-Scribe v{found.Version} is available · click the update beside the version");}
            else{ShowUpdateState("Check for updates","Ask GitHub whether a newer version of tka-Scribe is available",false);if(manual)SetStatus($"tka-Scribe is up to date (v{BuildInfo.Version})");}
        }catch(Exception fault) when(fault is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException){
            if(update is {} known)ShowUpdateState($"Update v{known.Version} available","A new version is available · click to see what is new and install it",true);else ShowUpdateState("Check for updates","Ask GitHub whether a newer version of tka-Scribe is available",false);
            if(manual)SetStatus("The update check did not work · "+(fault is TaskCanceledException?"no answer from GitHub":fault.Message));Faults.Note("update check",fault);
        }finally{checkingUpdate=false;}
    }

    void ShowUpdate(){
        if(update is not {} info)return;
        var window=new UpdateWindow(AppTheme.Mode(this),info,()=>RecordingActive,staged=>{Updates.StartInstall(staged);RequestQuit();}){Owner=this};
        WindowPlacement.PlaceNear(window,this,updateButton);
        if(UpdateWindowShown!=null){UpdateWindowShown(window);return;}
        window.ShowDialog();
    }
    // Once a day, 15 s after the start, unless switched off (Settings › General) or no update source is set.
    // 0.15.0.3: the GitHub package has no models; the first start offers to download the included ones.
    internal void OfferModelSetup(){
        var missing=ModelSetupWindow.Missing(settings);if(missing.Length==0)return;
        var window=new ModelSetupWindow(AppTheme.Mode(this),missing,settings,RefreshOutputMode){Owner=this};
        if(ModelSetupShown!=null){ModelSetupShown(window);return;}
        window.Show();
    }
    internal Action<ModelSetupWindow>? ModelSetupShown;
    void StartUpdateChecks(){
        ContentRendered+=(_,_)=>{try{OfferModelSetup();}catch(Exception fault){Faults.Note("model setup",fault);}};
        Updates.CleanUpLater();
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
        timer.Tick+=async(_,_)=>{timer.Interval=TimeSpan.FromHours(1);
            if(!settings.CheckForUpdates||update!=null)return;
            if(settings.LastUpdateCheck is {} last&&DateTimeOffset.Now-last<TimeSpan.FromHours(20))return;
            await CheckForUpdates(false);};
        timer.Start();Closed+=(_,_)=>timer.Stop();
    }
}
