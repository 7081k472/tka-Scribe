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
    // The transcript frame's padding; the translation shade reaches to the frame edge through it.
    internal double ShellPadding=>CompactLayout?CompactShell:NormalShell;
    internal const double NormalShell=16,CompactShell=8;
    internal void ApplyDensity(bool? compact=null){
        compactLayout=compact??settings.Layout=="Compact";Spacing.Set(CompactLayout);
        foreach(var (element,padding,normal,small) in spacing)Set(element,padding,CompactLayout?small:normal);
        summaryPane.Density(CompactLayout);addInfoPane.Side=ShellPadding;addInfoPane.FieldHeight=CompactLayout?AdditionalInfoPane.CompactField:AdditionalInfoPane.NormalField;placeShade?.Invoke();
    }
}
