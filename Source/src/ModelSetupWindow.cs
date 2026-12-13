using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// 0.15.0.3 (user decision 2026-12-12): the GitHub download carries only the program (GitHub allows at most 2 GB per file), so the
// included models may be missing on the first start. This window lists them and downloads them with the pinned model store
// (resume, SHA-256 check). "Later" keeps the app usable; the models can also be downloaded in Settings › Models.
internal sealed class ModelSetupWindow : Window
{
    readonly ModelPackage[] missing;readonly Button download,later;readonly ProgressBar bar;readonly TextBlock state;
    internal Button DownloadButton=>download;internal string StateText=>state.Text;
    internal static ModelPackage[] Missing()=>ModelStore.All.Where(p=>p.Bundled&&!ModelStore.Installed(p.Id)).ToArray();

    internal ModelSetupWindow(string theme,ModelPackage[] packages){
        missing=packages;
        Title="Models · tka-Scribe";Width=Math.Min(560,SystemParameters.WorkArea.Width*.9);SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new StackPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        root.Children.Add(new TextBlock{Text="Download the models",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        long total=packages.Sum(p=>p.Bytes);
        root.Children.Add(new TextBlock{Text=$"tka-Scribe runs speech recognition, summaries and translation on this PC. The models it needs are not here yet ({ModelStore.Size(total)}). They come from Hugging Face and are checked by SHA-256; nothing else is sent.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var list=new StackPanel{Margin=new Thickness(0,0,0,12)};
        foreach(var p in packages){var line=new TextBlock{Text=$"· {p.Title.Split(" · ")[0]} · {ModelStore.Size(p.Bytes)}",Margin=new Thickness(0,2,0,2)};list.Children.Add(line);}
        root.Children.Add(list);
        bar=new ProgressBar{Height=6,Minimum=0,Maximum=1,Visibility=Visibility.Collapsed};AppTheme.Bind(bar,ForegroundProperty,"Accent");AppTheme.Bind(bar,BackgroundProperty,"Field");root.Children.Add(bar);
        state=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0),Text="You can also do this later in Settings › Models."};AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");root.Children.Add(state);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        later=new Button{Content="Later",IsCancel=true,Margin=new Thickness(0,0,8,0)};later.Click+=(_,_)=>Close();
        download=new Button{Name="DownloadModels",Content="Download now",IsDefault=true};download.SetResourceReference(StyleProperty,"PrimaryButton");download.Click+=(_,_)=>Start();
        buttons.Children.Add(later);buttons.Children.Add(download);root.Children.Add(buttons);
        ModelStore.Changed+=Update;Closed+=(_,_)=>ModelStore.Changed-=Update;
    }
    // Downloads continue in the background when the window is closed (the model store owns them).
    void Start(){download.IsEnabled=false;bar.Visibility=Visibility.Visible;later.Content="Hide";foreach(var p in missing)_=ModelStore.Download(p.Id);Update();}
    void Update(){Dispatcher.BeginInvoke(()=>{
        if(download.IsEnabled)return;
        long total=missing.Sum(p=>p.Bytes),done=0;string? error=null;
        foreach(var p in missing){if(ModelStore.Installed(p.Id)){done+=p.Bytes;continue;}var progress=ModelStore.Progress(p.Id);if(progress is {} x){if(x.Error is {} e&&!ModelStore.Downloading(p.Id))error=e;else done+=x.Done;}}
        bar.Value=total>0?(double)done/total:0;
        if(missing.All(p=>ModelStore.Installed(p.Id))){state.Text="All models are ready.";later.Content="Close";return;}
        if(error!=null&&!missing.Any(p=>ModelStore.Downloading(p.Id))){state.Text=error;download.IsEnabled=true;download.Content="Try again";return;}
        state.Text=$"Downloading … {ModelStore.Size(done)} of {ModelStore.Size(total)} · the app can be used meanwhile";
    });}
}
