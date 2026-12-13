using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
namespace TkaScribe;
internal sealed class FinishingOverlay : Border
{
    readonly TextBlock detail=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,12)};
    internal readonly Button CancelExit=new(){Content="Cancel & exit",HorizontalAlignment=HorizontalAlignment.Right};
    public FinishingOverlay(Action cancel){
        Visibility=Visibility.Collapsed;AppTheme.Bind(this,BackgroundProperty,"Bg");Padding=new Thickness(24);
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="Finishing",FontSize=20,FontWeight=FontWeights.SemiBold});var progress=new ProgressBar{IsIndeterminate=true,Height=4,Margin=new Thickness(0,16,0,0)};AppTheme.Bind(progress,Control.ForegroundProperty,"Accent");AppTheme.Bind(progress,Control.BackgroundProperty,"Control");body.Children.Add(progress);body.Children.Add(detail);
        body.Children.Add(new TextBlock{Text="The app will close when all work is saved. Cancel & exit stops immediately; unfinished text, audio conversion or summaries may be lost.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,16)});body.Children.Add(CancelExit);CancelExit.Click+=(_,_)=>cancel();
        var card=new Border{Child=body,Padding=new Thickness(24),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),MaxWidth=420,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(card,BackgroundProperty,"Card");AppTheme.Bind(card,BorderBrushProperty,"Line");AppTheme.Bind(CancelExit,Button.ForegroundProperty,"Error");AppTheme.Bind(card,TextElement.ForegroundProperty,"Ink");Child=card;
    }
    public void Update(string text)=>detail.Text=text;
    internal string Details=>detail.Text;
}
