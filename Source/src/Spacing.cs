using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Threading;
namespace TkaScribe;

// tka 1.6.21, chapter 5.1: spacing "Normal" or "Compact" in all windows. Compact narrows gaps and list rows only; font sizes, icons, buttons,
// fields, chips, tool groups, the header and radii stay. The main window keeps its own values (MainWindow.Density, user request 2026-12-09).
internal static class Spacing
{
    internal static bool Compact {get;private set;}
    internal static double Row=>Compact?26:30;
    internal static double TextLine=>Compact?19:21;
    static readonly Dictionary<double,double> Steps=new(){[4]=3,[6]=4,[8]=5,[10]=8,[12]=8,[16]=12,[20]=14,[24]=16};
    internal static double Map(double gap)=>Steps.TryGetValue(gap,out double small)?small:gap;
    internal static Thickness Map(Thickness t)=>new(Map(t.Left),Map(t.Top),Map(t.Right),Map(t.Bottom));
    static readonly List<WeakReference<Window>> windows=new();
    // What was set on an element (normal value, value in force); a value set by other code in between becomes the new normal one.
    sealed class Kept{internal Thickness Margin,ShownMargin,Padding,ShownPadding;}
    static readonly ConditionalWeakTable<FrameworkElement,Kept> kept=new();
    // Called for every window by AppTheme.Apply.
    internal static void Attach(Window window){
        Resources(window);
        if(windows.Any(w=>w.TryGetTarget(out var known)&&ReferenceEquals(known,window)))return;
        windows.RemoveAll(w=>!w.TryGetTarget(out _));windows.Add(new(window));
        if(window is MainWindow)return;
        window.Loaded+=(_,_)=>Refresh(window);
        // pages and rows that are built after a click
        window.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,_)=>{if(Compact)window.Dispatcher.BeginInvoke(new Action(()=>Refresh(window)),DispatcherPriority.Loaded);}),true);
    }
    internal static void Set(bool compact){
        if(Compact==compact)return;Compact=compact;
        foreach(var reference in windows.ToArray())if(reference.TryGetTarget(out var window)&&window.Dispatcher.CheckAccess()){Resources(window);if(window is not MainWindow)Refresh(window);}
    }
    static void Resources(Window window){window.Resources["RowMin"]=Row;window.Resources["TextLine"]=TextLine;}
    internal static void Refresh(DependencyObject root){
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
            if(child is FrameworkElement element)Apply(element);
            if(child is not (ButtonBase or Selector or FlowDocument or TextBoxBase))Refresh(child);
        }
    }
    static void Apply(FrameworkElement element){
        bool card=element is Border{Child:Panel} border&&border.Padding.Left>=8&&border.Padding.Top>=8;
        if(!kept.TryGetValue(element,out var value)){
            if(!Compact)return;
            value=new(){Margin=element.Margin,ShownMargin=element.Margin};if(card)value.Padding=value.ShownPadding=((Border)element).Padding;kept.Add(element,value);
        }
        if(element.Margin!=value.ShownMargin)value.Margin=element.Margin;
        var margin=Compact?Map(value.Margin):value.Margin;if(element.Margin!=margin)element.Margin=margin;value.ShownMargin=margin;
        if(element is not Border box||!card&&value.Padding==default)return;
        if(box.Padding!=value.ShownPadding)value.Padding=box.Padding;
        var padding=Compact?Map(value.Padding):value.Padding;if(box.Padding!=padding)box.Padding=padding;value.ShownPadding=padding;
    }
}
