using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;
using System.Globalization;
namespace TkaScribe;
internal static class Iconography
{
    // tka 1.6.21: the shared set of 88 symbols (design spec 1.9.0) (assets/palette, unchanged files). At rest the outline, filled only while a toggle is on.
    // Finish / Enter (0.12.9.17, dictation window) is the app's own shape: a return arrow, down and to the left.
    const string Enter="",EnterShape="M 19 5 L 19 11 Q 19 14 16 14 L 5 14 M 9 10 L 5 14 L 9 18";
    static readonly Dictionary<string,string> Palette=new(){["\uE720"]="microphone",["\uE765"]="keyboard",["\uE81C"]="history",["\uE7F4"]="device-monitor",["\uE897"]="help",["\uE768"]="play",["\uE769"]="pause",["\uE71A"]="stop",["\uE8C8"]="copy",["\uE8B7"]="folder-open",["\uE8F1"]="database-folder",["\uE721"]="search",["\uE713"]="settings",["\uE711"]="close",["\uE76C"]="chevron-right",["\uE70D"]="chevron-down",["\uE73E"]="check",["\uE8A5"]="sidebar-summary",["\uE8AA"]="transcribe-files",["\uE8AB"]="speakers",["\uE8E7"]="font-size-down",["\uE8E8"]="font-size-up",["\uE712"]="more",["\uE164"]="translate",["\uE7E8"]="power-exit",["\uE74D"]="trash-clear",["\uE70F"]="edit"};
    static readonly Dictionary<string,Geometry> loaded=new();
    static Geometry Load(string name,bool filled){
        string file=(filled?"filled/":"")+name;if(loaded.TryGetValue(file,out var known))return known;
        using var input=Application.GetResourceStream(new Uri($"pack://application:,,,/assets/palette/{file}.svg")).Stream;
        var group=new GeometryGroup{FillRule=FillRule.EvenOdd};
        foreach(var path in XDocument.Load(input).Root!.Elements().Where(e=>e.Name.LocalName=="path"))group.Children.Add(Geometry.Parse(path.Attribute("d")!.Value));
        if(group.Children.Count==0)throw new InvalidDataException("Empty palette symbol: "+file);
        group.Freeze();return loaded[file]=group;
    }
    internal static FrameworkElement Create(string glyph,double size=20){
        // The supplied 24 x 24 viewBox and its optical alignment stay; path bounds are not re-centred.
        var canvas=new Canvas{Width=24,Height=24};System.Windows.Shapes.Path path;
        if(Palette.TryGetValue(glyph,out var name)){path=new(){Data=Load(name,false)};path.SetBinding(Shape.FillProperty,Foreground());}
        else if(glyph==Enter){path=new(){Data=Geometry.Parse(EnterShape),StrokeThickness=1.75,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};path.SetBinding(Shape.StrokeProperty,Foreground());}
        else throw new ArgumentException("Unknown toolbar icon",nameof(glyph));
        canvas.Children.Add(path);
        return new Viewbox{Tag=name,Width=size,Height=size,Margin=new Thickness(size==20?-3:0),Child=canvas,Stretch=Stretch.Uniform,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    // Filled while the toggle is on, outline while it is off (tka 1.6.21, chapter 8).
    internal static void Fill(FrameworkElement symbol,bool on){if(symbol is Viewbox{Tag:string name,Child:Canvas canvas}&&canvas.Children[0] is System.Windows.Shapes.Path path)path.Data=Load(name,on);}
    static System.Windows.Data.Binding Foreground()=>new("Foreground"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Button),1)};
    // The logo follows the colour scheme: same geometry, A = blue/orange, B = black/grey (light or dark version), C = petrol/amber.
    // tka 1.6.0 (user decision 2026-12-07): no container, transparent background, exactly two colours (primary + accent), radius 6 like the panels/windows inside the app.
    // dictating: the two colours swap (bars in the accent colour, accent square in the primary colour), so the running dictation stands out without new colours.
    internal static DrawingImage Logo(string? scheme=null,bool dictating=false,bool? dark=null){
        using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/assets/"+AppTheme.LogoFile(scheme??AppTheme.Scheme,dark??AppTheme.IsDark)+".svg")).Stream;
        var svg=XDocument.Load(stream);var group=new DrawingGroup();
        var fills=svg.Root!.Elements().Select(e=>e.Attribute("fill")?.Value).Where(v=>v!=null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach(var e in svg.Root!.Elements()){
            double Number(string name)=>double.Parse(e.Attribute(name)?.Value??"0",CultureInfo.InvariantCulture);
            Geometry? shape=e.Name.LocalName switch{
                "rect"=>new RectangleGeometry(new Rect(Number("x"),Number("y"),Number("width"),Number("height")),Number("rx"),Number("rx")),
                "circle"=>new EllipseGeometry(new Point(Number("cx"),Number("cy")),Number("r"),Number("r")),_=>null};
            if(shape==null)continue;
            string fill=e.Attribute("fill")!.Value;
            if(dictating&&fills.Count==2)fill=fills[fills.FindIndex(f=>string.Equals(f,fill,StringComparison.OrdinalIgnoreCase))==0?1:0]!;
            group.Children.Add(new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString(fill)),null,shape));
        }
        return new DrawingImage(group);
    }
    internal static System.Windows.Media.Imaging.BitmapSource Bitmap(DrawingImage image,int size){
        var visual=new DrawingVisual();using(var d=visual.RenderOpen())d.DrawImage(image,new Rect(0,0,size,size));
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
}
