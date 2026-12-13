using System.Text.Json;
namespace TkaScribe;

// Remembering the window place: usable check, fit into the work area, summary column removal and settings round trip.
internal static class WindowPlacementTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        var screen=new WindowPlacement.Area(0,0,1920,1040);var second=new WindowPlacement.Area(1920,0,3840,1040);
        WindowPlacement.Area? Monitors(int x,int y)=>screen.Left<=x&&x<screen.Right&&y>=0&&y<screen.Bottom?screen:null;
        Check(WindowPlacement.Usable(new(){Left=100,Top=50,Width=1000,Height=800},Monitors),"A window on a present monitor is restored");
        Check(!WindowPlacement.Usable(new(){Left=2000,Top=50,Width=1000,Height=800},Monitors),"A window whose monitor is gone opens in the default place");
        Check(!WindowPlacement.Usable(null,Monitors)&&!WindowPlacement.Usable(new(){Left=0,Top=0,Width=50,Height=40},Monitors)&&!WindowPlacement.Usable(new(){Left=0,Top=0,Width=900000,Height=800},Monitors),"Nothing saved, tiny or absurd sizes are ignored");
        var fitted=WindowPlacement.Fit(new(){Left=-500,Top=-200,Width=3000,Height=2000,Maximized=true},screen);
        Check(fitted.Left==0&&fitted.Top==0&&fitted.Width==1920&&fitted.Height==1040&&fitted.Maximized,"A window larger than the monitor is made to fit");
        var moved=WindowPlacement.Fit(new(){Left=1800,Top=900,Width=600,Height=400},screen);Check(moved.Left==1320&&moved.Top==640,"A window partly outside is moved back inside");
        var onSecond=WindowPlacement.Fit(new(){Left=2000,Top=100,Width=600,Height=400},second);Check(onSecond.Left==2000&&onSecond.Top==100,"A window on a second monitor keeps its place");
        var closed=WindowPlacement.WithoutSummary(new(){Left=100,Top=50,Width=900,Height=800},282);Check(closed.Left==382&&closed.Width==618&&closed.Top==50&&closed.Height==800,"The summary column is taken off on the left, the right edge stays");
        Check(WindowPlacement.WithoutSummary(new(){Left=0,Top=0,Width=500,Height=500},282).Width==500,"A result that would be too narrow is not applied");
        var corner=WindowPlacement.Corner(screen,1900,1030,380,140);Check(corner==(1528,888),"A small window opens in the corner nearest to the click: bottom right above the taskbar");
        Check(WindowPlacement.Corner(screen,10,10,380,140)==(12,12)&&WindowPlacement.Corner(screen,10,1030,380,140)==(12,888),"... or at another corner when the taskbar is elsewhere");
        var settings=new AppSettings();Check(settings.Window==null,"Nothing is saved before the first close");
        settings.Window=new(){Left=-1900,Top=20,Width=800,Height=700,Maximized=true};var again=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Check(again.Window is {Left:-1900,Top:20,Width:800,Height:700,Maximized:true},"The place survives saving and loading, including negative coordinates (monitor left of the main one)");
        Console.WriteLine("PASS: window place is remembered only for present monitors, fitted into the work area, saved without the summary column");
        // 0.12.7 (reported 2026-12-03: Scribe Helper opened on another monitor): windows of the main window open on its monitor, near their button.
        var left=new WindowPlacement.Area(-1920,0,0,1040);var owner=new WindowPlacement.Area(-1500,100,-900,1000);var helper=new WindowPlacement.Area(-960,950,-900,975);
        var (x,y)=WindowPlacement.Near(left,owner,helper,400,560);Check(x>=left.Left&&x+400<=left.Right&&y==950-8-560&&y>=0,$"A window opened from a button at the bottom goes above it, on the main window's monitor left of the primary one ({x},{y})");
        var gear=new WindowPlacement.Area(-940,110,-912,138);(x,y)=WindowPlacement.Near(left,owner,gear,820,820);Check(y==138+8&&x==-926-410&&x+820<=left.Right,$"A window opened from a button at the top goes below it and is kept inside the monitor ({x},{y})");
        (x,y)=WindowPlacement.Near(left,owner,null,500,400);Check(x==-1450&&y==350,"Without a button it is centred on the main window");
        (x,y)=WindowPlacement.Near(screen,new(1500,100,2100,900),null,800,600);Check(x==1120&&y==200,"A main window partly beyond the right edge: the window still stays inside the monitor");
        (x,y)=WindowPlacement.Near(left,owner,helper,2500,1500);Check(x==left.Left&&y==left.Top,"A window larger than the monitor starts at its top left corner");
        Console.WriteLine("PASS: windows of the main window open on its monitor, beside the button they were opened from");
    }
}
