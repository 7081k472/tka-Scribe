using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// The layout of the main window: no text is cut off, transcript and summary column end level, in every scheme, mode and spacing.
// 0.15.6.2 (user decision 2026-12-31): there is one window layout; the second one ("Sheet", 0.15.5.2 to 0.15.6.1) is gone.
internal static class LayoutTests
{
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static IEnumerable<DependencyObject> Tree(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var item in Tree(VisualTreeHelper.GetChild(parent,i)))yield return item;}
    static async Task Idle(Window window){for(int i=0;i<2;i++)await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;window.UpdateLayout();}

    internal static void Unit(){
        // Settings saved by 0.15.5.2 to 0.15.6.1 name a window layout; they are read without it and lose nothing else.
        string folder=Path.Combine(Path.GetTempPath(),"tka-layout-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            foreach(string stored in new[]{"sheet","mosaic"}){
                string file=Path.Combine(folder,"s.json");File.WriteAllText(file,"{\"WindowLayout\":\""+stored+"\",\"Layout\":\"Compact\",\"ColorScheme\":\"quiet\"}");var read=AppSettings.Load([file]);
                Require(read.Layout=="Compact"&&read.ColorScheme=="quiet","Settings with the former window layout keep everything else: "+stored);
                Require(!System.Text.Json.JsonSerializer.Serialize(read).Contains("WindowLayout"),"The former window layout is not written again");
            }
        }finally{Directory.Delete(folder,true);}
        // First start: TinyASR chosen for the transcription makes Parakeet Ultra unnecessary.
        var tiny=new AppSettings();tiny.Recognition.Select(TinyAsr.Id);
        Require(ModelCatalog.All.Where(m=>ModelCatalog.Recommended(m.Id)).Select(m=>m.Id).Order().SequenceEqual(new[]{"parakeet-ultra",TinyAsr.Id}.Order())&&ModelSetupWindow.Missing(tiny).All(p=>p.Id!="parakeet-ultra"),"Two transcription models are recommended; with TinyASR in use Parakeet Ultra is not asked for");
        Console.WriteLine("PASS: settings with the former window layout, two recommended transcription models");
    }

    // A label must have the room its font needs (user report 2026-12-31: the g of "Zusammenfassung" was cut off).
    static void Labels(MainWindow owner,string where){
        foreach(var text in Tree(owner).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Text.Length>0&&t.ActualHeight>0&&t.TextWrapping==TextWrapping.NoWrap)){
            double needed=text.FontFamily.LineSpacing*text.FontSize;
            Require(LayoutInformation.GetLayoutClip(text) is not {} clip||clip.Bounds.Height>=needed-1.5,$"{where}: \"{text.Text}\" has its full height");
            if(VisualTreeHelper.GetParent(text) is FrameworkElement{ActualHeight:>0} parent&&parent is (ContentPresenter or StackPanel or Grid))Require(parent.ActualHeight>=needed-1.5||LayoutInformation.GetLayoutClip(parent)==null,$"{where}: \"{text.Text}\" is not cut off by its button");
        }
    }
    // 0.15.6.2 (user request 2026-12-31): "Clear All" instead of "AC", in both languages; as wide as its text and inside the transcript frame.
    static void ClearAll(MainWindow owner,string where){
        var button=Tree(owner).OfType<Button>().Single(b=>b.Name=="ClearTranscript");var label=(TextBlock)button.Content;
        var full=new FormattedText("Clear All",System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,Brushes.Black,VisualTreeHelper.GetDpi(owner).PixelsPerDip).WidthIncludingTrailingWhitespace;
        Require(button.IsVisible&&label.Text=="Clear All"&&label.ActualWidth>=full-1&&LayoutInformation.GetLayoutClip(label)==null,$"{where}: the button shows \"Clear All\" in full ({label.Text}, {label.ActualWidth:0.#} of {full:0.#})");
        double right=button.TranslatePoint(new Point(button.ActualWidth,0),owner.TranscriptFrame).X;Require(right<=owner.TranscriptFrame.ActualWidth+.5&&button.TranslatePoint(new Point(),owner.TranscriptFrame).X>=0,$"{where}: Clear All stays inside the transcript frame ({right:0.#} / {owner.TranscriptFrame.ActualWidth:0.#})");
    }
    static void Check(MainWindow owner,string where){
        Labels(owner,where);ClearAll(owner,where);var bottoms=owner.FooterBottoms();
        if(owner.StatusSummaryPicker.IsVisible)Require(Math.Abs(bottoms.Status-bottoms.Summary)<1,where+$": both columns end level ({bottoms.Status:0.##} / {bottoms.Summary:0.##})");
    }

    internal static async Task Check(MainWindow owner){
        await Idle(owner);
        try{
            foreach(string language in new[]{Localization.German,Localization.English}){
                ProgramLanguage.LanguageOverride=language;ProgramLanguage.Set(null);Localization.ApplyTree(owner);
                foreach(bool summary in new[]{false,true})foreach(bool compact in new[]{false,true}){
                    owner.ToggleSummary(summary,false);owner.ApplyDensity(compact);await Idle(owner);double width=owner.Width;
                    string where=$"{language}, summary {(summary?"open":"closed")}, {(compact?"compact":"normal")}";Check(owner,where);
                    owner.Width=owner.MinWidth;await Idle(owner);Check(owner,where+", narrowest window");owner.Width=width;await Idle(owner);
                }
            }
            foreach(var scheme in AppTheme.Schemes)foreach(var mode in new[]{"light","dark"}){
                AppTheme.Scheme=scheme;AppTheme.Apply(owner,mode);owner.SchemeChanged();await Idle(owner);Check(owner,scheme+"-"+mode);
            }
            // The settings offer no window layout any more.
            var dialog=new SettingsWindow(new AppSettings(),false){Owner=owner,Opacity=0,ShowInTaskbar=false,ShowActivated=false};dialog.Show();await Idle(dialog);
            var names=Tree(dialog).OfType<ComboBox>().Select(c=>c.Name).ToArray();Require(names.Contains("ColorSchemeChoice")&&!names.Contains("WindowLayoutChoice")&&!Tree(dialog).OfType<TextBlock>().Any(t=>t.Text=="Window layout"),"Settings › General has no choice of a window layout");dialog.Close();
        }finally{
            ProgramLanguage.LanguageOverride=Localization.English;ProgramLanguage.Set(null);Localization.ApplyTree(owner);
            AppTheme.Scheme=AppTheme.DefaultScheme;AppTheme.Apply(owner,"light");owner.SchemeChanged();owner.ApplyDensity(false);await Idle(owner);
        }
        Console.WriteLine("PASS: main window layout (German and English, summary open and closed, normal and compact, narrowest window, every scheme and mode: no clipped labels, Clear All in full, both columns level)");
    }
}
