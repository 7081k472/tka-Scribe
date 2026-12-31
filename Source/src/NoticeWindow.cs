using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;
internal static class NoticeWindow
{
    public static void Show(Window owner,string message,string title){
        var window=new Window{Owner=owner,Title=title,Width=Math.Min(440,SystemParameters.WorkArea.Width*.9),SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.9,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(window,AppTheme.Mode(owner));
        var root=new StackPanel{Margin=new Thickness(24)};window.Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");var heading=new TextBlock{Text=Localization.IsGerman?title:Titles.Case(title),FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,16)};root.Children.Add(heading);
        root.Children.Add(new ScrollViewer{MaxHeight=SystemParameters.WorkArea.Height*.6,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,FontSize=14}});
        var close=new Button{Content="OK",IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};close.SetResourceReference(FrameworkElement.StyleProperty,"PrimaryButton");close.Click+=(_,_)=>window.Close();root.Children.Add(close);window.ShowDialog();
    }
}
