using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
namespace TkaScribe;

// Small rotating arc shown at the start of a status line while something is being processed in that column.
// It is collapsed (and its animation removed) when idle, so it costs nothing while nothing runs.
internal sealed class Spinner : FrameworkElement
{
    readonly System.Windows.Shapes.Path arc=new(){StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Data=Geometry.Parse("M 7 1.5 A 5.5 5.5 0 1 1 1.5 7"),Width=14,Height=14,Stretch=Stretch.None};
    readonly RotateTransform rotation=new(0,7,7);
    readonly System.Windows.Controls.Grid host=new(){Width=14,Height=14};
    bool active;
    internal Spinner(){
        Visibility=Visibility.Collapsed;Width=14;Height=14;Margin=new Thickness(0,0,6,0);VerticalAlignment=VerticalAlignment.Center;IsHitTestVisible=false;
        arc.RenderTransform=rotation;AppTheme.Bind(arc,Shape.StrokeProperty,"Accent");host.Children.Add(arc);AddVisualChild(host);
        AutomationProperties.SetAutomationId(this,"ActivitySpinner");AutomationProperties.SetName(this,"Working");
    }
    protected override int VisualChildrenCount=>1;
    protected override Visual GetVisualChild(int index)=>host;
    protected override Size MeasureOverride(Size availableSize){host.Measure(new Size(14,14));return new Size(14,14);}
    protected override Size ArrangeOverride(Size finalSize){host.Arrange(new Rect(0,0,14,14));return new Size(14,14);}
    internal bool Active {
        get=>active;
        set{
            if(active==value)return;active=value;
            if(value){Visibility=Visibility.Visible;rotation.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(.9)){RepeatBehavior=RepeatBehavior.Forever});}
            else{rotation.BeginAnimation(RotateTransform.AngleProperty,null);rotation.Angle=0;Visibility=Visibility.Collapsed;}
        }
    }
}
