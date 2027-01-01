using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// 0.15.6.3 (user request 2026-12-31): the manual with one page per topic, contents and search on the left.
internal static class ManualTests
{
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static IEnumerable<DependencyObject> Tree(DependencyObject root){yield return root;int n=VisualTreeHelper.GetChildrenCount(root);for(int i=0;i<n;i++)foreach(var c in Tree(VisualTreeHelper.GetChild(root,i)))yield return c;}
    static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static async Task Settle(Window window){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
    internal static async Task CheckUi(ManualWindow manual){
        var groups=manual.Pages.Select(p=>p.Group).Distinct().ToArray();
        Require(manual.Pages.Count==20&&groups.Length==6&&manual.Tabs.Count==20&&manual.Current.Id=="overview"&&manual.Pages.GroupBy(p=>p.Group).Select(g=>g.Key).SequenceEqual(groups),$"The manual has 20 pages in 6 groups and opens with the overview ({manual.Pages.Count} pages, {groups.Length} groups)");
        // the active page is marked with the colours of the settings list; its document and its text belong to it
        Click(manual.Tabs["summary"]);await Settle(manual);
        Color Of(Brush b)=>((SolidColorBrush)b).Color;
        Require(manual.Current.Id=="summary"&&Of(manual.Tabs["summary"].Background)==Of((Brush)manual.FindResource("Selection"))&&AutomationProperties.GetItemStatus(manual.Tabs["summary"])=="Current page"&&Of(manual.Tabs["overview"].Background)!=Of((Brush)manual.FindResource("Selection"))&&manual.Viewer.VerticalOffset==0,"A click in the contents shows the page, marks it and starts at its top");
        foreach(var tab in manual.Tabs.Values){var label=Tree(tab).OfType<TextBlock>().First();Require(label.ActualHeight<24,$"“{label.Text}” fits on one line of the contents");}
        // back and next at the end of the page
        var steps=Tree(manual.Viewer).OfType<Button>().Where(b=>b.Name is "ManualBack" or "ManualNext").ToArray();Require(steps.Length==2,"A page ends with Back and Next");
        Click(steps.Single(b=>b.Name=="ManualNext"));await Settle(manual);Require(manual.Current.Id=="translation","Next opens the following page");
        // search: hits with their place, one click opens the page and the fold-out
        manual.Query.Text="bluetooth";await Settle(manual);var hits=manual.Results.Children.OfType<Button>().ToArray();
        Require(manual.Results.IsVisible&&!manual.Tabs["summary"].IsVisible&&hits.Length>=2,$"The search replaces the contents by its hits ({hits.Length})");
        Click(hits[0]);await Settle(manual);Require(manual.Current.Id=="faq"&&manual.Search("bluetooth")[0].Target=="faq-bluetooth","A hit opens the page it is on");
        string shown=new TextRange(manual.Viewer.Document.ContentStart,manual.Viewer.Document.ContentEnd).Text;Require(shown.Contains("reconnects by itself")&&!shown.Contains("Windows Security"),"A hit in a fold-out opens it, the others stay closed");
        manual.Query.Text="qqq xyz";await Settle(manual);Require(manual.Results.Children.Count==1&&manual.Results.Children[0] is TextBlock,"Without a hit the search says so");
        manual.Query.Clear();await Settle(manual);Require(manual.Tabs["summary"].IsVisible&&!manual.Results.IsVisible,"An empty search field shows the contents again");
        manual.Go("files-where");await Settle(manual);Require(manual.Current.Id=="files"&&manual.Viewer.VerticalOffset>100,$"A link to a section scrolls to it ({manual.Viewer.VerticalOffset:0})");
        // everything built and opened once: pictures, numbers, call-outs, cards, fold-outs
        manual.OpenAll();manual.Go("overview");await Settle(manual);
        Require(manual.ImagesInOriginalSize,"tka 1.6.12: manual images are never enlarged");
        Require(manual.WideImageCount==4&&manual.CalloutCount>=8&&manual.CardCount==4&&manual.PinCount==8&&manual.FoldCount>=50,$"The manual shows three flow diagrams and the numbered window at full width, tinted call-outs, task cards and fold-outs ({manual.WideImageCount} wide, {manual.CalloutCount} call-outs, {manual.CardCount} cards, {manual.PinCount} numbers, {manual.FoldCount} fold-outs)");
        var tasks=Tree(manual.Viewer).OfType<Button>().Where(b=>b.Name=="ManualTask").ToArray();Click(tasks[1]);await Settle(manual);Require(tasks.Length==4&&manual.Current.Id=="dictation","A task card opens its page");
        manual.Go("overview");
    }
}
