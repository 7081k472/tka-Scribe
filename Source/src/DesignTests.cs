using System.Text.Json;
using System.Windows.Media;
namespace TkaScribe;

// tka design system 1.4.1 contract (one solid colour per scheme for logo, action and accent): token-driven colour schemes, default A (since 1.6.1), stored choice, measured text pairs.
internal static class DesignTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    [System.Runtime.InteropServices.DllImport("shell32",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]static extern uint ExtractIconEx(string file,int index,IntPtr[]? large,IntPtr[]? small,uint count);
    [System.Runtime.InteropServices.DllImport("user32")]static extern bool DestroyIcon(IntPtr icon);
    static void Spacings(){
        Check(new double[]{4,6,8,10,12,16,20,24}.Select(Spacing.Map).SequenceEqual(new double[]{3,4,5,8,8,12,14,16})&&Spacing.Map(30)==30&&Spacing.Map(-4)==-4,"tka 1.6.20: compact spacing steps; other values stay");
        bool was=Spacing.Compact;var window=new System.Windows.Window();var box=new System.Windows.Controls.TextBox{Text="typed",Margin=new(0,8,0,12),Height=30};var card=new System.Windows.Controls.Border{Padding=new(16),Child=new System.Windows.Controls.StackPanel{Children={box}}};window.Content=card;
        try{
            Spacing.Set(false);Spacing.Attach(window);Spacing.Refresh(window);
            Spacing.Set(true);Check(card.Padding.Left==12&&box.Margin.Top==5&&box.Margin.Bottom==8&&box.Height==30&&box.Text=="typed"&&(double)window.Resources["RowMin"]==26&&(double)window.Resources["TextLine"]==19,"Compact: smaller gaps and rows at once, fields and their text stay");
            Spacing.Refresh(window);Check(card.Padding.Left==12&&box.Margin.Top==5,"A second pass does not shrink again");
            box.Margin=new(0,20,0,0);Spacing.Refresh(window);Check(box.Margin.Top==14,"A gap set while compact is mapped too");
            Spacing.Set(false);Check(card.Padding.Left==16&&box.Margin.Top==20&&(double)window.Resources["RowMin"]==30,"Normal restores the gaps");
        }finally{Spacing.Set(was);}
    }
    internal static void Run(){
        Spacings();
        Check(AppTheme.DefaultScheme=="classic"&&new AppSettings().ColorScheme=="classic","tka 1.6.1: default colour scheme is A · Orange/Blue");
        // 0.12.9.16 (user request 2026-12-07): the EXE shows A (blue/orange) as its icon and carries B as a second, selectable icon; the tray follows the scheme.
        Check(TrayController.TrayIconFile("classic")=="tka-Scribe-classic.ico"&&TrayController.TrayIconFile("quiet")=="tka-Scribe.ico","0.12.9.16: the tray icon follows the colour scheme");
        if(Environment.ProcessPath is {} exe&&Path.GetFileName(exe)=="tka-Scribe.exe"){
            uint icons=ExtractIconEx(exe,-1,null,null,0);Check(icons==2,$"0.12.9.16: the EXE carries two icons, A first and B second (found {icons})");
            System.Drawing.Color First(int index){var large=new IntPtr[1];ExtractIconEx(exe,index,large,null,1);try{using var icon=System.Drawing.Icon.FromHandle(large[0]);using var bitmap=icon.ToBitmap();return Enumerable.Range(0,bitmap.Width*bitmap.Height).Select(i=>bitmap.GetPixel(i%bitmap.Width,i/bitmap.Width)).First(c=>c.A==255);}finally{DestroyIcon(large[0]);}}
            var a=First(0);var b=First(1);
            Check(a.B>a.G&&a.B>a.R&&(b.G>=b.R&&Math.Abs(b.G-b.B)<20),$"0.12.9.16: the first EXE icon is scheme A (blue {a}), the second scheme B (petrol {b})");
        }
        Check(AppTheme.Normalize(null)=="classic"&&AppTheme.Normalize("")=="classic"&&AppTheme.Normalize("purple")=="classic"&&AppTheme.Normalize("classic")=="classic"&&AppTheme.Normalize("quiet")=="quiet","Missing or invalid scheme falls back to A; a stored B stays B");
        string folder=Path.Combine(Path.GetTempPath(),"tka-design-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            string old=Path.Combine(folder,"old.json");File.WriteAllText(old,"{\"Theme\":\"dark\",\"FontSize\":18}");
            var legacy=AppSettings.Load([old]);Check(legacy.ColorScheme=="classic"&&legacy.Theme=="dark"&&legacy.FontSize==18,"Settings without a scheme load as A and keep every other value");
            string invalid=Path.Combine(folder,"invalid.json");File.WriteAllText(invalid,"{\"ColorScheme\":\"neon\",\"Theme\":\"light\"}");Check(AppSettings.Load([invalid]).ColorScheme=="classic","An invalid stored scheme resets to A");
            string chosenB=Path.Combine(folder,"quiet.json");File.WriteAllText(chosenB,"{\"ColorScheme\":\"quiet\"}");Check(AppSettings.Load([chosenB]).ColorScheme=="quiet","tka 1.6.1: a stored choice of B is kept after the default changed to A");
            string stored=Path.Combine(folder,"classic.json");File.WriteAllText(stored,JsonSerializer.Serialize(new AppSettings{ColorScheme="classic",Theme="light"}));var back=AppSettings.Load([stored]);Check(back.ColorScheme=="classic"&&back.Theme=="light","A valid scheme choice is restored independently of the appearance");
        }finally{Directory.Delete(folder,true);}
        Check(AppTheme.Palettes.Values.All(p=>p.Count==23&&!new[]{"border-subtle","border-strong","text-secondary","border-brand","chart-primary","chart-secondary","chart-attention","overlay"}.Any(p.ContainsKey)),"tka 1.5.0: every palette has the 23 merged roles, the removed duplicates are gone");
        Check(AppTheme.Palettes.Count==4&&new[]{"classic-light","classic-dark","quiet-light","quiet-dark"}.All(AppTheme.Palettes.ContainsKey),"All four token palettes are available");
        // Measured pairs: text roles 4.5:1, required control borders and indicators 3:1 (docs/DESIGN-GUIDELINE.md §5).
        foreach(var scheme in AppTheme.Schemes)foreach(bool dark in new[]{false,true}){
            var p=AppTheme.Palette(scheme,dark);string name=scheme+(dark?"-dark":"-light");
            void Text(string fg,string bg,double minimum=4.5){double ratio=AppTheme.Contrast(p[fg],p[bg]);Check(ratio>=minimum,$"{name}: {fg} on {bg} is {ratio:0.00}:1, needs {minimum}:1");}
            foreach(var surface in new[]{"bg-base","bg-surface","bg-elevated"}){
                foreach(var role in new[]{"text-primary","text-muted","accent-text","attention-text","success-text","error-text"})Text(role,surface);
                Text("attention",surface,3);
                Text("border-control",surface,3);Text("accent",surface,3);
            }
            Text("text-on-action","action-primary");Text("text-on-action","action-hover");Text("header-text","header-bg");Text("text-primary","bg-active");Text("accent-text","accent-muted");Text("attention-text","attention-muted");
        }
        foreach(bool dark in new[]{false,true})Check(AppTheme.Palette("classic",dark)["header-bg"]==AppTheme.Palette("classic",dark)["bg-surface"]&&AppTheme.Palette("classic",dark)["header-bg"]==AppTheme.Palette("quiet",dark)["header-bg"]&&AppTheme.Palette("classic",dark)["header-text"]==AppTheme.Palette("classic",dark)["text-primary"],"tka 1.6.0: Scheme A has the same neutral header as B (no orange header)");
        Check(AppTheme.Palette("quiet",false)["header-bg"]!=Color.FromRgb(217,83,15)&&AppTheme.Palette("quiet",true)["header-bg"]!=Color.FromRgb(217,83,15),"Scheme B uses a neutral header");
        Console.WriteLine("PASS: design tokens, default scheme B, stored/invalid scheme handling and measured contrast of every released text pair in both schemes and modes");
    }
}
