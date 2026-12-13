using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
namespace TkaScribe;

// Small question for the topic suffix. Before a start from the tray menu or the taskbar list (next to the taskbar): which topic suffix
// should the recording get? Enter continues (an empty field means no suffix), Esc cancels the start. After Stop of a recording that was
// saved without a suffix (centred over the main window): add one now? Enter renames the folders and files, Esc or an empty field keeps them.
internal sealed class TopicPromptWindow : Window
{
    readonly TextBox box=new(){Name="TopicPromptText",MaxLength=60,Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,2,6,2)};
    readonly TextBlock title=new(){FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8),TextWrapping=TextWrapping.Wrap},hint=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
    bool done;
    // null = cancelled; "" = no topic suffix.
    internal string? Result {get;private set;}
    internal string Text=>box.Text;internal string Question=>title.Text;internal string Hint=>hint.Text;
    internal TopicPromptWindow(string current,string theme,bool afterStop=false){
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=true;Width=380;SizeToContent=SizeToContent.Height;Title="Topic suffix · tka-Scribe";WindowStartupLocation=afterStop?WindowStartupLocation.CenterOwner:WindowStartupLocation.Manual;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var card=new Border{BorderThickness=new Thickness(1),Padding=new Thickness(14,12,14,12)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Accent");
        var panel=new StackPanel();card.Child=panel;Content=card;
        title.Text=afterStop?"Add a topic suffix to this recording?":"Topic suffix for this recording?";panel.Children.Add(title);
        box.Text=current;System.Windows.Automation.AutomationProperties.SetName(box,"Topic suffix, appended to the file names");panel.Children.Add(box);
        hint.Text=afterStop?"Enter to add it to the folder and file names · Esc or an empty field keeps the names":"Enter to continue · leave empty to use no topic suffix · Esc to cancel";AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");panel.Children.Add(hint);
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){Accept();e.Handled=true;}else if(e.Key==Key.Escape){Cancel();e.Handled=true;}};
        if(!afterStop)SourceInitialized+=(_,_)=>PlaceNearTaskbar();
        Loaded+=(_,_)=>{Activate();box.Focus();box.SelectAll();};
        Closed+=(_,_)=>done=true;
    }
    internal void Accept(){if(done)return;done=true;Result=box.Text.Trim();Close();}
    internal void Cancel(){if(done)return;done=true;Result=null;Close();}
    // Next to the taskbar: the corner of the work area that is nearest to where the menu was used.
    void PlaceNearTaskbar(){
        try{
            var cursor=System.Windows.Forms.Cursor.Position;var work=WindowPlacement.WorkAreaAt(cursor.X,cursor.Y);if(work==null)return;
            double scale=System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;var (x,y)=WindowPlacement.Corner(work.Value,cursor.X,cursor.Y,(int)Math.Round(Width*scale),(int)Math.Round(Math.Max(140,ActualHeight)*scale));
            WindowPlacement.MoveTo(new System.Windows.Interop.WindowInteropHelper(this).Handle,x,y);
        }catch(Exception fault){Faults.Note("topic window position",fault);}
    }
    // Shows the question and waits for the answer.
    internal static Task<string?> Ask(string current,string theme,Window? owner=null,bool afterStop=false){
        var window=new TopicPromptWindow(current,theme,afterStop);if(owner!=null&&owner.IsVisible)window.Owner=owner;else window.WindowStartupLocation=afterStop?WindowStartupLocation.CenterScreen:window.WindowStartupLocation;
        var source=new TaskCompletionSource<string?>();window.Closed+=(_,_)=>source.TrySetResult(window.Result);window.Show();return source.Task;
    }
}
