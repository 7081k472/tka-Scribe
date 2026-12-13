using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace TkaScribe;

internal static class StartupTests
{
    sealed class Registration : IStartupRegistration {public bool Enabled {get;private set;}public int Writes;public void Set(bool enabled){Enabled=enabled;Writes++;}}
    internal static async Task Check(Window owner){
        var registration=new Registration();var configuration=new AppSettings();
        var settings=new SettingsWindow(configuration,false,startupRegistration:registration){Owner=owner,ShowInTaskbar=false,ShowActivated=false,Opacity=0};Exception? failure=null;
        _=owner.Dispatcher.BeginInvoke(new Action(()=>{try{
            var startup=(CheckBox)LogicalTreeHelper.FindLogicalNode(settings,"StartWithWindows");var interval=(ComboBox)LogicalTreeHelper.FindLogicalNode(settings,"RecordingSegmentLength");
            if(startup.IsChecked!=false||registration.Writes!=0||(string)interval.SelectedItem!="30 minutes")throw new Exception("Startup stays disabled until Apply; recording defaults to 30 minutes");
            startup.IsChecked=true;interval.SelectedIndex=Array.IndexOf(RecordingOptions.Durations,300);
            Find(settings).OfType<Button>().Single(b=>b.Content is string text&&text=="Apply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }catch(Exception ex){failure=ex;settings.Close();}}),DispatcherPriority.ApplicationIdle);
        bool? applied=settings.ShowDialog();if(failure!=null)throw failure;
        if(applied!=true||!configuration.StartWithWindows||configuration.RecordingSegmentSeconds!=300||!registration.Enabled||registration.Writes!=1)throw new Exception("Apply must persist recording length and explicitly enable the current-user startup registration");
        var active=new SettingsWindow(configuration,true,startupRegistration:registration){Owner=owner,ShowInTaskbar=false,ShowActivated=false,Opacity=0};active.Show();await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        if(((ComboBox)LogicalTreeHelper.FindLogicalNode(active,"RecordingSegmentLength")).IsEnabled||!((CheckBox)LogicalTreeHelper.FindLogicalNode(active,"StartWithWindows")).IsEnabled)throw new Exception("Recording interval is locked during capture; startup remains independently editable");active.Close();
        Refused(owner,registration);
        Console.WriteLine("PASS: startup settings use explicit Apply with injected registration; interval defaults/persistence and active-recording lock");
    }
    // 0.14.0.7: Apply without a change keeps every stored value, and a model that is not installed is refused before anything is stored.
    static void Refused(Window owner,IStartupRegistration registration){
        string Text(AppSettings s)=>System.Text.Json.JsonSerializer.Serialize(s);
        var values=new AppSettings{Theme="dark",ColorScheme=AppTheme.Scheme,GlossaryTerms=Glossary.Load([])};values.Recognition.Parakeet.WindowSeconds=6;values.Recognition.SchedulerNodes=32768;values.Recognition.Whisper.CpuThreads=4;values.Summary.ContextTokens=16384;values.Summary.Instructions="Short.";values.Screenshots.JpegQuality=ScreenshotOptions.Qualities[0];values.Translation.Intensity=Compute.Levels[^1];values.EchoCancellation=false;values.RecordingSegmentSeconds=600;values.StartWithWindows=registration.Enabled;
        string scheme=AppTheme.Scheme,mode=AppTheme.Mode(owner);
        try{
            var same=new SettingsWindow(values,false,startupRegistration:registration){Owner=owner};string before=Text(values);same.ApplySettings();string after=Text(values);same.Close();
            if(before!=after)throw new Exception("Apply without a change must keep every setting:\n"+before+"\n"+after);
            string? missing=new[]{"whisper-large-v3","qwen3-asr","cohere-2","whisper","whisper-base","nemotron","parakeet"}.FirstOrDefault(id=>!ModelStore.Installed(id));
            if(missing==null){Console.WriteLine("SKIP: refused model (every model is installed)");return;}
            var refused=new SettingsWindow(values,false,startupRegistration:registration){Owner=owner};refused.RecognitionPage.ModelChoice.SelectedIndex=Array.IndexOf(refused.RecognitionPage.ModelIds,missing);refused.ThemeChoice.SelectedIndex=1;
            bool threw=false;try{refused.ApplySettings();}catch(InvalidDataException){threw=true;}refused.Close();
            if(!threw||Text(values)!=before)throw new Exception("A refused model must leave all settings as they were:\n"+before+"\n"+Text(values));
        }finally{AppTheme.Scheme=scheme;AppTheme.Apply(owner,mode);}
        Console.WriteLine("PASS: Apply keeps unchanged settings; a refused model changes none of them");
    }
    static IEnumerable<DependencyObject> Find(DependencyObject parent){yield return parent;foreach(object child in LogicalTreeHelper.GetChildren(parent))if(child is DependencyObject item)foreach(var result in Find(item))yield return result;}
}
