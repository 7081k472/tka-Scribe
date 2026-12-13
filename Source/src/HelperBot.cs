using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// Scribe Helper, the figure that opens the help chat (history: 0.12.6 pixel figure, 0.12.7 larger and walking, 0.12.7.3 rounded and
// pacing, 0.12.8 a third larger above the version).
// 0.12.8.1 (user decision 2026-12-04, design "Mini-Robo 2c"): a hard-edged pixel robot in ONE colour (the Accent token of the scheme), drawn
// on a 10 × 10 grid of 3 px pixels: a one-pixel antenna, a large head with the eyes as square holes high up, a head slightly narrower at the
// bottom, T-shaped little arms right below it, a small body and two feet. It stands on a thin line (Line token) and
//   - blinks about every 3.6 s (now and then twice), also while standing still;
//   - stands still for 30 s, then walks once, slowly (3 s for 15 px), to the other end of its line, lifting its feet in turn, bobbing by one
//     screen pixel per step and swinging its arms; there it waves with the arm on the side of a speech bubble with a "?" (2.2 s), then stands
//     for 30 s again and walks back the next time;
//   - the speech bubble is a pixel outline in the text colour (Ink: near-black in light mode, light grey in dark mode, where black would
//     not show) beside its line, its tail pointing at the figure.
// 0.12.8.2 (user request 2026-12-04): in about one rest in six (never the first, at an uneven moment) it plays one of five tricks: hop twice
// with raised arms, look left and right, wiggle its antenna, doze with rising z's, or dance with alternating arms (TrickOf, Perform).
// Without Windows animations (SystemParameters.ClientAreaAnimation off) it stands still with open eyes. The whole timeline is a pure
// function of the elapsed time (PoseAt), so tests can check it without waiting.
internal sealed class HelperBot : FrameworkElement
{
    internal readonly record struct Pose(int X,int Step,bool Walking,bool Asking,int Side,int Lid,int Wave,Trick Trick=Trick.None,int Frame=0,int Lift=0,int Turn=0,int At=0);
    // 0.12.8.2 (user request 2026-12-04): rare extra tricks while it stands still.
    // 0.12.8.4 (user choice 2026-12-04, mockup proposals 2–5): four special tricks that come much more seldom, one about every 12.5 minutes
    // (every 20th rest, in turn): stumble (trips, lies flat with closed eyes, gets up, dusts itself off), idea (a light bulb lights up at the
    // top beside its head, a short hop of joy), note (pulls a pen and scribbles a short line on its line that fades) and ball (a small ball
    // rolls in, it kicks it in an arc along the line). Turn rotates the figure in quarter turns; At is the time since the trick began (ms).
    // 0.12.8.8 (user choice 2026-12-04, mockup proposals 6–11 and 15): seven more special tricks: rain (a cloud drizzles, it opens an
    // umbrella), beam (dissolves pixel by pixel, a sparkle crosses the line, it reassembles at the other end, cheers and beams back), rope
    // (skips rope five times, cheers), fly (a fly zigzags, the eyes follow, it claps and the fly escapes), plant (waters a sprout that grows
    // into a flower and fades), plane (folds a paper plane and throws it along the line) and guitar (strums, notes float up). A special trick
    // now plays in every third rest, about every 2 minutes, all eleven in turn.
    internal enum Trick{None,Hop,LookAround,Antenna,Doze,Dance,Stumble,Idea,Note,Ball,Rain,Beam,Rope,Fly,Plant,Plane,Guitar}
    internal static readonly Trick[] Specials=[Trick.Stumble,Trick.Idea,Trick.Note,Trick.Ball,Trick.Rain,Trick.Beam,Trick.Rope,Trick.Fly,Trick.Plant,Trick.Plane,Trick.Guitar];
    internal const int SpecialEvery=3;
    static readonly string[] Figure=["....##....",".########.","##########","##..##..##","##..##..##","##########","..######..","...####...","...####...","...#..#..."];
    static readonly (int X,int Y)[] Eyes=[(2,3),(6,3)];
    // the arm on the left side; the right one is mirrored (x → 9 − x)
    static readonly (int X,int Y)[] ArmDown=[(2,7),(1,7)],ArmSwing=[(2,7),(1,8)],ArmUp=[(2,7),(1,6)];
    // 0.12.8.4 (user decision 2026-12-04, mockup variant A): a small 7 × 7 bubble at the top of the box, its tail pointing down at the head,
    // so the "?" seems to come from the figure; the line gets the space the big bubble took.
    // 0.12.8.6 (user request 2026-12-04): two pixels taller (7 × 9), with an empty row above and below the "?", so it reads better.
    static readonly string[] Speech=[".#####.","#.....#","#.###.#","#...#.#","#..##.#","#.....#","#..#..#","#.....#",".#####."];
    internal static IReadOnlyList<string> Bubble=>Speech;
    static readonly string[] Zed=["####","..#.",".#..","####"];
    static readonly string[] Bulb=[".###.","#...#","#...#",".#.#.",".###."];
    static readonly (int X,int Y)[] BulbLight=[(1,1),(2,1),(3,1),(1,2),(2,2),(3,2),(2,3)],BulbRays=[(-1,0),(5,0),(2,-1)];
    static readonly string[] Cloud=["..##.....###.",".############"],Umbrella=[".########.","##########"],Can=["####.","#####","####."],
        Guitar=[".....##","....##.","###.#..","#####..",".###..."],Music=[".##",".#.","##."];
    // 0.12.8.3 (user request 2026-12-04): the walking figure is a third smaller (2 px pixels, 20 × 20 px) so it draws less attention; the box is
    // flatter. The figure in the head of the help panel keeps 3 px pixels.
    // 0.12.8.4: the box keeps its 102 px; with the small bubble the line is 68 px and the figure walks 46 px (was 26 px).
    internal const int Pixel=2,CompactPixel=3,Grid=10,BubblePixel=2,BubbleSize=7,BubbleGap=3,LineX=BubbleGap+BubbleSize*BubblePixel,LineWidth=68,Range=LineWidth-Grid*Pixel-2;
    internal const double FigureWidth=Grid*Pixel,FigureHeight=Grid*Pixel;
    internal const double StageWidth=2*LineX+LineWidth,StageHeight=26;
    internal static readonly TimeSpan Rest=TimeSpan.FromSeconds(30),WalkTime=TimeSpan.FromSeconds(5),Settle=TimeSpan.FromMilliseconds(400),BubbleTime=TimeSpan.FromMilliseconds(2200);
    internal static TimeSpan Leg=>Rest+WalkTime+Settle+BubbleTime;
    internal static readonly TimeSpan TrickTime=TimeSpan.FromMilliseconds(2400),DozeTime=TimeSpan.FromSeconds(4);
    internal static double Length(Trick trick)=>trick switch{Trick.Doze=>DozeTime.TotalMilliseconds,Trick.Stumble=>3400,Trick.Idea=>3400,Trick.Note=>4200,Trick.Ball=>3600,
        Trick.Rain=>4600,Trick.Beam=>5600,Trick.Rope=>3600,Trick.Fly=>4200,Trick.Plant=>4800,Trick.Plane=>4000,Trick.Guitar=>4000,_=>TrickTime.TotalMilliseconds};
    // A trick plays in about one of six rests (never in the first), at an uneven moment inside it, so it stays rare and irregular.
    // Every third rest (the first after about 75 s) plays the next special trick instead.
    internal static (Trick Trick,double Start) TrickOf(long leg){
        if(leg<1)return(Trick.None,0);ulong h=unchecked((ulong)(leg+7)*0x9E3779B97F4A7C15UL);h^=h>>29;h=unchecked(h*0xBF58476D1CE4E5B9UL);h^=h>>32;
        if(leg%SpecialEvery==2)return(Specials[(leg/SpecialEvery)%Specials.Length],6000+(h>>16)%18000);
        if(h%6!=0)return(Trick.None,0);return((Trick)(1+(int)((h>>8)%5)),6000+(h>>16)%18000);
    }

