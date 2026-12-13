using System.Windows;
using System.Windows.Controls;
namespace TkaScribe;

// The audio visualizer of tka-Scribe: seven square bars, one per frequency band (Spectrum.Measure), on the control background. Used for
// microphone and computer audio in the main window and, since 0.12.7.3 (user request 2026-12-03), in the dictation window, so both look
// the same. Set takes the newest bands; Tick (every 100 ms) lets the bars sink when no new level arrived for a quarter second.
internal sealed class LevelMeter : StackPanel
{
    internal const int Bands=7;internal const double MaxBar=14;
    readonly Border[] bars=new Border[Bands];readonly float[] levels=new float[Bands];long lastSet;
    // 0.12.8.2 (user request 2026-12-04): the dictation window shows only the bars, without the grey control background (plain: true).
    internal bool Plain{get;}
    internal LevelMeter(bool plain=false){
        Plain=plain;Orientation=Orientation.Horizontal;Height=18;VerticalAlignment=VerticalAlignment.Center;if(!plain)AppTheme.Bind(this,BackgroundProperty,"Control");
        for(int i=0;i<Bands;i++){var bar=new Border{Width=3,Height=2,CornerRadius=new CornerRadius(0),Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(bar,Border.BackgroundProperty,"Accent");bars[i]=bar;Children.Add(bar);}
    }
    internal IReadOnlyList<float> Levels=>levels;
    internal double BarHeight(int i)=>bars[i].Height;
    // New band levels (0…1) from the capture.
    internal void Set(IReadOnlyList<float> bands){for(int i=0;i<Bands&&i<bands.Count;i++)levels[i]=Math.Clamp(bands[i],0,1);lastSet=Clock.Ns;Draw();}
    // Every 100 ms: without a new level for 250 ms the bars sink (×0.75 per tick), as in the main window since 0.10.
    internal void Tick(bool hold=false){if(!hold&&Clock.Ns-lastSet>250_000_000)for(int i=0;i<Bands;i++)levels[i]*=.75f;Draw();}
    internal void Clear(){Array.Clear(levels);Draw();}
    void Draw(){for(int i=0;i<Bands;i++)bars[i].Height=2+MaxBar*levels[i];}
}
