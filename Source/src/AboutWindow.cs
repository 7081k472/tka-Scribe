using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// Design spec 1.9.0, 11.1: "About · tka-Scribe": what the program is, where its data lies, the shortcuts and the licences of what it brings along.
internal sealed class AboutWindow : Window
{
    // Components in the package (versions and sources: DEPENDENCIES.md); the models with their licences come from ModelStore.
    static readonly (string Name,string License)[] Components=[
        (".NET and WPF · Microsoft","MIT"),("NeMo-Speech.cpp · NVIDIA","Apache-2.0"),("whisper.cpp and llama.cpp · ggml-org","MIT"),("transcribe.cpp · handy-computer","MIT"),
        ("TinyASR · Telegram Messenger","Apache-2.0"),("ONNX Runtime · Microsoft","MIT"),("NAudio · Mark Heath and contributors","MIT"),("FFmpeg · build by Gyan Doshi","GPL-3.0"),
        ("PP-OCRv5 · PaddlePaddle","Apache-2.0"),("WeSpeaker ResNet34 · WeSpeaker","CC BY 4.0"),("Silero VAD · Silero Team","MIT")];
    internal AboutWindow(string theme,AppSettings settings){
        Title="About · tka-Scribe";Width=Math.Min(560,SystemParameters.WorkArea.Width*.9);Height=Math.Min(640,SystemParameters.WorkArea.Height*.9);WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        var head=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var logo=new Image{Name="AboutLogo",Source=Iconography.Logo(dark:AppTheme.Mode(this)=="dark"),Width=48,Height=48,Margin=new Thickness(0,0,12,0)};DockPanel.SetDock(logo,Dock.Left);head.Children.Add(logo);
        var name=new StackPanel{VerticalAlignment=VerticalAlignment.Center};head.Children.Add(name);name.Children.Add(new TextBlock{Text="tka-Scribe",FontSize=20,FontWeight=FontWeights.SemiBold});name.Children.Add(Note(BuildInfo.Display));
        var foot=new DockPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);
        var close=new Button{Content="Close",IsCancel=true};close.SetResourceReference(StyleProperty,"PrimaryButton");close.Click+=(_,_)=>Close();DockPanel.SetDock(close,Dock.Right);foot.Children.Add(close);
        var said=Note("");said.Name="AboutStatus";said.VerticalAlignment=VerticalAlignment.Center;foot.Children.Add(said);
        var body=new StackPanel();var card=new Border{Child=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(0,0,8,0)},Padding=new Thickness(16),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1)};
        AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        body.Children.Add(new TextBlock{Text="Transcribes, translates and summarizes meetings and dictations on this PC, without sending them anywhere.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
        void Section(string title){body.Children.Add(AppTheme.Section(new TextBlock{Text=title,Margin=new Thickness(0,body.Children.Count>1?16:0,0,8)}));}
        Section("Storage");
        Row(body,"Installation",PortablePaths.Installed?"Installed for all users":"Portable folder");
        var place=Localization.Keep(new TextBlock{Text=settings.ArchiveFolder,TextWrapping=TextWrapping.Wrap});Row(body,"Recordings and texts",place);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,0)};body.Children.Add(actions);
        var open=new Button{Name="AboutOpenFolder",Content="Open folder",Margin=new Thickness(0,0,8,0)};open.Click+=(_,_)=>{try{Directory.CreateDirectory(settings.ArchiveFolder);Process.Start(new ProcessStartInfo(settings.ArchiveFolder){UseShellExecute=true});}catch(Exception ex){said.Text=ex.Message;}};actions.Children.Add(open);
        actions.Children.Add(DiagnosticsButton(settings,text=>said.Text=text));
        Section("Keyboard Shortcuts");
        foreach(var (keys,what) in Shortcuts(settings))Row(body,what,Localization.Keep(new TextBlock{Text=keys}));
        Section("Licenses");
        body.Children.Add(Note("The program is available under the MIT License. It contains or downloads these parts; their full license texts are in the program folder."));
        foreach(var (part,license) in Components)Row(body,Localization.Keep(new TextBlock{Text=part,TextWrapping=TextWrapping.Wrap}),Localization.Keep(new TextBlock{Text=license,TextWrapping=TextWrapping.Wrap}));
        foreach(var package in ModelStore.All)Row(body,Localization.Keep(new TextBlock{Text=package.Title.Split(" · ")[0],TextWrapping=TextWrapping.Wrap}),Localization.Keep(new TextBlock{Text=package.License,TextWrapping=TextWrapping.Wrap}));
    }
    internal static IEnumerable<(string Keys,string What)> Shortcuts(AppSettings settings){
        yield return ("F1","Open the manual");yield return (Keys("Ctrl+,"),"Open the settings");yield return (Keys("Ctrl+F"),"Search all meetings");yield return (Keys("Ctrl+Z"),"Undo the last removal, while it is offered");
        yield return (Keys(settings.Dictation.PasteShortcut),"Dictate");yield return (Keys(settings.Dictation.PromptShortcut),"Dictate with a prompt");yield return ("Esc","Close a window, cancel a dictation");
    }
    static string Keys(string shortcut)=>Localization.IsGerman?shortcut.Replace("Ctrl","Strg").Replace("Shift","Umschalt").Replace("Space","Leertaste"):shortcut;
    static TextBlock Note(string text){var note=new TextBlock{Text=text,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");return note;}
    static void Row(Panel to,string caption,string value)=>Row(to,caption,new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap});
    static void Row(Panel to,string caption,TextBlock value)=>Row(to,new TextBlock{Text=caption,TextWrapping=TextWrapping.Wrap},value);
    static void Row(Panel to,TextBlock caption,TextBlock value){
        var row=new Grid{Margin=new Thickness(0,0,0,4)};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        caption.Margin=new Thickness(0,0,12,0);AppTheme.Bind(caption,TextBlock.ForegroundProperty,"Muted");Grid.SetColumn(value,1);row.Children.Add(caption);row.Children.Add(value);to.Children.Add(row);
    }
    // "Copy diagnostics" (10.4): only the clipboard, nothing is sent; no contents, the user folder is written as %USERPROFILE%.
    internal static Button DiagnosticsButton(AppSettings settings,Action<string> say){
        var button=new Button{Name="CopyDiagnostics",Content="Copy diagnostics",ToolTip="Version, Windows, settings of the display and the last error lines. No transcripts, no names; nothing is sent."};
        button.Click+=(_,_)=>{try{AppClipboard.SetText(Report(settings));say("Diagnostics copied to the clipboard");}catch(COMException){say("The clipboard is in use by another program. Please try again.");}};
        return button;
    }
    internal static string Report(AppSettings settings,string? folder=null){
        var text=new StringBuilder();
        text.AppendLine("tka-Scribe "+BuildInfo.Display+(PortablePaths.Installed?" · installed":" · portable")).AppendLine("Windows "+Environment.OSVersion.Version+" · "+RuntimeInformation.OSArchitecture).AppendLine(RuntimeInformation.FrameworkDescription);
        text.AppendLine($"Scheme {AppTheme.Scheme} · appearance {settings.Theme} ({(AppTheme.IsDark?"dark":"light")}) · spacing {(Spacing.Compact?"compact":"normal")} · language {Localization.Code} · text size {TextSize.Scale*100:0} %");
        text.AppendLine("Transcription model "+settings.Recognition.SelectedModel).AppendLine().AppendLine("Last errors (diagnostics/"+Faults.FileName+"):");
        try{
            string path=Path.Combine(folder??CrashReport.Folder,Faults.FileName);using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);using var reader=new StreamReader(stream);
            foreach(string line in reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).TakeLast(50))text.AppendLine(line.TrimEnd());
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){text.AppendLine("none");}
        return Anonymous(text.ToString());
    }
    static string Anonymous(string text){string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);return home.Length==0?text:text.Replace(home,"%USERPROFILE%",StringComparison.OrdinalIgnoreCase).Replace(home.Replace('\\','/'),"%USERPROFILE%",StringComparison.OrdinalIgnoreCase);}
}
