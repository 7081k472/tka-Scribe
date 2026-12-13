using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace TkaScribe;

// Flow diagrams for the manual (0.12.3), drawn with the app's own theme colours and fonts and captured like the screenshots
// (--ui-preview <png> --diagram meeting|dictation|speakers). Boxes: sources and results on a card, the work of the local models tinted.
internal static class ManualDiagrams
{
    // 0.15.0.1: shorter German texts where the translation does not fit the fixed boxes
    static string D(string english,string german)=>Localization.IsGerman?german:english;
    internal static readonly string[] Names=["meeting","dictation","speakers"];
    sealed record Node(string Id,double X,double Y,double W,string Title,string Text,bool Model=false,double H=64);
    sealed record Edge(string From,string To,string Label="");
    internal static Window Preview(string name,string theme){
        var window=new Window{Title="tka-Scribe diagram",SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,FontFamily=AppTheme.UiFont};
        window.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(window,theme);
        window.Content=Build(name);return window;
    }
    internal static FrameworkElement Build(string name){
        var (nodes,edges,width,height,caption)=name switch{
            "dictation"=>Dictation(),
            "speakers"=>Speakers(),
            _=>Meeting()};
        var canvas=new Canvas{Width=width,Height=height};
        var at=nodes.ToDictionary(n=>n.Id);
        foreach(var e in edges)Arrow(canvas,at[e.From],at[e.To],e.Label);
        foreach(var n in nodes)canvas.Children.Add(Box(n));
        var note=new TextBlock{Text=caption,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0),MaxWidth=width};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");
        var stack=new StackPanel();stack.Children.Add(canvas);stack.Children.Add(note);
        var frame=new Border{Name="ManualDiagram",Child=stack,Padding=new Thickness(24,22,24,18),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8)};AppTheme.Bind(frame,Border.BackgroundProperty,"Card");AppTheme.Bind(frame,Border.BorderBrushProperty,"Line");
        return frame;
    }
    static Border Box(Node n){
        var title=new TextBlock{Text=n.Title,FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};AppTheme.Bind(title,TextBlock.ForegroundProperty,n.Model?"Accent":"Ink");
        var text=new TextBlock{Text=n.Text,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};AppTheme.Bind(text,TextBlock.ForegroundProperty,"Muted");
        var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};body.Children.Add(title);if(n.Text.Length>0)body.Children.Add(text);
        var box=new Border{Width=n.W,Height=n.H,Child=body,Padding=new Thickness(12,2,10,2),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(n.Model?1.5:1)};
        AppTheme.Bind(box,Border.BackgroundProperty,n.Model?"Selection":"Card");AppTheme.Bind(box,Border.BorderBrushProperty,n.Model?"Accent":"Strong");
        Canvas.SetLeft(box,n.X);Canvas.SetTop(box,n.Y);return box;
    }
    // Right edge of one box to the left edge of the next, with a bend in the middle when they are not level; a label above the line.
    static void Arrow(Canvas canvas,Node a,Node b,string label){
        double x1=a.X+a.W,y1=a.Y+a.H/2,x2=b.X-2,y2=b.Y+b.H/2;bool down=b.X<=a.X+a.W-1;
        var figure=new PathFigure{StartPoint=down?new Point(a.X+a.W/2,a.Y+a.H):new Point(x1,y1)};
        if(down){x2=b.X+b.W/2;y2=b.Y-2;figure.Segments.Add(new LineSegment(new Point(x2,y2),true));}
        else if(Math.Abs(y1-y2)<1)figure.Segments.Add(new LineSegment(new Point(x2,y2),true));
        else{double mid=x1+(x2-x1)/2;figure.Segments.Add(new LineSegment(new Point(mid,y1),true));figure.Segments.Add(new LineSegment(new Point(mid,y2),true));figure.Segments.Add(new LineSegment(new Point(x2,y2),true));}
        var line=new System.Windows.Shapes.Path{Data=new PathGeometry([figure]),StrokeThickness=1.6};line.SetResourceReference(Shape.StrokeProperty,"Muted");canvas.Children.Add(line);
        var head=new Polygon{Points=down?new PointCollection{new Point(x2-5,y2-8),new Point(x2+5,y2-8),new Point(x2,y2)}:new PointCollection{new Point(x2-8,y2-5),new Point(x2-8,y2+5),new Point(x2,y2)}};head.SetResourceReference(Shape.FillProperty,"Muted");canvas.Children.Add(head);
        if(label.Length>0){var t=new TextBlock{Text=label,FontSize=12,FontWeight=FontWeights.SemiBold};AppTheme.Bind(t,TextBlock.ForegroundProperty,"AttentionText");t.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double lx=down?x2+8:(Math.Abs(y1-y2)<1?x1+(x2-x1-t.DesiredSize.Width)/2:x1+(x2-x1)/2+6),ly=down?(a.Y+a.H+y2)/2-t.DesiredSize.Height/2:y2-t.DesiredSize.Height-3;Canvas.SetLeft(t,lx);Canvas.SetTop(t,ly);canvas.Children.Add(t);}
    }
    static (Node[],Edge[],double,double,string) Meeting()=>(
        [new("mic",0,20,170,"Microphone","your voice"),new("pc",0,124,170,"Computer audio","Teams, Zoom, videos"),
         new("asr",230,72,200,"Transcription","local model: Parakeet, Nemotron or Whisper",true),
         new("tx",490,72,180,"Transcript","live, with times and speakers"),
         new("sum",730,0,190,D("Meeting Summary","Zusammenfassung"),D("summary model, every few minutes","alle paar Minuten"),true),new("tr",730,86,190,"Translation","TranslateGemma, second column",true),new("files",730,172,190,"Files",D("transcript, MP3, summary, screens","Transkript, MP3, Bilder …"))],
        [new("mic","asr"),new("pc","asr"),new("asr","tx"),new("tx","sum"),new("tx","tr"),new("tx","files")],
        920,236,"Everything runs on this computer. The internet is only used to download models; audio, text and images never leave it.");
    static (Node[],Edge[],double,double,string) Dictation()=>(
        [new("key",0,70,150,"Shortcut","Ctrl+Alt+Space (hold or press)"),
         new("speak",200,70,160,"Speak","the pill shows level and text"),
         new("asr",410,70,160,"Recognition","the same local model",true),
         new("paste",630,0,150,"⏎ Paste","as spoken, optionally corrected"),new("menu",630,140,150,"✎ Choose a prompt","or the prompt shortcut"),
         new("rewrite",830,140,160,"Rewrite",D("summary model, progress bar, then 3 · 2 · 1","Modell schreibt, dann 3 · 2 · 1"),true),
         new("app",1040,70,150,"Your program",D("text pasted where the cursor is","Text am Cursor"))],
        [new("key","speak"),new("speak","asr"),new("asr","paste"),new("asr","menu"),new("menu","rewrite"),new("paste","app"),new("rewrite","app")],
        1190,204,"✕ or Esc cancels at any point. Every dictation is kept in the history with its audio, so it can be pasted or rewritten again later.");
    static (Node[],Edge[],double,double,string) Speakers()=>(
        [new("para",0,30,160,"A paragraph","a few seconds of one voice"),
         new("print",210,30,170,"Voice print","256 numbers from the speaker model",true),
         new("meeting",430,0,190,"This meeting","grouped into Speaker 1, 2, 3 …",true),new("known",430,90,190,"Known voices","similar voice → grey name",true),
         new("you",670,45,170,"You confirm ✓","or type a name"),
         new("learn",890,45,170,"Learned","after Stop; check it in Settings › Speakers")],
        [new("para","print"),new("print","meeting"),new("print","known"),new("meeting","you"),new("known","you"),new("you","learn")],
        1060,156,"Names are only suggested, never filled in silently. Every saved transcript and summary notes that speaker recognition is experimental.");
}
