using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// The audio visualizer of tka-Scribe: a fine voice line that swings with the loudness, both ends fading out, over seven pale bars that show the
// frequency bands of Spectrum.Measure. The same for microphone and computer audio in the main window and in the dictation window (user
// decisions 2026-12-23, sketch "A1"). It draws with every picture of the display (at most about 60 a second), only while it is visible and there
// is something to show; without Windows animations the line does not travel, only the heights follow the sound.
internal sealed class LevelMeter : FrameworkElement
{
    internal const int Bands=7;internal const double LineWidth=62,LineHeight=24,CalmLevel=.22,BarStrength=.42;
    const double FadePart=.32,BarWidth=3,BarFirst=7.4,BarStep=7.87;
    // User decision 2026-12-23 ("Glocke"): the bars form a bell, full height only in the middle, smaller and paler towards both ends. A little stronger since 0.15.4.1 (.30 before), still well below the line.
    internal static double Bell(int band)=>Math.Pow(Math.Sin(Math.PI*(BarFirst+band*BarStep)/LineWidth),1.5);
    // Higher bands of speech are weaker: raised so that every bar has its share.
    static readonly double[] Tilt=[1.05,.95,1,1.05,1.25,1.45,1.8];
    static readonly DependencyProperty StrokeProperty=DependencyProperty.Register("Stroke",typeof(Brush),typeof(LevelMeter),new PropertyMetadata(null,(d,_)=>((LevelMeter)d).Recolor()));
    readonly DrawingVisual line=new();readonly float[] levels=new float[Bands];readonly double[] bars=new double[Bands];long lastSet,lastStep;double phase,floor=.1,peak=UsualPeak;bool calm,running;Pen? main,second;readonly Brush[] pale=new Brush[Bands];
    internal LevelMeter(){
        Width=LineWidth;Height=LineHeight;VerticalAlignment=VerticalAlignment.Center;IsHitTestVisible=false;AddVisualChild(line);AppTheme.Bind(this,StrokeProperty,"Accent");
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Wake();else Stop();};Recolor();
    }
    protected override int VisualChildrenCount=>1;protected override Visual GetVisualChild(int index)=>line;
    internal static bool Animated=>SystemParameters.ClientAreaAnimation;
    internal IReadOnlyList<float> Levels=>levels;
    // Where the newest levels are read for every picture (main window); without it they come with Set.
    internal Func<IReadOnlyList<float>>? Live;
    // 0 flat … 1 full height. Swell follows more slowly: it drives the travel of the line.
    internal double Amplitude{get;private set;}
    internal double Swell{get;private set;}
    internal double Bar(int band)=>bars[band];
    internal bool Running=>running;
    // Design previews: the level stays as it is.
    internal bool Hold;
    // After Stop the line runs small and even while the text is computed.
    internal bool Calm{get=>calm;set{if(calm==value)return;calm=value;Wake();}}
    // New band levels (0…1) from the capture.
    internal void Set(IReadOnlyList<float> bands){Take(bands);lastSet=Clock.Ns;Wake();}
    void Take(IReadOnlyList<float> bands){for(int i=0;i<Bands&&i<bands.Count;i++)levels[i]=Math.Clamp(bands[i],0,1);}
    internal void Clear(){Array.Clear(levels);Array.Clear(bars);calm=false;Amplitude=Swell=0;Stop();Draw();}
    internal void Settle(bool calmly){Array.Clear(levels);Calm=calmly;Wake();}
    internal static double Loudness(IReadOnlyList<float> bands)=>Math.Clamp(.55*bands.Max()+.45*bands.Average(),0,1);
    // The levels are logarithmic: speech lies between about 0.1 and 0.55, so shown as they are the line hardly moved while speaking (measured
    // 2026-12-23). The range between the quiet of the room (floor) and the loudest of the last seconds (peak) fills the whole height instead.
    const double UsualPeak=.46,LowestPeak=.34;
    double Spread(double level)=>Math.Pow(Math.Clamp((level-floor-.03)/Math.Max(.12,peak-floor-.03),0,1),1.25);
    static bool Quiet(double value)=>value<.012;
    bool Idle=>!calm&&Quiet(Loudness(levels));
    void Wake(){if(running||!IsVisible||Idle&&Quiet(Amplitude))return;lastStep=Clock.Ns;running=true;CompositionTarget.Rendering+=Step;}
    void Stop(){if(!running)return;running=false;CompositionTarget.Rendering-=Step;}
    void Step(object? sender,EventArgs e){
        long now=Clock.Ns;double dt=(now-lastStep)/1e9;if(dt<.012)return; // displays with more than 60 pictures a second
        lastStep=now;if(Live!=null)Take(Live());
        else if(!Hold&&now-lastSet>250_000_000)for(int i=0;i<Bands;i++)levels[i]*=(float)Math.Pow(.75,dt/.1); // no new level for a quarter second: the line sinks
        Advance(Math.Min(dt,.1));
        bool rest=Idle&&Quiet(Amplitude)&&Quiet(Swell)&&bars.All(Quiet);if(rest){Amplitude=Swell=0;Array.Clear(bars);Stop();}
        if(rest||Window.GetWindow(this)?.WindowState!=WindowState.Minimized)Draw();
    }
    // One step of time: up at once, down a little slower, so that every syllable is seen and nothing flickers.
    internal void Advance(double dt){
        double loud=Loudness(levels);
        floor=Math.Clamp(loud<floor?floor+(loud-floor)*Ease(dt,.3):floor+dt*.015,.02,.24);
        peak=Math.Clamp(loud>peak?peak+(loud-peak)*Ease(dt,.05):peak+(Math.Min(peak,UsualPeak)-peak)*Ease(dt,3)-(loud>floor+.08?dt*.02:0),LowestPeak,1);
        double want=calm?CalmLevel:Spread(loud);
        Amplitude+=(want-Amplitude)*Ease(dt,want>Amplitude?.04:.08);Swell+=(want-Swell)*Ease(dt,.14);
        for(int i=0;i<Bands;i++){double to=calm?0:Spread(Math.Min(1,levels[i]*Tilt[i]*.92));bars[i]+=(to-bars[i])*Ease(dt,to>bars[i]?.035:.13);}
        if(Animated)phase+=dt*(2.5+Swell*4);
    }
    static double Ease(double dt,double time)=>1-Math.Exp(-dt/time);
    // Colours with the soft ends; made again only when the scheme changes.
    void Recolor(){
        if(GetValue(StrokeProperty) is SolidColorBrush brush){
            Brush Ends(double strength){
                var g=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(0,0),EndPoint=new Point(LineWidth,0)};
                for(int i=0;i<=20;i++){double v=Math.Min(1,Math.Min(i,20-i)/20.0/FadePart);v=v*v*(3-2*v);g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255*strength*v),brush.Color.R,brush.Color.G,brush.Color.B),i/20.0));}
                g.Freeze();return g;
            }
            Pen Fine(Brush b,double width){var pen=new Pen(b,width){LineJoin=PenLineJoin.Round};pen.Freeze();return pen;}
            main=Fine(Ends(1),1.4);second=Fine(Ends(.45),1);
            for(int i=0;i<Bands;i++){var b=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*BarStrength*(.3+.7*Bell(i))),brush.Color.R,brush.Color.G,brush.Color.B));b.Freeze();pale[i]=b;}
        }
        Draw();
    }
    void Draw(){
        using(var dc=line.RenderOpen())if(main!=null){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,LineWidth,LineHeight));
            for(int i=0;i<Bands;i++){if(Quiet(bars[i]))continue;double h=BarHeight(i);dc.DrawRoundedRectangle(pale[i],null,new Rect(BarFirst+i*BarStep-BarWidth/2,(LineHeight-h)/2,BarWidth,h),1.5,1.5);}
            dc.DrawGeometry(null,second,Wave(7.5,.16,phase+1.5));dc.DrawGeometry(null,main,Wave(10.5,.23,phase*1.6));
        }
    }
    internal double BarHeight(int band)=>2+20*Bell(band)*bars[band];
    Geometry Wave(double height,double density,double shift){
        var points=new List<Point>();for(double x=0;x<=LineWidth;x+=1.25)points.Add(new Point(x,LineHeight/2+Math.Sin(Math.PI*x/LineWidth)*Amplitude*height*Math.Sin(x*density-shift)));
        var shape=new StreamGeometry();using(var g=shape.Open()){g.BeginFigure(points[0],false,false);g.PolyLineTo(points.Skip(1).ToArray(),true,true);}shape.Freeze();return shape;
    }
}

