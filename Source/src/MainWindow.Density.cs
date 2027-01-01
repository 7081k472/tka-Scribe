using System.Windows;
using System.Windows.Controls;
namespace TkaScribe;

// 0.14.0.0 (user request 2026-12-09): a compact layout (Settings › General › Spacing; in all windows since 0.15.0.0, see Spacing) next to the normal one. It narrows the window margin,
// the padding of the cards (sources, transcript, summary) and the gaps between them, so the transcript text gets as much room as possible.
// Font sizes, control heights (30) and the header stay; only spacing changes, in steps of the 4-DIP grid.
internal sealed partial class MainWindow
{
    internal static readonly string[] Layouts=["Normal","Compact"];
    bool? compactLayout;internal bool CompactLayout=>compactLayout??settings.Layout=="Compact";
    readonly List<(FrameworkElement Element,bool Padding,Thickness Normal,Thickness Compact)> spacing=new();
    // Registers an element whose margin or padding differs between the layouts and sets the value of the current layout.
    void Dense(FrameworkElement element,bool padding,Thickness normal,Thickness compact){spacing.Add((element,padding,normal,compact));Set(element,padding,CompactLayout?compact:normal);}
    static void Set(FrameworkElement e,bool padding,Thickness value){if(!padding)e.Margin=value;else if(e is Border b)b.Padding=value;else if(e is Control c)c.Padding=value;}
    // 0.15.3.3 (user request 2026-12-25): more room for the text. The devices cannot be changed while a recording runs, so the two source cards shrink
    // to one line with the level and the name of the device; paused or stopped they open again. Beside the summary column they stay as they are: its options
    // need the height, and both text frames start level.
    sealed record SourceParts(Border Card,DockPanel Line,CheckBox Check,ComboBox List,TextBlock Device);
    readonly SourceParts?[] sourceCards=new SourceParts?[2];bool previewRecording;
    internal bool SourcesFolded {get;private set;}
    Action? alignSummary;
    void FoldSources(){
        if(sourceCards[1]==null)return;bool fold=(!flow.CanStart||previewRecording)&&!drawerOpen;SourcesFolded=fold;
        foreach(var s in sourceCards){
            var chosen=s!.List.SelectedItem as AudioDevice;string name=chosen?.Name??"";s.Device.Text=chosen is {Id:null}?"Default":name;s.Device.ToolTip=name.Length>0?name:null; // the short word fits beside "Computer audio" in the narrowest window
            s.Device.Visibility=fold&&s.Check.IsChecked==true?Visibility.Visible:Visibility.Collapsed;s.List.Visibility=fold?Visibility.Collapsed:Visibility.Visible;
            s.Line.Margin=new Thickness(0,0,0,fold?0:4);
            s.Card.Padding=fold?CompactLayout?new Thickness(12,4,12,4):new Thickness(16,6,16,6):CompactLayout?new Thickness(12,8,12,8):new Thickness(16);
        }
        alignSummary?.Invoke();
    }
    // The transcript frame's padding; the translation shade reaches to the frame edge through it.
    internal double ShellPadding=>CompactLayout?CompactShell:NormalShell;
    internal const double NormalShell=16,CompactShell=8;
    internal void ApplyDensity(bool? compact=null){
        compactLayout=compact??settings.Layout=="Compact";Spacing.Set(CompactLayout);
        foreach(var (element,padding,normal,small) in spacing)Set(element,padding,CompactLayout?small:normal);FoldSources();
        summaryPane.Density(CompactLayout);addInfoPane.Side=ShellPadding;addInfoPane.FieldHeight=CompactLayout?AdditionalInfoPane.CompactField:AdditionalInfoPane.NormalField;alignSummary?.Invoke();placeShade?.Invoke();
    }
}
