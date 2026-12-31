using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// 0.15.0.3 (user decision 2026-12-12): the GitHub download carries only the program (GitHub allows at most 2 GB per file), so the
// included models may be missing on the first start. This window lists them and downloads them with the pinned model store
// (resume, SHA-256 check). "Later" keeps the app usable; the models can also be downloaded in Settings › Models.
// 0.15.5.2 (user request 2026-12-31): for the transcription either Parakeet Ultra or the much smaller TinyASR is chosen here.
internal sealed class ModelSetupWindow : Window
{
    const string Large="parakeet-ultra";
    readonly ModelPackage[] packages;ModelPackage[] missing;readonly Button download,later;readonly ProgressBar bar;readonly TextBlock state,intro;
    readonly AppSettings? settings;readonly Action? changed;readonly Dictionary<string,Button> choices=new();bool started;
    internal Button DownloadButton=>download;internal string StateText=>state.Text;internal IReadOnlyDictionary<string,Button> Choices=>choices;
    internal string Transcription {get;private set;}=Large;internal IReadOnlyList<string> Wanted=>missing.Select(p=>p.Id).ToArray();
    // With TinyASR chosen for the transcription Parakeet Ultra is not needed and is not asked for again.
    internal static ModelPackage[] Missing(AppSettings? settings=null)=>ModelStore.All.Where(p=>p.Bundled&&!ModelStore.Installed(p.Id)&&!(p.Id==Large&&settings?.Recognition.SelectedModel==TinyAsr.Id)).ToArray();

    internal ModelSetupWindow(string theme,ModelPackage[] packages,AppSettings? settings=null,Action? changed=null){
        this.packages=missing=packages;this.settings=settings;this.changed=changed;
        Title="Models · tka-Scribe";Width=Math.Min(560,SystemParameters.WorkArea.Width*.9);SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new StackPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        root.Children.Add(new TextBlock{Text="Download the Models",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        intro=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};root.Children.Add(intro);
        if(packages.Any(p=>p.Id==Large)&&settings!=null){
            root.Children.Add(AppTheme.Section(new TextBlock{Text="Transcription model",Margin=new Thickness(0,0,0,6)}));
            Choice(root,Large,ModelStore.Size(ModelStore.Get(Large).Bytes),"25 languages · best recognition · the default");
            Choice(root,TinyAsr.Id,"≈ "+ModelStore.Size(TinyAsr.FilesFor(TinyAsr.DefaultLanguages).Sum(f=>f.Bytes)),"74 languages · very small and fast · you choose the languages");
        }
        var others=packages.Where(p=>p.Id!=Large||choices.Count==0).ToArray();
        if(others.Length>0){
            if(choices.Count>0)root.Children.Add(AppTheme.Section(new TextBlock{Text="Also needed",Margin=new Thickness(0,10,0,4)}));
            var list=new StackPanel{Margin=new Thickness(0,0,0,12)};
            foreach(var p in others)list.Children.Add(new TextBlock{Text=$"· {p.Title.Split(" · ")[0]} · {ModelStore.Size(p.Bytes)}",Margin=new Thickness(0,2,0,2)});
            root.Children.Add(list);
        }
        bar=new ProgressBar{Height=6,Minimum=0,Maximum=1,Visibility=Visibility.Collapsed};AppTheme.Bind(bar,ForegroundProperty,"Accent");AppTheme.Bind(bar,BackgroundProperty,"Control");root.Children.Add(bar);
        state=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0),Text="You can also do this later in Settings › Models."};AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");root.Children.Add(state);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        later=new Button{Content="Later",IsCancel=true,Margin=new Thickness(0,0,8,0)};later.Click+=(_,_)=>Close();
        download=new Button{Name="DownloadModels",Content="Download now",IsDefault=true};download.SetResourceReference(StyleProperty,"PrimaryButton");download.Click+=(_,_)=>Start();
        buttons.Children.Add(later);buttons.Children.Add(download);root.Children.Add(buttons);
        Choose(Large);ModelStore.Changed+=Update;Closed+=(_,_)=>ModelStore.Changed-=Update;
    }
    // One of the two recommended transcription models as a card; the chosen one is tinted.
    void Choice(Panel root,string id,string size,string facts){
        string name=ModelCatalog.Get(id).ShortName;var text=new StackPanel();text.Children.Add(new TextBlock{Text=name+" · "+size,FontWeight=FontWeights.SemiBold});
        var line=new TextBlock{Text=facts,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};AppTheme.Bind(line,TextBlock.ForegroundProperty,"Muted");text.Children.Add(line);
        var card=new Button{Name="Setup_"+id.Replace('-','_'),Content=text,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,4),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        card.SetResourceReference(StyleProperty,"ModelMenuButton");AutomationProperties.SetName(card,name);card.Click+=(_,_)=>Choose(id);choices[id]=card;root.Children.Add(card);
    }
    internal void Choose(string id){
        if(started)return;Transcription=id;
        foreach(var (key,card) in choices){bool on=key==id;AppTheme.Bind(card,BackgroundProperty,on?"Selection":"Card");AppTheme.Bind(card,BorderBrushProperty,on?"Accent":"Line");AutomationProperties.SetItemStatus(card,on?"Selected":"Not selected");}
        missing=id==TinyAsr.Id?packages.Where(p=>p.Id!=Large).Append(ModelStore.Get(TinyAsr.Id)).ToArray():packages;
        intro.Text=$"tka-Scribe runs speech recognition, summaries and translation on this PC. The models it needs are not here yet ({ModelStore.Size(missing.Sum(p=>p.Bytes))}). They come from Hugging Face and are checked by SHA-256; nothing else is sent.";
    }
    // Downloads continue in the background when the window is closed (the model store owns them).
    void Start(){
        if(!started&&Transcription==TinyAsr.Id&&settings!=null){
            // The language window saves the languages and starts the download of their packages; cancelled there: nothing happens here either.
            if(!TinyLanguageWindow.Choose(this,settings,text=>state.Text=text))return;
            settings.Recognition.Select(TinyAsr.Id);try{settings.Save();}catch(Exception ex){state.Text="Could not save the settings: "+ex.Message;return;}
            missing=packages.Where(p=>p.Id!=Large).Append(ModelStore.Get(TinyAsr.Id)).ToArray();changed?.Invoke();
        }
        started=true;foreach(var card in choices.Values)card.IsEnabled=false;
        download.IsEnabled=false;bar.Visibility=Visibility.Visible;later.Content="Hide";foreach(var p in missing)if(!ModelStore.Installed(p.Id)&&!ModelStore.Downloading(p.Id))_=ModelStore.Download(p.Id);Update();
    }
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
