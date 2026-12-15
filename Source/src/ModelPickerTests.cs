using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
namespace TkaScribe;

internal static class ModelPickerTests
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    static ModelOptions Custom()=>new(){SelectedModel="parakeet",Nemotron=new(){RightContextFrames=13,EndpointSilenceMs=2000},Parakeet=new(){WindowSeconds=8,LeftContextSeconds=1,RightContextSeconds=.5},Whisper=new(){WindowSeconds=15,EndpointSilenceMs=1600,CpuThreads=6},WhisperBase=new(){WindowSeconds=8,EndpointSilenceMs=1000,CpuThreads=2}};
    static string Parameters(ModelOptions options)=>JsonSerializer.Serialize(new{options.Nemotron,options.Parakeet,options.Whisper,options.WhisperBase});
    internal static void Run(){
        var config=Custom();string before=Parameters(config);var nemo=config.Nemotron;var para=config.Parakeet;var medium=config.Whisper;var small=config.WhisperBase;
        foreach(var profile in ModelCatalog.All){config.Select(profile.Id);config.Validate();Check(Parameters(config)==before&&ReferenceEquals(nemo,config.Nemotron)&&ReferenceEquals(para,config.Parakeet)&&ReferenceEquals(medium,config.Whisper)&&ReferenceEquals(small,config.WhisperBase),"Model selection retains every saved parameter and option instance");var restored=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(config))!;Check(restored.SelectedModel==profile.Id&&Parameters(restored)==before,"Selected model and all custom settings survive reload");}
        string selected=config.SelectedModel;try{config.Select("missing-model");throw new Exception("Invalid selection accepted");}catch(InvalidDataException){}Check(config.SelectedModel==selected&&Parameters(config)==before,"Rejected selection leaves configuration intact");
        Check(ModelCatalog.All.Count(x=>x.Glossary)==1&&ModelCatalog.Get("nemotron").Glossary,"Only the integrated Nemotron glossary is advertised");
        Check(ModelCatalog.All.Select(x=>x.Id).Distinct().Count()==9&&/* 0.15.0.2: + Cohere Nano */ModelCatalog.All.All(x=>x.Accuracy is >=1 and <=5&&x.Speed is >=1 and <=5&&x.Identity.Contains(Models.Hash(x.Id))&&x.ExactName.Contains('Q')),"Every bundled model has exact variant, weight identity and ordinal guidance");
        Check(ModelCatalog.Get("whisper").Translates&&ModelCatalog.Get("whisper-base").Translates&&!ModelCatalog.Get("parakeet").Translates&&!ModelCatalog.Get("nemotron").Translates&&!ModelCatalog.Get("whisper-large-v3").Translates,"Only Whisper Medium and Base advertise automatic English translation (Large v3 keeps the original language)");
        Check(ModelCatalog.Evidence().Contains("2026-10-21")&&ModelCatalog.Evidence().Contains("not measured accuracy percentages")&&ModelCatalog.Evidence().Contains("https://arxiv.org/"),"Offline evidence includes research date, sources and limitations");
        Console.WriteLine("PASS: model switching preserves custom parameters, settings reload, exact variants, glossary support and researched rating metadata");
    }
    internal static async Task CheckUi(Window owner){
        var config=Custom();string before=Parameters(config);string path=Path.Combine(Path.GetTempPath(),"tka-model-menu-"+Guid.NewGuid()+".json");
        var host=new Window{Width=600,Height=180,Owner=owner,ShowActivated=false,ShowInTaskbar=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        host.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(host,AppTheme.Mode(owner));
        var missing=new HashSet<string>();var requested=new List<string>();var picker=new RecognitionPicker(()=>config,id=>{config.Select(id);File.WriteAllText(path,JsonSerializer.Serialize(new AppSettings{Recognition=config}));return true;},id=>!missing.Contains(id),requested.Add);
        host.Content=new Border{Padding=new Thickness(12),Child=picker};host.Show();
        try{
            await host.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);host.UpdateLayout();
            foreach(double width in new[]{460d,600d,900d}){host.Width=width;host.UpdateLayout();picker.SetOpen(true);await host.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                // 0.15.1.4: under the load of a release the popup and the window may still be laid out; wait up to 1 s before measuring
                bool Fits()=>picker.Menu.IsOpen&&picker.Menu.Child is FrameworkElement panel&&panel.ActualWidth>0&&panel.ActualWidth<=host.ActualWidth-20;
                for(int wait=0;wait<20&&!Fits();wait++){await Task.Delay(50);await host.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
                Check(Fits(),$"Comparison popup fits compact and wide windows (width {width}: open {picker.Menu.IsOpen}, popup {(picker.Menu.Child as FrameworkElement)?.ActualWidth}, window {host.ActualWidth})");Check(picker.Choices.Count==9&&picker.Choices.Values.All(b=>b.ActualWidth>0&&b.ActualHeight>=60&&b.ToolTip is TextBlock t&&t.Text.Contains("SHA-256")),"Every menu entry shows capabilities, exact identity and two ratings");picker.SetOpen(false);}
            foreach(var profile in ModelCatalog.All){picker.SetOpen(true);await host.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);picker.Choices[profile.Id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(config.SelectedModel==profile.Id&&!picker.Menu.IsOpen&&Parameters(config)==before,"Menu selection changes only the model and closes the menu");var restored=AppSettings.Load([path]);Check(restored.Recognition.SelectedModel==profile.Id&&Parameters(restored.Recognition)==before,"Menu selection persists without resetting any model's context/window/thread options");Check(picker.HeaderFacts.Contains(profile.GlossaryLabel)&&picker.HeaderFacts.Contains(profile.Translates?"English":"Original"),"Header updates glossary and translation indicators");}
            config.Select("parakeet-ultra");missing.Add("nemotron");picker.SetOpen(true);picker.RefreshAvailability();await host.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(picker.AvailabilityText("nemotron").Contains("click to download")&&picker.AvailabilityText("parakeet-ultra")=="","Optional models that are not installed show their download size");picker.Choices["nemotron"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(config.SelectedModel=="parakeet-ultra"&&requested.SequenceEqual(new[]{"nemotron"})&&picker.Menu.IsOpen&&Parameters(config)==before,"Clicking a missing model starts its download and never selects it");missing.Clear();picker.RefreshAvailability();picker.SetOpen(false);
            picker.SetOpen(true);picker.SetLocked(true);string selected=config.SelectedModel;Check(!picker.Menu.IsOpen&&!picker.OpenButton.IsEnabled&&!picker.Choose("parakeet")&&config.SelectedModel==selected,"Recording lock closes and disables model switching without changing configuration");picker.SetOpen(true);Check(!picker.Menu.IsOpen,"Locked model menu cannot reopen");picker.SetLocked(false);picker.SetOpen(true);Check(picker.Menu.IsOpen&&picker.OpenButton.IsEnabled,"Model selection becomes available again after finishing");picker.SetOpen(false);
        }finally{host.Close();if(File.Exists(path))File.Delete(path);}
    }
}
