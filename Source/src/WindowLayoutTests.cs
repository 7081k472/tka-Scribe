using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// 0.15.5.2: the two window layouts (Settings › General › Window layout). Switching applies at once and keeps inputs, transcript and sizes.
internal static class WindowLayoutTests
{
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static IEnumerable<DependencyObject> Tree(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var item in Tree(VisualTreeHelper.GetChild(parent,i)))yield return item;}
    static void Click(ButtonBase button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static async Task Idle(Window window){for(int i=0;i<2;i++)await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;window.UpdateLayout();}

    internal static void Unit(){
        Require(new AppSettings().WindowLayout==MainWindow.Mosaic&&MainWindow.WindowLayouts.SequenceEqual([MainWindow.Mosaic,MainWindow.Sheet]),"Mosaic is the default window layout");
        string folder=Path.Combine(Path.GetTempPath(),"tka-layout-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            foreach(var (stored,expected) in new[]{("\"sheet\"",MainWindow.Sheet),("\"mosaic\"",MainWindow.Mosaic),("\"tiles\"",MainWindow.Mosaic),("null",MainWindow.Mosaic)}){
                string file=Path.Combine(folder,"s.json");File.WriteAllText(file,"{\"WindowLayout\":"+stored+",\"Layout\":\"Compact\"}");var read=AppSettings.Load([file]);
                Require(read.WindowLayout==expected&&read.Layout=="Compact","A stored window layout is kept, an unknown one becomes the default: "+stored);
            }
        }finally{Directory.Delete(folder,true);}
        // First start: TinyASR chosen for the transcription makes Parakeet Ultra unnecessary.
        var tiny=new AppSettings();tiny.Recognition.Select(TinyAsr.Id);
        Require(ModelCatalog.All.Where(m=>ModelCatalog.Recommended(m.Id)).Select(m=>m.Id).Order().SequenceEqual(new[]{"parakeet-ultra",TinyAsr.Id}.Order())&&ModelSetupWindow.Missing(tiny).All(p=>p.Id!="parakeet-ultra"),"Two transcription models are recommended; with TinyASR in use Parakeet Ultra is not asked for");
        Console.WriteLine("PASS: window layout setting, two recommended transcription models");
    }

    // A label must have the room its font needs (user report 2026-12-31: the g of "Zusammenfassung" was cut off).
    static void Labels(MainWindow owner,string where){
        foreach(var text in Tree(owner).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Text.Length>0&&t.ActualHeight>0&&t.TextWrapping==TextWrapping.NoWrap)){
            double needed=text.FontFamily.LineSpacing*text.FontSize;
            Require(LayoutInformation.GetLayoutClip(text) is not {} clip||clip.Bounds.Height>=needed-1.5,$"{where}: \"{text.Text}\" has its full height");
            if(VisualTreeHelper.GetParent(text) is FrameworkElement{ActualHeight:>0} parent&&parent is (ContentPresenter or StackPanel or Grid))Require(parent.ActualHeight>=needed-1.5||LayoutInformation.GetLayoutClip(parent)==null,$"{where}: \"{text.Text}\" is not cut off by its button");
        }
    }

    // 0.15.6.0 (user request 2026-12-31): the models, the load display and the status stand below the page on the window background, like the sidebar.
    static void Footer(MainWindow owner,string where){
        var page=owner.SheetSurface!;double Top(FrameworkElement e)=>e.TranslatePoint(new Point(),owner).Y;double end=Top(page)+page.ActualHeight;
        foreach(var part in new FrameworkElement[]{owner.FooterPart,owner.RecognitionMenu,owner.LoadGroup!,owner.StatusSummaryPicker,Tree(owner).OfType<TextBlock>().Single(t=>t.Name=="StatusLine")})if(part.IsVisible)Require(Top(part)>=end+4,where+$": {part.Name} {part.GetType().Name} stands below the page ({Top(part):0.#} / {end:0.#})");
        Require(Top(owner.TranscriptFrame)+owner.TranscriptFrame.ActualHeight<=end-4&&owner.FooterPart.TranslatePoint(new Point(0,owner.FooterPart.ActualHeight),owner).Y<=owner.ActualHeight,where+": transcript and additional information stay on the page, the footer in the window");
        if(owner.StatusSummaryPicker.IsVisible){var bottoms=owner.FooterBottoms();Require(Math.Abs(bottoms.Status-bottoms.Summary)<1&&Math.Abs(Top(owner.StatusSummaryPicker)-Top(owner.RecognitionMenu))<1,where+$": both columns end level below the page ({bottoms.Status:0.##} / {bottoms.Summary:0.##})");}
        for(DependencyObject? up=owner.FooterPart;up!=null&&up!=owner;up=VisualTreeHelper.GetParent(up)){var fill=up is Border b?b.Background:up is Panel p?p.Background:null;Require(fill is null or SolidColorBrush{Color.A:0}||((SolidColorBrush)fill).Color==((SolidColorBrush)owner.Background).Color,where+": nothing but the window background lies behind the footer");}
    }

    internal static async Task Check(MainWindow owner){
        await Idle(owner);Require(!owner.SheetLayout,"The program starts in the saved layout");
        owner.ToggleSummary(true,false);await Idle(owner);
        ProgramLanguage.LanguageOverride=Localization.German;ProgramLanguage.Set(null);Localization.ApplyTree(owner);await Idle(owner);
        try{
            var toggle=Tree(owner).OfType<TextBlock>().First(t=>t.IsVisible&&t.Text=="Zusammenfassung");
            Labels(owner,"Mosaic, German");owner.SetWindowLayout(MainWindow.Sheet);await Idle(owner);Labels(owner,"Sheet, German");
            Require(toggle.ActualHeight>=toggle.FontFamily.LineSpacing*toggle.FontSize-1&&LayoutInformation.GetLayoutClip(toggle)==null,"\"Zusammenfassung\" on its button shows its descenders");
        }finally{ProgramLanguage.LanguageOverride=Localization.English;ProgramLanguage.Set(null);Localization.ApplyTree(owner);}
        owner.SetWindowLayout(MainWindow.Mosaic);await Idle(owner);
        // the language changes while the sidebar is not in the window: it follows when the sheet comes back
        string Side()=>string.Join(" | ",Tree(owner.Sidebar!).OfType<TextBlock>().Where(t=>t.IsVisible).Select(t=>t.Text));
        try{ProgramLanguage.LanguageOverride=Localization.German;ProgramLanguage.Set(null);owner.SetWindowLayout(MainWindow.Sheet);await Idle(owner);Require(Side().Contains("Einstellungen")&&!Side().Contains("Settings"),"The sidebar follows a language chosen in Mosaic: "+Side());owner.SetWindowLayout(MainWindow.Mosaic);await Idle(owner);}
        finally{ProgramLanguage.LanguageOverride=Localization.English;ProgramLanguage.Set(null);Localization.ApplyTree(owner);}

        owner.TopicText="Layout check";string text=owner.Text();
        var helper=owner.HelperButton;var figure=(FrameworkElement)helper.Content;var size=new Size(figure.ActualWidth,figure.ActualHeight);
        double transcript=owner.TranscriptFrame.ActualWidth,width=owner.ActualWidth;var log=new List<string>();
        foreach(var scheme in AppTheme.Schemes)foreach(var mode in new[]{"light","dark"}){
            string where=scheme+"-"+mode;AppTheme.Scheme=scheme;AppTheme.Apply(owner,mode);owner.SchemeChanged();
            owner.SetWindowLayout(MainWindow.Sheet);await Idle(owner);
            Require(owner.SheetLayout&&owner.Sidebar!.IsVisible&&owner.SheetFrame!.IsVisible&&!Tree(owner).OfType<Border>().Any(b=>b.Name=="AppHeader"),where+": the sheet has a sidebar and no header");
            Footer(owner,where);
            Require(((SolidColorBrush)owner.SheetSurface!.Background).Color==AppTheme.Palette(scheme,mode=="dark")["bg-surface"],where+": the page has the surface colour");
            Require(Math.Abs(figure.ActualWidth-size.Width)<.1&&Math.Abs(figure.ActualHeight-size.Height)<.1,where+$": the helper is as large as in Mosaic ({figure.ActualWidth}×{figure.ActualHeight})");
            var line=owner.SidebarLine!;double feet=figure.TranslatePoint(new Point(0,figure.ActualHeight),owner).Y,ground=line.TranslatePoint(new Point(),owner).Y;
            Require(Math.Abs(feet-ground)<=2.5,where+$": the helper walks on the line of the sidebar ({feet:0.#} / {ground:0.#})");
            Require(owner.TopicText=="Layout check"&&owner.Text()==text,where+": inputs and transcript stay");
            Require(owner.SheetFrame!.TranslatePoint(new Point(owner.SheetFrame.ActualWidth,0),owner).X<=owner.ActualWidth&&owner.AreaButton("Meeting").ActualWidth>150,where+": sidebar and page fit the window");
            Require(owner.WindowState!=WindowState.Normal||SystemParameters.WorkArea.Width<width+MainWindow.SidebarWidth||owner.TranscriptFrame.ActualWidth>=transcript-1.5,where+$": the window grows by the sidebar ({owner.TranscriptFrame.ActualWidth:0.#} / {transcript:0.#})");
            owner.SetWindowLayout(MainWindow.Mosaic);await Idle(owner);
            Require(!owner.SheetLayout&&Tree(owner).OfType<Border>().Single(b=>b.Name=="HeaderTools").Child is StackPanel{Children.Count:5}&&helper.Parent is StackPanel,where+": Mosaic comes back complete");
            Require(Math.Abs(figure.ActualWidth-size.Width)<.1&&Math.Abs(owner.ActualWidth-width)<=2,where+$": and with its size ({owner.ActualWidth:0.#} / {width:0.#})");
        }
        AppTheme.Scheme=AppTheme.DefaultScheme;AppTheme.Apply(owner,"light");owner.SchemeChanged();
        owner.SaveWindowLayout(MainWindow.Sheet);owner.SetWindowLayout(MainWindow.Sheet);await Idle(owner);

        // Every area opens inside the sheet, the open one is marked, Esc goes back to the meeting.
        foreach(var (area,content) in new[]{("Manual",typeof(RichTextBox)),("Search",typeof(ListBox)),("Files",typeof(ComboBox)),("Dictations",typeof(DictationHistoryPanel))}){
            int windows=owner.OwnedWindows.Count;Click(owner.AreaButton(area));await Idle(owner);
            Require(owner.OpenArea==area&&Tree(owner.SheetFrame!).Any(e=>e.GetType()==content&&((UIElement)e).IsVisible)&&owner.OwnedWindows.Count==windows,area+" opens as a page, not as a window");
            Require(System.Windows.Automation.AutomationProperties.GetItemStatus(owner.AreaButton(area))=="Selected"&&!owner.TranscriptFrame.IsVisible,area+" is marked in the sidebar");
            Require(Math.Abs(owner.SheetSurface!.ActualHeight-owner.SheetFrame!.ActualHeight)<1&&!owner.FooterPart.IsVisible,area+" uses the whole height");
            Require(!Tree(owner.SheetFrame!).OfType<Button>().Any(b=>b.IsVisible&&b.IsCancel),area+": no Close button inside the page");
            var escape=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(owner)!,0,System.Windows.Input.Key.Escape){RoutedEvent=UIElement.KeyDownEvent};owner.SheetFrame!.RaiseEvent(escape);await Idle(owner);
            Require(owner.OpenArea=="Meeting"&&owner.TranscriptFrame.IsVisible,area+": Esc leads back to the meeting");
        }
        double meetingWidth=owner.ActualWidth;
        // Settings as a page: Apply keeps the changes, leaving the page discards them, an open recording choice stays locked meanwhile.
        ComboBox Box(string name)=>Tree(owner.SheetFrame!).OfType<ComboBox>().Single(c=>c.Name==name);
        Button Apply()=>Tree(owner.SheetFrame!).OfType<Button>().Single(b=>b.IsDefault&&b.IsVisible);
        Click(owner.AreaButton("Settings"));await Idle(owner);Require(owner.OpenArea=="Settings"&&owner.OwnedWindows.OfType<SettingsWindow>().All(w=>!w.IsVisible),"Settings open as a page");
        Box("ColorSchemeChoice").SelectedIndex=2;await Idle(owner);Require(AppTheme.Scheme=="quiet","A colour scheme shows at once on the page");
        Click(owner.AreaButton("Meeting"));await Idle(owner);Require(owner.OpenArea=="Meeting"&&AppTheme.Scheme!="quiet","Leaving the settings without Apply discards the changes");
        Require(Math.Abs(owner.ActualWidth-meetingWidth)<=2,$"The room for the settings is given back ({owner.ActualWidth:0.#} / {meetingWidth:0.#})");
        Click(owner.AreaButton("Settings"));await Idle(owner);Box("ColorSchemeChoice").SelectedIndex=2;Box("WindowLayoutChoice").SelectedIndex=1;await Idle(owner);Click(Apply());await Idle(owner);
        Require(owner.OpenArea=="Meeting"&&AppTheme.Scheme=="quiet"&&owner.SheetLayout&&AppSettings.Load().WindowLayout==MainWindow.Sheet,"Apply on the page keeps scheme and window layout");
        // Choosing Mosaic on the page moves the same settings into a window; applied there the main window stays in Mosaic.
        Click(owner.AreaButton("Settings"));await Idle(owner);var choice=Box("WindowLayoutChoice");Box("ColorSchemeChoice").SelectedIndex=0;choice.SelectedIndex=0;
        SettingsWindow? dialog=null;for(int i=0;i<60&&dialog==null;i++){await Task.Delay(50);dialog=owner.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(w=>w.IsVisible);}
        Require(dialog!=null&&!owner.SheetLayout&&Tree(dialog).OfType<ComboBox>().Contains(choice)&&AppTheme.Scheme=="classic","Choosing Mosaic turns the page into the settings window, with what was chosen");
        Click(Tree(dialog!).OfType<Button>().Single(b=>b.IsDefault&&b.IsVisible));await Idle(owner);
        Require(!owner.SheetLayout&&AppSettings.Load().WindowLayout==MainWindow.Mosaic&&AppTheme.Scheme=="classic","and Apply there saves Mosaic");
        owner.TopicText="";
        Console.WriteLine("PASS: window layouts Mosaic and Sheet (switching both ways in every scheme and mode, equal helper, kept inputs and width, pages, Esc, settings with and without Apply, no clipped labels)");
    }
}