    static readonly DependencyProperty FigureBrushProperty=DependencyProperty.Register(nameof(FigureBrush),typeof(Brush),typeof(HelperBot),new FrameworkPropertyMetadata(Brushes.Teal,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty LineBrushProperty=DependencyProperty.Register(nameof(LineBrush),typeof(Brush),typeof(HelperBot),new FrameworkPropertyMetadata(Brushes.LightGray,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty BubbleBrushProperty=DependencyProperty.Register(nameof(BubbleBrush),typeof(Brush),typeof(HelperBot),new FrameworkPropertyMetadata(Brushes.Black,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty BulbBrushProperty=DependencyProperty.Register(nameof(BulbBrush),typeof(Brush),typeof(HelperBot),new FrameworkPropertyMetadata(Brushes.Orange,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty MutedBrushProperty=DependencyProperty.Register(nameof(MutedBrush),typeof(Brush),typeof(HelperBot),new FrameworkPropertyMetadata(Brushes.Gray,FrameworkPropertyMetadataOptions.AffectsRender));
    internal Brush MutedBrush=>(Brush)GetValue(MutedBrushProperty);
    internal Brush FigureBrush=>(Brush)GetValue(FigureBrushProperty);internal Brush LineBrush=>(Brush)GetValue(LineBrushProperty);internal Brush BubbleBrush=>(Brush)GetValue(BubbleBrushProperty);internal Brush BulbBrush=>(Brush)GetValue(BulbBrushProperty);

    readonly bool compact,animate;readonly int px;readonly Stopwatch watch=Stopwatch.StartNew();readonly DispatcherTimer timer;Pose shown;DateTime waveUntil;
    // Tests set the time of the timeline; otherwise it is the time since the figure was made.
    internal Func<TimeSpan>? TestClock {get;set;}
    // compact: only the figure (blinking, no line, no walking), as in the head of the help panel.
    internal HelperBot(bool compact=false,bool animate=true){
        this.compact=compact;this.animate=animate;px=compact?CompactPixel:Pixel;Width=compact?Grid*CompactPixel:StageWidth;Height=compact?Grid*CompactPixel:StageHeight;SnapsToDevicePixels=true;UseLayoutRounding=true;
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
        SetResourceReference(FigureBrushProperty,"Navy"); // 0.12.9.8: scheme solid colour (same as logo and Start) in both modes
        SetResourceReference(LineBrushProperty,"Line");SetResourceReference(BubbleBrushProperty,"Ink");SetResourceReference(BulbBrushProperty,"Orange");SetResourceReference(MutedBrushProperty,"Muted"); // Orange = attention token (amber / orange)
        timer=new DispatcherTimer(TimeSpan.FromMilliseconds(50),DispatcherPriority.Background,(_,_)=>Tick(),Dispatcher){IsEnabled=false};
        if(animate){Loaded+=(_,_)=>Run();Unloaded+=(_,_)=>timer.Stop();IsVisibleChanged+=(_,_)=>Run();}
    }
    bool Animated=>animate&&SystemParameters.ClientAreaAnimation;
    void Run(){if(IsVisible&&Animated)timer.Start();else{timer.Stop();InvalidateVisual();}}
    TimeSpan Now=>TestClock?.Invoke()??(Animated?watch.Elapsed:TimeSpan.Zero);
    void Tick(){var pose=PoseAt(Now);timer.Interval=TimeSpan.FromMilliseconds(pose.Walking||pose.Asking||pose.Trick!=Trick.None?50:100);if(pose!=shown||DateTime.UtcNow<waveUntil.AddMilliseconds(100))InvalidateVisual();}

    // The timeline: rest, walk, settle, speech bubble; every leg goes the other way. Blinking runs on its own period.
    internal Pose PoseAt(TimeSpan time){
        double t=Math.Max(0,time.TotalMilliseconds),p2=(t+1000)%3600;bool twice=Math.Floor((t+1000)/3600)%3==2;int lid=p2<130||(twice&&p2>260&&p2<390)?1:0;
        if(compact)return new(0,0,false,false,1,lid,0);
        double leg=Leg.TotalMilliseconds;long n=(long)Math.Floor(t/leg);double p=t-n*leg;int side=n%2==0?1:-1;double from=side>0?0:Range;
        if(p<Rest.TotalMilliseconds){
            var (trick,start)=TrickOf(n);double length=Length(trick);
            if(trick!=Trick.None&&p>=start&&p<start+length)return Perform(new((int)from,0,false,false,side,lid,0),trick,p-start);
            return new((int)from,0,false,false,side,lid,0);
        }
        double q=p-Rest.TotalMilliseconds;
        if(q<WalkTime.TotalMilliseconds){double x=from+side*Range*q/WalkTime.TotalMilliseconds;return new((int)Math.Round(x),(int)Math.Floor(t/250)%4,true,false,side,lid,0);}
        bool asking=q>=WalkTime.TotalMilliseconds+Settle.TotalMilliseconds&&q<WalkTime.TotalMilliseconds+Settle.TotalMilliseconds+BubbleTime.TotalMilliseconds;
        return new((int)(from+side*Range),0,false,asking,side,lid,asking?(int)Math.Floor(t/300)%2:0);
    }
    // One trick at a time; f is the time since it began (ms).
    static Pose Perform(Pose rest,Trick trick,double f){
        switch(trick){
            case Trick.Hop:{if(f>=1200)return rest with{Trick=trick,Frame=2};double h=(f%600)/600;return rest with{Trick=trick,Frame=(int)(f/600),Lift=(int)Math.Round(4*4*h*(1-h))};}
            case Trick.LookAround:return rest with{Trick=trick,Frame=f<800?-1:f<1600?1:0,Lid=0};
            case Trick.Antenna:return rest with{Trick=trick,Frame=f>=2000?0:(int)(f/200)%2==0?-1:1};
            case Trick.Doze:return rest with{Trick=trick,Frame=(int)(f/1000),Lid=2};
            // falls towards the middle of its line: a quarter turn clockwise at the left end, anticlockwise at the right end
            case Trick.Stumble:{var s=rest with{Trick=trick,At=(int)f};int fall=rest.X<Range/2?1:3;
                if(f<800)return s with{Step=(int)(f/200)%4};if(f<1100)return s with{Turn=fall,Frame=1};if(f<2300)return s with{Turn=fall,Lid=1,Frame=2};
                if(f<2600)return s with{Turn=fall,Frame=3};return s with{Frame=4+(int)((f-2600)/200)%2};}
            case Trick.Idea:{int lift=f>1800&&f<2400?(int)Math.Round(6*Math.Sin((f-1800)/600*Math.PI)):0;return rest with{Trick=trick,At=(int)f,Lift=lift,Frame=f<500?0:f<900?1:f<3000?2:0};}
            case Trick.Note:return rest with{Trick=trick,At=(int)f,Frame=f<2400?1:0};
            case Trick.Ball:return rest with{Trick=trick,At=(int)f,Step=f>850&&f<1150?(rest.X<Range/2?3:1):0,Frame=f>1100&&f<2000?1:0};
            // Frame 1: the umbrella is open
            case Trick.Rain:return rest with{Trick=trick,At=(int)f,Lid=f>900&&f<1300?1:rest.Lid,Frame=f>1500&&f<3900?1:0};
            // Frame: share of the figure's pixels shown (0–100); X: there and back again, so the walk that follows starts where it should
            case Trick.Beam:{int home=rest.X,other=home<Range/2?Range:0,x=home;double shown;
                if(f<1200)shown=100-f/12;else if(f<1800)shown=0;else if(f<3000){x=other;shown=(f-1800)/12;}else if(f<3600){x=other;shown=100;}
                else if(f<4200){x=other;shown=100-(f-3600)/6;}else if(f<4600)shown=0;else if(f<5400)shown=(f-4600)/8;else shown=100;
                return rest with{Trick=trick,At=(int)f,X=x,Frame=(int)Math.Clamp(shown,0,100)};}
            // Frame 1: cheering after the last jump
            case Trick.Rope:{bool jumping=f<3000;double b=(f%600)/600;return rest with{Trick=trick,At=(int)f,Lift=jumping?(int)Math.Round(5*4*b*(1-b)):0,Frame=jumping?0:1};}
            // Frame −1/1: the eyes follow the fly; 2: the clap
            case Trick.Fly:{if(f>2500&&f<2800)return rest with{Trick=trick,At=(int)f,Frame=2,Lid=f>2550&&f<2750?1:0};
                double off=10+16*Math.Sin(f/260);return rest with{Trick=trick,At=(int)f,Frame=f<2600?(off<6?-1:off>14?1:0):0};}
            case Trick.Plant:return rest with{Trick=trick,At=(int)f,Frame=f>400&&f<2000?1:0};
            case Trick.Plane:return rest with{Trick=trick,At=(int)f,Frame=f>1100&&f<1500?1:0};
            case Trick.Guitar:{int strum=f<3600?(int)(f/250)%2:0;return rest with{Trick=trick,At=(int)f,Frame=strum,Lift=strum};}
            default:{int beat=(int)(f/300);return rest with{Trick=trick,Frame=beat%2,Lift=beat%2};}
        }
    }
    internal Pose Current=>PoseAt(Now);
    internal bool BubbleShown=>Current.Asking;internal bool Blinking=>Current.Lid>0;internal bool Walking=>Current.Walking;
    internal double FigureX=>compact?0:LineX+1+Current.X;
    internal bool Waving=>DateTime.UtcNow<waveUntil||Current.Asking;
    // A click lifts both arms for a moment.
    internal void Arms(bool up){waveUntil=up?DateTime.UtcNow.AddMilliseconds(600):DateTime.MinValue;InvalidateVisual();}

    protected override Size MeasureOverride(Size available)=>new(Width,Height);
    protected override void OnRender(DrawingContext dc){
        var pose=PoseAt(Now);shown=pose;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,Width,Height)); // the whole box takes the click
        if(!compact&&ShowLine)dc.DrawRectangle(LineBrush,null,new Rect(LineX,StageHeight-1,LineWidth,1));
        var pixels=Pixels(pose);double x0=compact?0:LineX+1+pose.X,y0=compact?0:StageHeight-1-FigureHeight-(pose.Step is 1 or 3?1:0)-pose.Lift;
        foreach(var (x,y) in pixels)dc.DrawRectangle(FigureBrush,null,new Rect(x0+x*px,y0+y*px,px,px));
        void Dot(Brush brush,double x,double y,double size=BubblePixel)=>dc.DrawRectangle(brush,null,new Rect(x,y,size,size));
        void Glyph(Brush brush,string[] rows,double x,double y,bool mirror=false){for(int r=0;r<rows.Length;r++){int w=rows[r].Length;for(int i=0;i<w;i++)if(rows[r][i]=='#')Dot(brush,x+(mirror?w-1-i:i)*BubblePixel,y+r*BubblePixel);}}
        void Thin(Brush brush,double x,double y,double w=1,double h=1){if(x>=0&&x+w<=StageWidth&&y>=0&&y+h<=StageHeight)dc.DrawRectangle(brush,null,new Rect(Math.Round(x),Math.Round(y),w,h));}
        bool left=pose.X<Range/2; // the end of the line it stands at
        int dir=left?1:-1;double inner=left?x0+FigureWidth:x0; // towards the middle of the line
        if(pose.Asking&&!compact){
            // top-aligned, beside the line on the side it walked to; the tail points down-inwards at the head
            double bx=pose.Side>0?LineX+LineWidth+BubbleGap:LineX-BubbleGap-BubbleSize*BubblePixel;Glyph(BubbleBrush,Speech,bx,0);
            foreach(var (tx,ty) in pose.Side>0?new[]{(-1,7),(-2,8)}:new[]{(BubbleSize,7),(BubbleSize+1,8)})Dot(BubbleBrush,bx+tx*BubblePixel,ty*BubblePixel);
        }
        if(!compact)switch(pose.Trick){
            case Trick.Stumble when pose.Frame==2&&pose.At%400<200||pose.Frame==4:Dot(BubbleBrush,left?x0+FigureWidth+2:x0-4,StageHeight-5);Dot(BubbleBrush,left?x0+FigureWidth+5:x0-7,StageHeight-8);break;
            case Trick.Stumble when pose.Frame is 2 or 5:Dot(BubbleBrush,left?x0+FigureWidth+4:x0-6,StageHeight-7);Dot(BubbleBrush,left?x0-4:x0+FigureWidth+2,StageHeight-5);break;
            case Trick.Idea when pose.Frame>0:{double bx=left?LineX-BubbleGap-5*BubblePixel:LineX+LineWidth+BubbleGap,by=2;bool lit=pose.Frame==2;Glyph(lit?BulbBrush:BubbleBrush,Bulb,bx,by);
                if(lit){foreach(var (i,r) in BulbLight)Dot(BulbBrush,bx+i*BubblePixel,by+r*BubblePixel);if(pose.At/200%2==1)foreach(var (i,r) in BulbRays)Dot(BulbBrush,bx+i*BubblePixel,by+r*BubblePixel);}break;}
            case Trick.Note:{int w=Math.Min(14,Math.Max(0,(pose.At-400)/120));double sx=left?x0+FigureWidth+2:x0-2-BubblePixel;
                double fade=pose.At<3000?1:Math.Max(0,1-(pose.At-3000)/800.0);if(fade>0){dc.PushOpacity(fade);for(int i=0;i<w;i++){int b=i%4 is 1 or 2?1:0;Dot(BubbleBrush,sx+dir*i*BubblePixel,StageHeight-4-2*b);}dc.Pop();}
                if(pose.Frame==1){Dot(BubbleBrush,sx+dir*w*BubblePixel,StageHeight-6);Dot(BubbleBrush,sx+dir*(w+1)*BubblePixel,StageHeight-8);}break;}
            case Trick.Ball when pose.At<3200:{double near=left?x0+FigureWidth+2:x0-6,far=left?LineX+LineWidth-4:LineX,bx,by=StageHeight-5;
                if(pose.At<1000)bx=far+(near-far)*pose.At/1000.0;else if(pose.At<2400){double h=(pose.At-1000)/1400.0;bx=near+(far-near)*h;by-=Math.Round(16*4*h*(1-h));}else bx=far;
                Dot(BubbleBrush,Math.Round(bx),by,4);break;}
            case Trick.Rain:{int a=pose.At;double op=a<800?a/800.0:a>3800?Math.Max(0,1-(a-3800)/800.0):1,shift=a<800?dir*(1-a/800.0)*14:a>3800?dir*(a-3800)/800.0*10:0;
                double cx=Math.Clamp(x0-3+shift,0,StageWidth-26);dc.PushOpacity(op);Glyph(MutedBrush,Cloud,cx,0);dc.Pop();
                // drops beside the figure fall down to the line; those over it stop at the head (or on the open umbrella)
                if(a>900&&a<3700){int k=0;foreach(int off in new[]{1,7,13,19,24}){double ph=(a/180.0+k++*1.7)%4,dx=cx+off,dy=4+Math.Floor(ph*5);bool over=dx>=x0&&dx<x0+FigureWidth;if(!(over&&(pose.Frame==1||dy>y0)))Thin(MutedBrush,dx,dy,1,2);}}
                if(pose.Frame==1)Glyph(BulbBrush,Umbrella,x0,4);break;}
            // while it travels pose.X is still its home end: a sparkle goes from there to the other end, and on the way back the other way round
            case Trick.Beam:{int a=pose.At;bool there=a>=1200&&a<1800,back=a>=4200&&a<4600;
                if(there||back){double home=LineX+1+pose.X,away=LineX+1+(pose.X<Range/2?Range:0),from=there?home:away,to=there?away:home,k=there?(a-1200)/600.0:(a-4200)/400.0;
                    for(int i=0;i<3;i++)Dot(BulbBrush,from+k*(to-from)+i*5,StageHeight-1-FigureHeight+6+i*3);}
                else if(pose.Frame is >0 and <100&&a/120%2==0)for(int i=0;i<3;i++){int hsh=(a/120*7+i*13)%100;Dot(BulbBrush,x0+(hsh%10)*Pixel,y0+(hsh/10)*Pixel);}
                break;}
            case Trick.Rope when pose.Frame==0:{double ang=(pose.At%600)/600.0*2*Math.PI+Math.PI,cy=y0+10;
                for(int i=0;i<=24;i++){double u=i/24.0,xx=x0-4+u*(FigureWidth+8),yy=Math.Clamp(cy+Math.Cos(ang)*12*Math.Sin(u*Math.PI),0,StageHeight-2);Thin(BubbleBrush,xx,yy,2,1);}break;}
            case Trick.Fly:{int a=pose.At;if(pose.Frame==2){Dot(BulbBrush,x0+8,y0-1);Dot(BulbBrush,x0+12,y0-1);}
                double fx,fy,op=1;if(a<2600){fx=x0+10+16*Math.Sin(a/260.0);fy=6+5*Math.Sin(a/170.0);}else{double k=Math.Min(1,(a-2600)/1400.0);fx=x0+10+dir*k*40;fy=4-k*4;op=1-k;}
                fx=Math.Clamp(fx,0,StageWidth-3);fy=Math.Clamp(fy,1,StageHeight-3);if(op>0){dc.PushOpacity(op);Thin(BubbleBrush,fx,fy,2,2);if(a/60%2==0){Thin(MutedBrush,fx-1,fy-1);Thin(MutedBrush,fx+2,fy-1);}dc.Pop();}break;}
            case Trick.Plant:{int a=pose.At;double canX=left?inner+1:inner-1-5*BubblePixel,sx=inner+dir*14;
                if(a>300&&a<2200)Glyph(MutedBrush,Can,canX,y0+10,!left);
                if(pose.Frame==1)for(int k=0;k<3;k++){double yy=y0+12+(a/80.0+k*3)%8;Thin(FigureBrush,sx,Math.Min(StageHeight-2,yy));}
                int stage=a<1200?0:a<2000?1:a<2800?2:a<4700?3:0;double fade=a>4200?Math.Max(0,1-(a-4200)/500.0):1;
                if(stage>0){dc.PushOpacity(fade);(int,int)[] sprout=stage==1?[(0,1)]:stage==2?[(0,1),(0,2),(-1,2)]:[(0,1),(0,2),(0,3),(-1,2),(1,3)];
                    foreach(var (i,r) in sprout)Dot(FigureBrush,sx+i*BubblePixel,StageHeight-1-r*BubblePixel);
                    if(stage==3)foreach(var (i,r) in new[]{(0,4),(-1,5),(1,5),(0,6),(0,5)})Dot(BulbBrush,sx+i*BubblePixel,StageHeight-1-r*BubblePixel);dc.Pop();}break;}
            case Trick.Plane:{int a=pose.At;
                if(a<1100){int fold=a/370;string[] sheet=fold==0?["###","###"]:fold==1?["###",".#."]:["###"];Glyph(MutedBrush,sheet,left?inner:inner-3*BubblePixel,y0+10);}
                else if(a<3900){double h=Math.Min(1,(a-1100)/2500.0),far=left?LineX+LineWidth-6:LineX+1,start=inner;double px0=start+h*(far-start),py=Math.Max(1,y0+4-10*Math.Sin(h*Math.PI)+2*Math.Sin(h*18));if(a>=3600){px0=far;py=StageHeight-3;}
                    foreach(var (i,r) in new[]{(0,1),(1,1),(2,1),(3,1),(4,0),(1,0),(2,0)})Thin(BubbleBrush,px0+dir*i,py+r);}
                break;}
            case Trick.Guitar:{int a=pose.At;Glyph(BulbBrush,Guitar,left?x0+4:x0+2,y0+11,!left);
                for(int i=0;i<3;i++){int n=a-i*700;if(n<0||a>3700)continue;double life=(n%2100)/2100.0;double nx=inner+dir*(3+i*6)-(left?0:3*BubblePixel),ny=y0+8-life*14;if(ny<0)continue;
                    dc.PushOpacity(1-life);Glyph(BubbleBrush,Music,nx,ny);dc.Pop();}break;}
        }
        // Dozing: small z's rise beside the head, one more every second (in the bubble colour).
        if(pose.Trick==Trick.Doze&&!compact){
            double zx=pose.X<Range/2?x0+FigureWidth+3:x0-3-4*BubblePixel;
            for(int k=0;k<=Math.Min(2,pose.Frame);k++){double zy=StageHeight-1-FigureHeight+10-k*6;double size=BubblePixel;double zxk=zx+(pose.X<Range/2?k*5:-k*5);
                for(int r=0;r<4;r++)for(int i=0;i<4;i++)if(Zed[r][i]=='#')dc.DrawRectangle(BubbleBrush,null,new Rect(zxk+i*size,zy+r*size,size,size));}
        }
    }
    // The figure's pixels for a pose: lifted foot left out, closed eyes filled (a slit stays), arms in their pose.
    internal HashSet<(int X,int Y)> Pixels(Pose pose){
        var set=new HashSet<(int,int)>();string lifted=pose.Step==1?"L":pose.Step==3?"R":"";
        for(int r=0;r<Grid;r++)for(int i=0;i<Grid;i++)if(Figure[r][i]=='#'&&!(r==Grid-1&&((lifted=="L"&&i<5)||(lifted=="R"&&i>=5))))set.Add((i,r));
        // looking around moves the eye holes one pixel to the side; the antenna leans left and right
        if((pose.Trick==Trick.LookAround||pose.Trick==Trick.Fly&&pose.Frame is -1 or 1)&&pose.Frame!=0)foreach(var (ex,ey) in Eyes)for(int k=0;k<2;k++){set.Add((ex,ey+k));set.Add((ex+1,ey+k));set.Remove((ex+pose.Frame,ey+k));set.Remove((ex+1+pose.Frame,ey+k));}
        if(pose.Trick==Trick.Antenna&&pose.Frame!=0){set.Remove((4,0));set.Remove((5,0));set.Add((4+pose.Frame,0));set.Add((5+pose.Frame,0));}
        foreach(var (ex,ey) in Eyes)for(int k=0;k<pose.Lid;k++){set.Add((ex,ey+k));set.Add((ex+1,ey+k));}
        var left=ArmDown;var right=ArmDown;
        if(pose.Walking){if(lifted=="L")right=ArmSwing;if(lifted=="R")left=ArmSwing;}
        if(pose.Asking){var arm=pose.Wave==1?ArmUp:ArmDown;if(pose.Side>0)right=arm;else left=arm;}
        if(pose.Trick==Trick.Hop&&pose.Lift>2){left=ArmUp;right=ArmUp;}
        if(pose.Trick==Trick.Dance){left=pose.Frame==0?ArmUp:ArmDown;right=pose.Frame==0?ArmDown:ArmUp;}
        bool atLeft=pose.X<Range/2;
        if(pose.Trick==Trick.Stumble&&pose.Frame==1){left=ArmUp;right=ArmUp;}
        if(pose.Trick==Trick.Stumble&&pose.Frame>=4){left=pose.Frame==4?ArmSwing:ArmDown;right=pose.Frame==5?ArmSwing:ArmDown;}
        if(pose.Trick==Trick.Idea&&pose.Frame==2){if(atLeft)left=ArmUp;else right=ArmUp;}
        if(pose.Trick==Trick.Note&&pose.Frame==1){if(atLeft)right=ArmSwing;else left=ArmSwing;}
        if(pose.Trick==Trick.Ball&&pose.Frame==1){left=ArmUp;right=ArmUp;}
        // the arm on the side of the middle of the line holds the umbrella, the can, the plane; both arms cheer or clap
        void Inner((int X,int Y)[] arm){if(atLeft)right=arm;else left=arm;}
        if(pose.Trick==Trick.Rain&&pose.Frame==1)Inner(ArmUp);
        if(pose.Trick==Trick.Beam&&pose.At>=3000&&pose.At<3600){left=ArmUp;right=ArmUp;}
        if(pose.Trick==Trick.Rope){if(pose.Frame==1){left=ArmUp;right=ArmUp;}else if(pose.Lift>2){left=ArmSwing;right=ArmSwing;}}
        if(pose.Trick==Trick.Fly&&pose.Frame==2){left=ArmUp;right=ArmUp;}
        if(pose.Trick==Trick.Plant&&pose.Frame==1)Inner(ArmSwing);
        if(pose.Trick==Trick.Plane&&pose.Frame==1)Inner(ArmUp);
        if(pose.Trick==Trick.Guitar&&pose.Frame==1)Inner(ArmSwing);
        if(DateTime.UtcNow<waveUntil){left=ArmUp;right=ArmUp;}
        foreach(var p in left)set.Add(p);foreach(var (x,y) in right)set.Add((Grid-1-x,y));
        // quarter turns clockwise (stumbling: lying flat on the line)
        for(int k=0;k<pose.Turn%4;k++)set=set.Select(p=>(Grid-1-p.Item2,p.Item1)).ToHashSet();
        // beaming: only a share of the pixels, always the same ones for the same share
        if(pose.Trick==Trick.Beam&&pose.Frame<100)set.RemoveWhere(p=>BeamOrder(p.Item1,p.Item2)>=pose.Frame);
        return set;
    }
    static int BeamOrder(int x,int y)=>(x*73+y*151+x*y*29)%100;
    // The button around the figure: no frame of its own, an accent outline on hover and keyboard focus.
    // 0.12.9.8 (user decision 2026-12-07, H1): on the transcript frame the figure walks on the frame line itself, so its own line is not drawn.
    internal bool ShowLine {get;set;}=true;
    internal static Button Button(Action open){
        var bot=new HelperBot();var button=new Button{Name="ScribeHelper",Content=bot,ToolTip="Scribe Helper · ask how to use tka-Scribe",Cursor=System.Windows.Input.Cursors.Hand,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(6,0,1,4)};
        AutomationProperties.SetName(button,"Scribe Helper · ask how to use tka-Scribe");
        var t=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border),"Back");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.PaddingProperty,new Thickness(3,1,3,1));
        border.SetValue(Border.BackgroundProperty,Brushes.Transparent);border.SetValue(Border.BorderBrushProperty,Brushes.Transparent);
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));border.AppendChild(presenter);t.VisualTree=border;
        // 0.15.0.1 (user request 2026-12-12): no hover effect at all, only the hand cursor; the accent frame shows for keyboard focus only
        // (FocusVisualStyle appears with keyboard navigation, not after a click).
        var ring=new FrameworkElementFactory(typeof(Border));ring.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));ring.SetValue(Border.BorderThicknessProperty,new Thickness(1));ring.SetResourceReference(Border.BorderBrushProperty,"Accent");
        button.FocusVisualStyle=new Style{Setters={new Setter(Control.TemplateProperty,new ControlTemplate{VisualTree=ring})}};
        button.Template=t;button.Click+=(_,_)=>{bot.Arms(true);open();};return button;
    }
}
