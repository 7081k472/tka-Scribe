using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
namespace TkaScribe;
// Design spec 1.9.0, 10.4: what can be taken back is not asked for first; the status line offers "Undo" for ten seconds (also Ctrl+Z).
internal sealed partial class MainWindow
{
    internal static TimeSpan UndoTime=TimeSpan.FromSeconds(10);
    readonly Button undoButton=new(){Name="StatusUndo",Height=20,MinHeight=0,Padding=new Thickness(6,0,6,0),Margin=new Thickness(8,0,0,0),BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed,ToolTip="Undo (Ctrl+Z)"};
    DispatcherTimer? undoTimer;Action? undo;
    internal Button UndoButton=>undoButton;
    FrameworkElement StatusRow(){
        undoButton.SetResourceReference(StyleProperty,"IconButton");AppTheme.Bind(undoButton,Control.ForegroundProperty,"AccentLabel");
        var label=new TextBlock{Text="Undo",FontSize=12,FontWeight=FontWeights.SemiBold,TextDecorations=TextDecorations.Underline};AppTheme.Bind(label,TextBlock.ForegroundProperty,"AccentLabel");
        undoButton.Content=label;AutomationProperties.SetName(undoButton,"Undo");undoButton.Click+=(_,_)=>UndoOffered();
        var row=new DockPanel{VerticalAlignment=VerticalAlignment.Bottom};DockPanel.SetDock(undoButton,Dock.Right);row.Children.Add(undoButton);row.Children.Add(status);return row;
    }
    internal void OfferUndo(string text,Action action){
        SetStatus(text);undo=action;undoButton.Visibility=Visibility.Visible;
        if(undoTimer==null){undoTimer=new();undoTimer.Tick+=(_,_)=>ForgetUndo();}undoTimer.Stop();undoTimer.Interval=UndoTime;undoTimer.Start();
    }
    void ForgetUndo(){undoTimer?.Stop();undo=null;undoButton.Visibility=Visibility.Collapsed;}
    // True when there was something to take back.
    internal bool UndoOffered(){if(undo is not {} action)return false;ForgetUndo();action();SetStatus("Restored");return true;}
}
