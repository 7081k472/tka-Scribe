using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// Design spec 1.9.0 (2026-12-31): undo instead of asking, "About", headings, disabled state, text size of Windows, language choice of TinyASR.
internal static class DesignUiTests
{
    static IEnumerable<DependencyObject> Tree(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var item in Tree(VisualTreeHelper.GetChild(parent,i)))yield return item;}
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static Task Idle(Window window)=>window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
    static void Hidden(Window window,Window owner){window.Owner=owner;window.Opacity=0;window.ShowInTaskbar=false;window.ShowActivated=false;window.Show();window.UpdateLayout();}
    internal static async Task Check(MainWindow owner){
        await Undo(owner);
        foreach(var (scheme,mode) in new[]{("classic","light"),("ink","light"),("ink","dark"),("quiet","dark")}){
            AppTheme.Scheme=scheme;AppTheme.Apply(owner,mode);
            About(owner,mode);
            var button=new Button{Content="x",IsEnabled=false,Opacity=1};((Panel)Tree(owner).OfType<Panel>().First()).Children.Add(button);owner.UpdateLayout();
            Require(button.Opacity==1&&button.Foreground is SolidColorBrush text&&text.Color==((SolidColorBrush)owner.FindResource("Disabled")).Color,"Disabled buttons use the muted text colour at 70 %, not a faded control");
            ((Panel)button.Parent).Children.Remove(button);
        }
        AppTheme.Scheme=AppTheme.DefaultScheme;AppTheme.Apply(owner,"light");
        Languages(owner);await TextSizes(owner);
        Console.WriteLine("PASS: undo in the status line, About window, disabled state, Windows text size, languages of TinyASR");
    }
    static async Task Undo(MainWindow owner){
        int value=1;var saved=MainWindow.UndoTime;
        try{
            MainWindow.UndoTime=TimeSpan.FromSeconds(30);owner.OfferUndo("Entry removed",()=>value=1);value=2;owner.UpdateLayout();
            Require(owner.UndoButton.IsVisible&&AutomationProperties.GetName(owner.UndoButton)=="Undo","A removal can be undone in the status line");
            Click(owner.UndoButton);Require(value==1&&!owner.UndoButton.IsVisible&&!owner.UndoOffered(),"Undo restores once and disappears");
            MainWindow.UndoTime=TimeSpan.FromMilliseconds(60);owner.OfferUndo("Entry removed",()=>value=3);await Task.Delay(400);Require(!owner.UndoButton.IsVisible&&!owner.UndoOffered()&&value==1,"The offer ends by itself");
            var store=new AdditionalInfo();var first=store.AddText("one");var second=store.AddText("two");store.Remove(first);store.Restore(first,0);store.Restore(first,0);
            Require(store.Items.SequenceEqual([first,second]),"A removed entry returns to its place, once");
        }finally{MainWindow.UndoTime=saved;}
    }
    static void About(MainWindow owner,string mode){
        var settings=new AppSettings();var about=new AboutWindow(mode,settings);Hidden(about,owner);
        try{
            string all=string.Join("\n",Tree(about).OfType<TextBlock>().Select(t=>t.Text));
            Require(Tree(about).OfType<Image>().Single(i=>i.Name=="AboutLogo").ActualWidth==48&&all.Contains(BuildInfo.Display)&&all.Contains("Storage")&&all.Contains("Keyboard Shortcuts")&&all.Contains("Licenses")&&all.Contains("TinyASR")&&all.Contains("F1"),"About names version, storage, shortcuts and licences");
            var copy=Tree(about).OfType<Button>().Single(b=>b.Name=="CopyDiagnostics");Click(copy);string report=AppClipboard.GetText();
            Require(report.Contains(BuildInfo.Display)&&report.Contains("Scheme "+AppTheme.Scheme)&&!report.Contains(Environment.UserName+"\\",StringComparison.OrdinalIgnoreCase),"Copy diagnostics puts the report on the clipboard, without the user folder");
            Require(Tree(about).OfType<Button>().Single(b=>b.IsCancel).Content is "Close","Esc closes About");
        }finally{about.Close();}
        var window=new SettingsWindow(settings,false,mode,false);Hidden(window,owner);
        try{
            Require(Tree(window).OfType<Border>().Single(b=>b.Name=="SettingsSurface") is {CornerRadius.TopLeft:8}&&Tree(window).OfType<Button>().Any(b=>b.Name=="AboutButton"),"The open settings page lies in one framed surface; Info is in the footer");
            var headings=Tree(window).OfType<TextBlock>().Where(Titles.Is).Select(t=>t.Text).Where(t=>t.Length>0).ToArray();
            Require(headings.Length>4&&headings.All(h=>Titles.Case(h)==h),"Settings headings are in Title Case: "+string.Join(" | ",headings.Where(h=>Titles.Case(h)!=h)));
        }finally{window.Close();}
    }
    static void Languages(MainWindow owner){
        var settings=new AppSettings();TinyLanguageWindow.ShowForTest=window=>{
            Hidden(window,owner);
            try{
                Require(window.Rows.Count>=74&&window.Chosen.Length>0&&window.ApplyButton.IsEnabled,"Every language of TinyASR can be chosen");
                foreach(var row in window.Rows)row.Box.IsChecked=false;Require(!window.ApplyButton.IsEnabled,"At least one language is needed");
                window.Rows.Single(r=>r.Code=="de").Box.IsChecked=true;Require(window.SummaryText.StartsWith("1 language · 1 package"),"One language needs one package: "+window.SummaryText);
                window.SearchBox.Text="germ";Require(window.Rows.Count(r=>r.Box.Visibility==Visibility.Visible)==1,"The search narrows the list");
            }finally{window.Close();}
            return false;
        };
        try{var before=settings.Recognition.Tiny.Languages.ToArray();Require(!TinyLanguageWindow.Choose(owner,settings,_=>{})&&settings.Recognition.Tiny.Languages.SequenceEqual(before),"Cancel changes and downloads nothing");}finally{TinyLanguageWindow.ShowForTest=null;}
    }
    static async Task TextSizes(MainWindow owner){
        double width=owner.Width,least=owner.MinWidth;
        try{
            TextSize.Forced=1.5;TextSize.RefreshAll();await Idle(owner);owner.UpdateLayout();
            Require(TextSize.Of(owner)==1.5&&((FrameworkElement)owner.Content).LayoutTransform.Value.M11==1.5&&owner.MinWidth<=SystemParameters.WorkArea.Width&&owner.Width>=Math.Min(width,SystemParameters.WorkArea.Width)-1,"At 150 % text size the window and its content grow, at most to the work area");
            var about=new AboutWindow("light",new AppSettings());Hidden(about,owner);Require(TextSize.Of(about)==1.5,"New windows open in the text size of Windows");about.Close();
        }finally{TextSize.Forced=null;TextSize.RefreshAll();await Idle(owner);}
        if(TextSize.Scale==1)Require(((FrameworkElement)owner.Content).LayoutTransform.Value.IsIdentity,"Back to 100 %");
    }
}