// The running text of the dictation window in one line (0.15.2.2, user decision 2026-12-23): new words fade in and rise a few pixels, older
// ones glide out on the left behind a soft edge, so the newest words are always readable. Words that stay the same do not move again when the
// recognizer corrects later ones. Without Windows animations everything is in place at once.
internal sealed class WordLine : FrameworkElement
{
    const int Kept=30;const double Fade=.45,Rise=5,Edge=28,Size=14;
    static readonly DependencyProperty InkProperty=DependencyProperty.Register("Ink",typeof(Brush),typeof(WordLine),new PropertyMetadata(null,(d,_)=>((WordLine)d).Restyle()));
    sealed class Word{internal string Text="";internal FormattedText Shape=null!;internal double X,Born;}
    readonly DrawingVisual line=new();List<Word> words=new();int dropped;double offset;long last;bool running;
    static readonly LinearGradientBrush soft=Soft();
    static LinearGradientBrush Soft(){var b=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(0,0),EndPoint=new Point(Edge,0),GradientStops={new(Colors.Transparent,0),new(Colors.Black,1)}};b.Freeze();return b;}
    internal WordLine(){
        ClipToBounds=true;VerticalAlignment=VerticalAlignment.Center;AddVisualChild(line);AppTheme.Bind(this,InkProperty,"Ink");
        SizeChanged+=(_,_)=>{offset=Goal;Draw();Wake();};IsVisibleChanged+=(_,_)=>{if(IsVisible)Wake();else Stop();};
    }
    protected override int VisualChildrenCount=>1;protected override Visual GetVisualChild(int index)=>line;
    protected override Size MeasureOverride(Size available)=>new(0,20);
    static double Now=>Clock.Ns/1e9;
    double End=>words.Count==0?0:words[^1].X+words[^1].Shape.Width;
    double Goal=>words.Count==0?0:Math.Max(words[0].X,End-ActualWidth);
    internal string Shown=>string.Join(" ",words.Select(w=>w.Text));
    // Tests: every word is fully there and the last one lies inside the line.
    internal bool Settled=>words.All(w=>Now>=w.Born+Fade)&&Math.Abs(offset-Goal)<.5;
    internal bool LastWordInside=>words.Count==0||End-offset<=ActualWidth+.6;
    internal int Fresh=>words.Count(w=>Now<w.Born+Fade);
    internal void Set(string value){
        var all=value.Split(' ',StringSplitOptions.RemoveEmptyEntries);int from=Math.Max(0,all.Length-Kept);bool moving=LevelMeter.Animated&&IsVisible;
        var next=new List<Word>();int fresh=0;Word? Old(int i)=>i>=dropped&&i-dropped<words.Count?words[i-dropped]:null;
        double x=Old(from)?.X??(from>dropped?End+Space:0);if(from==0)x=0;bool kept=false;
        for(int i=from;i<all.Length;i++){
            Word word;if(Old(i) is {} old&&old.Text==all[i]){word=old;kept=true;}else word=new Word{Text=all[i],Shape=Shape(all[i]),Born=moving?Now+Math.Min(fresh++,6)*.07:Now-Fade};
            word.X=x;x+=word.Shape.Width+Space;next.Add(word);
        }
        words=next;dropped=from;if(!moving||!kept)offset=Goal;Wake();if(!running)Draw();
    }
    double Space=>Size*.28;
    FormattedText Shape(string text)=>new(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface(AppTheme.UiFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),Size,GetValue(InkProperty) as Brush??Brushes.Gray,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    void Restyle(){foreach(var word in words)word.Shape=Shape(word.Text);Draw();}
    void Wake(){if(running||!IsVisible||words.Count==0)return;if(Settled){offset=Goal;Draw();return;}running=true;last=Clock.Ns;CompositionTarget.Rendering+=Step;}
    void Stop(){if(!running)return;running=false;CompositionTarget.Rendering-=Step;}
    void Step(object? sender,EventArgs e){
        long now=Clock.Ns;double dt=Math.Clamp((now-last)/1e9,0,.1);last=now;double goal=Goal;
        offset+=(goal-offset)*Math.Min(1,dt*8);if(Settled||!LevelMeter.Animated){offset=goal;Stop();}
        Draw();
    }
    void Draw(){
        double now=Now;using var dc=line.RenderOpen();
        foreach(var word in words){
            double x=word.X-offset;if(x+word.Shape.Width<0||x>ActualWidth&&ActualWidth>0)continue;
            double p=Math.Clamp((now-word.Born)/Fade,0,1);p=1-Math.Pow(1-p,3);dc.PushOpacity(p);dc.DrawText(word.Shape,new Point(x,(20-word.Shape.Height)/2+Rise*(1-p)));dc.Pop();
        }
        OpacityMask=words.Count>0&&offset>words[0].X+.5||dropped>0?soft:null;
    }
}