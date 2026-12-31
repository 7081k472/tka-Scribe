using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace TkaScribe;
// tka design system 1.5.0 (app spec, 2026-12-07; base 1.3.0): colours come from the token file design/tka/tokens/tka.tokens.json (embedded as
// TkaScribe.Tokens.json). Two independent choices: colour scheme (design spec 1.10.0: classic = A Orange/Blue, the default,
// ink = B Black/Grey, quiet = C Teal/Amber) and appearance (system, light, dark). Windows only load brushes; they never
// guess the active mode from a background colour.
internal static class AppTheme
{
    public const string Version=BuildInfo.Version;
    public static readonly FontFamily UiFont=new("Segoe UI Variable Text, Segoe UI");
    // Orange/Blue is the default (user decisions 2026-12-07 and 2026-12-31); a saved choice is kept.
    public const string DefaultScheme="classic";
    internal static readonly string[] Schemes=["classic","ink","quiet"]; // order A, B, C of the design spec; the settings list marks DefaultScheme with "(default)"
    internal static string SchemeName(string scheme)=>scheme switch{"ink"=>"B · Black / Grey","classic"=>"A · Orange / Blue",_=>"C · Teal / Amber"};
    internal static string Normalize(string? scheme)=>scheme!=null&&Array.IndexOf(Schemes,scheme)>=0?scheme:DefaultScheme;
    static string scheme=DefaultScheme;
    // The colour scheme used by every window created or re-themed from now on.
    public static string Scheme {get=>scheme;set=>scheme=Normalize(value);}
    // Resource key used by the UI -> semantic token. Existing short keys stay as aliases; new roles are added.
    static readonly (string Key,string Token)[] Map=[
        ("Bg","bg-base"),("Card","bg-surface"),("Control","bg-elevated"),("Hover","bg-active"),("Active","bg-active"),
        ("Subtle","bg-active"),("Line","border-default"),("Strong","border-default"),("ControlLine","border-control"),
        ("Navy","action-primary"),("NavyHover","action-hover"),("AccentText","text-on-action"),
        ("Accent","accent"),("Selection","accent-muted"),("AccentLabel","accent-text"),
        ("Orange","attention"),("OrangeMuted","attention-muted"),("AttentionText","attention-text"),("Warning","attention"),
        ("Ink","text-primary"),("Secondary","text-muted"),("Muted","text-muted"),
        ("Success","success"),("SuccessText","success-text"),("Error","error"),("ErrorText","error-text"),
        ("HeaderBg","header-bg"),("HeaderText","header-text")];
    // tka 1.5.0 (user decision 2026-12-07): merged roles stay as aliases - Subtle = bg-active, Strong = border-default, Secondary = text-muted.
    static Dictionary<string,Dictionary<string,Color>>? palettes;
    internal static IReadOnlyDictionary<string,Dictionary<string,Color>> Palettes=>palettes??=LoadPalettes();
    internal static Dictionary<string,Color> Palette(string scheme,bool dark)=>Palettes[Normalize(scheme)+(dark?"-dark":"-light")];
    static Color Parse(string hex){
        // Tokens use #RRGGBB or #RRGGBBAA; WPF expects #AARRGGBB.
        var text=hex.TrimStart('#');byte b(int i)=>Convert.ToByte(text.Substring(i,2),16);
        return text.Length==8?Color.FromArgb(b(6),b(0),b(2),b(4)):Color.FromRgb(b(0),b(2),b(4));
    }
    static Dictionary<string,Dictionary<string,Color>> LoadPalettes(){
        using var stream=typeof(AppTheme).Assembly.GetManifestResourceStream("TkaScribe.Tokens.json")??throw new FileNotFoundException("Design tokens are missing from the application.");
        using var document=JsonDocument.Parse(stream);var result=new Dictionary<string,Dictionary<string,Color>>();
        foreach(var palette in document.RootElement.GetProperty("palettes").EnumerateObject())result[palette.Name]=palette.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>Parse(p.Value.GetString()!));
        return result;
    }
    internal static double Luminance(Color c){double Channel(byte v){double s=v/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}return .2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);}
    internal static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    static Color OnColor(Color fill,Color dark,Color light)=>Contrast(fill,dark)>=Contrast(fill,light)?dark:light;
    // The colour of a tint laid over an opaque colour (what the eye sees; used by the contrast tests).
    internal static Color Over(Color tint,double opacity,Color under)=>Color.FromRgb((byte)Math.Round(tint.R*opacity+under.R*(1-opacity)),(byte)Math.Round(tint.G*opacity+under.G*(1-opacity)),(byte)Math.Round(tint.B*opacity+under.B*(1-opacity)));
    static Color Alpha(Color c,double opacity)=>Color.FromArgb((byte)Math.Round(255*opacity),c.R,c.G,c.B);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    public static bool Dark(string mode)=>mode=="dark"||(mode!="light"&&SystemUsesDark());
    static bool SystemUsesDark()=>(int?)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;
    public static void Bind(FrameworkElement element,DependencyProperty property,string key)=>element.SetResourceReference(property,key);
    // The mode a window was given; never read back from a colour (every scheme has its own background).
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window,string> modes=new();
    public static string Mode(Window window)=>modes.TryGetValue(window,out var mode)?mode:"light";
    // The appearance applied last (the logo in ink has a light and a dark version).
    internal static bool IsDark {get;private set;}
    // Windows draws the taskbar in its own light or dark setting, independent of the apps.
    internal static bool TaskbarDark=>(int?)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1)==0;
    // File name (without extension) of the logo of a scheme; dark: the surface it stands on is dark.
    internal static string LogoFile(string? scheme,bool dark)=>Normalize(scheme) switch{"ink"=>dark?"tka-Scribe-ink-dark":"tka-Scribe-ink","quiet"=>"tka-Scribe",_=>"tka-Scribe-classic"};
    public static System.Windows.Controls.TextBlock Section(System.Windows.Controls.TextBlock block){block.FontSize=14;block.FontWeight=FontWeights.SemiBold;Bind(block,System.Windows.Controls.TextBlock.ForegroundProperty,"Ink");return Titles.Mark(block);}
    static SolidColorBrush Brush(Color color)=>new(color);
    public static void Apply(Window window,string mode){
        bool dark=Dark(mode);var p=Palette(scheme,dark);modes.AddOrUpdate(window,dark?"dark":"light");IsDark=dark;
        foreach(var (key,token) in Map)window.Resources[key]=Brush(p[token]);
        // Derived roles: marker/tick colour that is legible on the accent, and tints for header controls.
        var headerText=p["header-text"];
        window.Resources["OnAccent"]=Brush(OnColor(p["accent"],Color.FromRgb(18,18,18),Color.FromRgb(255,255,255)));
        window.Resources["HeaderHover"]=Brush(Alpha(headerText,.14));window.Resources["HeaderPressed"]=Brush(Alpha(headerText,.26));window.Resources["HeaderTrack"]=Brush(Alpha(headerText,.35));
        // Design spec 1.9.0, 7.1: whatever cannot be used is written in the muted text colour at 70 %.
        window.Resources["Disabled"]=Brush(Alpha(p["text-muted"],.7));
        // 0.12.9 (design variants A+C+D): tool groups and borderless icon buttons use tints of the text colour, so they read the same on every surface.
        // tka 1.5.0: tool tints are the solid grey steps (bar = bg-elevated, hover = bg-active, pressed = border-default) instead of alpha tints, so they look the same on every surface.
        window.Resources["ToolGroup"]=Brush(p["bg-elevated"]);window.Resources["ToolHover"]=Brush(p["bg-active"]);window.Resources["ToolPressed"]=Brush(p["border-default"]);window.Resources["HeaderGroup"]=Brush(Alpha(headerText,.07));window.Resources["HeaderInk"]=Brush(headerText);window.Resources["Clear"]=Brushes.Transparent;
        // Roles of their own for what differs in the window layout "Sheet" (MainWindow.Sheet overrides them inside the sheet).
        window.Resources["FieldSurface"]=window.Resources["ToolGroup"];window.Resources["ChipSurface"]=window.Resources["Selection"];window.Resources["FieldLine"]=window.Resources["ControlLine"];window.Resources["ButtonInk"]=window.Resources["Ink"];
        // tka 1.6.0 (user decision 2026-12-07): A · Orange/Blue no longer has an orange header; both schemes use the neutral header (white / dark grey)
        // with the same tools and the grey header line. Orange stays the accent of A.
        window.Resources["HeaderLine"]=Brush(p["border-default"]);
        // 0.12.8.3 (user decision 2026-12-04): the recording dot uses the second contrast colour of the scheme, no red of its own:
        // amber (attention) in B · Petrol/Amber, blue (accent) in A · Orange/Blue, where orange is already the brand colour.
        // 0.12.9.17 (user request 2026-12-08): in A · Orange/Blue the dot is orange (attention) beside the blue primary colour, like amber in B.
        window.Resources["Signal"]=Brush(p["attention"]);
        window.Resources["UiFont"]=UiFont;Spacing.Attach(window);TextSize.Attach(window);(window as MainWindow)?.ThemeApplied();
        var shared=new[]{MainWindow.Bg,MainWindow.Card,MainWindow.Line,MainWindow.Ink,MainWindow.Muted,MainWindow.Accent};
        string[] sharedKeys=["Bg","Card","Line","Ink","Muted","Accent"];
        for(int i=0;i<shared.Length;i++)((SolidColorBrush)shared[i]).Color=((SolidColorBrush)window.Resources[sharedKeys[i]]).Color;
        Bind(window,Window.BackgroundProperty,"Bg");Bind(window,Window.ForegroundProperty,"Ink");window.FontFamily=UiFont;window.FontSize=14;window.UseLayoutRounding=true;window.SnapsToDevicePixels=true;
        void Caption(){var handle=new WindowInteropHelper(window).Handle;int value=dark?1:0;DwmSetWindowAttribute(handle,20,ref value,sizeof(int));foreach(var item in new[]{(34,"Line"),(35,window is MainWindow{SheetLayout:true}?"Bg":"HeaderBg"),(36,"HeaderText")}){var c=((SolidColorBrush)window.Resources[item.Item2]).Color;value=c.R|(c.G<<8)|(c.B<<16);DwmSetWindowAttribute(handle,item.Item1,ref value,sizeof(int));}value=3;DwmSetWindowAttribute(handle,33,ref value,sizeof(int));}
        if(new WindowInteropHelper(window).Handle!=IntPtr.Zero)Caption();else window.SourceInitialized+=(_,_)=>Caption();
        if(new WindowInteropHelper(window).Handle!=IntPtr.Zero)HideCaptionIcon(window);else window.SourceInitialized+=(_,_)=>HideCaptionIcon(window);
    }
    // tka 1.6.1 (user decision 2026-12-07): the title bar shows only the program name; the logo stays large in the window header and in the
    // taskbar (Window.Icon is unchanged).
    // 0.12.9.13 (user request 2026-12-07, name flush left): NoDrawIcon alone leaves the icon's space empty, so the name started about 30 px
    // in; NoSysMenu drops that space as well and the name starts at the left edge (measured with a test window, Windows 11).
    [StructLayout(LayoutKind.Sequential)] struct ThemeOptions{public uint Flags,Mask;}
    [DllImport("uxtheme.dll")] static extern int SetWindowThemeAttribute(IntPtr window,int attribute,ref ThemeOptions options,uint size);
    const int NonClient=1;const uint NoDrawIcon=0x2,NoSysMenu=0x4;internal const uint CaptionFlags=NoDrawIcon|NoSysMenu;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window,object> captionIconHidden=new();
    internal static bool CaptionIconHidden(Window window)=>captionIconHidden.TryGetValue(window,out _);
    static void HideCaptionIcon(Window window){
        if(CaptionIconHidden(window))return;var handle=new WindowInteropHelper(window).Handle;if(handle==IntPtr.Zero)return;
        try{var options=new ThemeOptions{Flags=CaptionFlags,Mask=CaptionFlags};if(SetWindowThemeAttribute(handle,NonClient,ref options,(uint)Marshal.SizeOf<ThemeOptions>())==0)captionIconHidden.AddOrUpdate(window,true);}
        catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException){}
    }
}
