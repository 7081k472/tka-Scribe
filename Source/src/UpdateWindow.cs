using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// 0.15.0.2: what is new in an update, and "Download and install". Download progress and errors show in the window; the install itself
// runs after the app has quit (Updates.StartInstall).
internal sealed class UpdateWindow : Window
{
    readonly UpdateInfo info;readonly Func<bool> busy;readonly Action<string> install;
    readonly Button installButton,later;readonly ProgressBar bar;readonly TextBlock state;
    CancellationTokenSource? running;
    internal Button InstallButton=>installButton;internal string StateText=>state.Text;

    internal UpdateWindow(string theme,UpdateInfo info,Func<bool> recordingActive,Action<string> startInstall){
        this.info=info;busy=recordingActive;install=startInstall;
        Title="Update · tka-Scribe";Width=Math.Min(560,SystemParameters.WorkArea.Width*.9);MaxHeight=Math.Min(560,SystemParameters.WorkArea.Height*.9);SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        var heading=new TextBlock{Text="Update available",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var summary=new TextBlock{Text=$"tka-Scribe v{info.Version} is available (this is v{BuildInfo.Version}). Download {Size(info.Bytes)}; settings, glossary, recordings, voice profiles and models stay as they are.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(summary,Dock.Top);root.Children.Add(summary);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);
        later=new Button{Content="Later",IsCancel=true,Margin=new Thickness(0,0,8,0)};later.Click+=(_,_)=>{running?.Cancel();Close();};
        installButton=new Button{Name="InstallUpdate",Content="Download and install",IsDefault=true};installButton.SetResourceReference(StyleProperty,"PrimaryButton");installButton.Click+=async(_,_)=>await DownloadAndInstall();
        buttons.Children.Add(later);buttons.Children.Add(installButton);root.Children.Add(buttons);
        var progressPanel=new StackPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(progressPanel,Dock.Bottom);
        bar=new ProgressBar{Height=6,Minimum=0,Maximum=1,Visibility=Visibility.Collapsed};AppTheme.Bind(bar,ForegroundProperty,"Accent");AppTheme.Bind(bar,BackgroundProperty,"Field");
        state=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)};AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");
        progressPanel.Children.Add(bar);progressPanel.Children.Add(state);root.Children.Add(progressPanel);
        var notes=new RichTextBox{Document=ChangelogWindow.Format(info.Notes.Length>0?info.Notes:"(no release notes)"),IsReadOnly=true,BorderThickness=new Thickness(0),Background=System.Windows.Media.Brushes.Transparent,Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Localization.Keep(notes); // release notes are shown as published
        var card=new Border{Child=notes,Padding=new Thickness(16),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        Closed+=(_,_)=>running?.Cancel();
        Refresh();
    }
    static string Size(long bytes)=>bytes>=1<<30?$"{bytes/(double)(1<<30):0.0} GB":$"{Math.Max(1,bytes/(1<<20))} MB";
    // During a recording nothing is installed: the app would have to quit.
    internal void Refresh(){if(running!=null)return;bool recording=busy();installButton.IsEnabled=!recording;state.Text=recording?"Stop the recording first; installing closes tka-Scribe for a moment.":"";}

    async Task DownloadAndInstall(){
        if(running!=null||busy()){Refresh();return;}
        running=new();installButton.IsEnabled=false;bar.Visibility=Visibility.Visible;state.Text="Downloading …";
        try{
            string staged=await Updates.Prepare(info,(done,total)=>Dispatcher.BeginInvoke(()=>{bar.Value=total>0?(double)done/total:0;state.Text=$"Downloading … {Size(done)} of {Size(total)}";}),running.Token);
            if(busy()){state.Text="A recording started; the update is ready and installs after you click again.";running=null;installButton.IsEnabled=true;return;}
            state.Text="Installing: tka-Scribe closes, updates and starts again.";install(staged);
        }catch(OperationCanceledException){running=null;bar.Visibility=Visibility.Collapsed;state.Text="Download cancelled.";installButton.IsEnabled=true;}
        catch(Exception fault) when(fault is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException){
            running=null;bar.Visibility=Visibility.Collapsed;state.Text="The update could not be prepared: "+fault.Message;installButton.IsEnabled=true;Faults.Note("update",fault);
        }
    }
}
