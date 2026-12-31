using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// 0.15.6.0 (user request 2026-12-31): the languages spoken in the meetings, for TinyASR. Only the packages of the chosen languages are
// downloaded. The choice is saved at once; the download runs in the background like every model download (model list, status chip).
internal sealed class TinyLanguageWindow : Window
{
    readonly List<(string Code,string Name,CheckBox Box)> rows=new();readonly StackPanel list=new();readonly TextBlock summary=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
    readonly CheckBox removeUnused=new(){Name="RemoveUnusedPackages",Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
    internal TextBox SearchBox {get;}=new(){Name="LanguageSearch",Height=30,Padding=new Thickness(8,0,8,0),VerticalContentAlignment=VerticalAlignment.Center};
    internal Button ApplyButton {get;}=new(){Name="ApplyLanguages",IsDefault=true};
    internal IReadOnlyList<(string Code,string Name,CheckBox Box)> Rows=>rows;internal string SummaryText=>summary.Text;internal CheckBox RemoveUnused=>removeUnused;
    internal string[] Chosen=>rows.Where(r=>r.Box.IsChecked==true).Select(r=>r.Code).ToArray();
    // Replaced in tests: the window shown to the user.
    internal static Func<TinyLanguageWindow,bool>? ShowForTest;

    internal static string ButtonText()=>"Languages: "+string.Join(", ",TinyAsr.Chosen.Take(3).Select(c=>Localization.T(TinyAsr.NameOf(c))))+(TinyAsr.Chosen.Length>3?" +"+(TinyAsr.Chosen.Length-3):"")+" · change …";

    internal TinyLanguageWindow(string theme,IEnumerable<string> chosen){
        Title="Languages · TinyASR";Width=Math.Min(480,SystemParameters.WorkArea.Width*.9);Height=Math.Min(620,SystemParameters.WorkArea.Height*.9);MinWidth=360;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};Content=root;AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        top.Children.Add(new TextBlock{Text="Languages in Your Meetings",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        var intro=new TextBlock{Text="Choose only the languages that are really spoken: then only their packages are downloaded, and the spoken language is detected more reliably.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};AppTheme.Bind(intro,TextBlock.ForegroundProperty,"Muted");top.Children.Add(intro);
        AutomationProperties.SetName(SearchBox,"Search language");SearchBox.ToolTip="Search language";var hint=new TextBlock{Name="LanguageSearchHint",Text="Search language",Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");var search=new Grid{Margin=new Thickness(0,0,0,8)};search.Children.Add(SearchBox);search.Children.Add(hint);top.Children.Add(search);SearchBox.TextChanged+=(_,_)=>{hint.Visibility=SearchBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();};
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);AppTheme.Bind(summary,TextBlock.ForegroundProperty,"Muted");bottom.Children.Add(summary);bottom.Children.Add(removeUnused);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,8,0)};buttons.Children.Add(cancel);ApplyButton.SetResourceReference(StyleProperty,"PrimaryButton");ApplyButton.Click+=(_,_)=>{try{DialogResult=true;}catch(InvalidOperationException){Close();}};buttons.Children.Add(ApplyButton);bottom.Children.Add(buttons);
        var card=new Border{BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(12,8,4,8),Child=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        var selected=TinyAsr.Normalize(chosen);
        // The chosen languages first, then all others by their name in the language of the program.
        foreach(var (code,name) in TinyAsr.Languages.OrderByDescending(l=>selected.Contains(l.Code)).ThenBy(l=>Localization.T(l.Name),StringComparer.CurrentCultureIgnoreCase)){
            var box=new CheckBox{Name="Language_"+new string(code.Where(char.IsAsciiLetterOrDigit).ToArray()),Content=new TextBlock{Text=name},IsChecked=selected.Contains(code),MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(box,name);
            box.Checked+=(_,_)=>{foreach(var other in rows)if(other.Code!=code&&TinyAsr.Spoken(other.Code)==TinyAsr.Spoken(code))other.Box.IsChecked=false;Update();}; // one spelling per language
            box.Unchecked+=(_,_)=>Update();rows.Add((code,name,box));list.Children.Add(box);
        }
        Update();Loaded+=(_,_)=>SearchBox.Focus();
    }
    void Filter(){
        string wanted=SearchBox.Text.Trim();
        foreach(var row in rows)row.Box.Visibility=wanted.Length==0||row.Name.Contains(wanted,StringComparison.CurrentCultureIgnoreCase)||Localization.T(row.Name).Contains(wanted,StringComparison.CurrentCultureIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
    }
    void Update(){
        var codes=Chosen;ApplyButton.IsEnabled=codes.Length>0;if(codes.Length==0){summary.Text="Choose at least one language.";ApplyButton.Content="Apply";removeUnused.Visibility=Visibility.Collapsed;return;}
        long missing=TinyAsr.FilesFor(codes).Where(f=>!ModelStore.Present(f)).Sum(f=>f.Bytes);int packs=TinyAsr.PacksFor(codes).Length;
        summary.Text=(codes.Length==1?"1 language":codes.Length+" languages")+" · "+(packs==1?"1 package":packs+" packages")+" · "+(missing==0?"already on this PC":ModelStore.Size(missing)+" to download");
        ApplyButton.Content=missing==0?"Apply":"Apply and download";
        long unused=TinyAsr.Unused(codes).Sum(f=>f.Bytes);removeUnused.Visibility=unused>0?Visibility.Visible:Visibility.Collapsed;removeUnused.Content="Delete packages no longer needed · "+ModelStore.Size(unused);if(unused==0)removeUnused.IsChecked=false;
    }
    // Shows the window, saves the choice and downloads what is missing. True when the choice was applied.
    internal static bool Choose(Window owner,AppSettings settings,Action<string> status){
        var window=new TinyLanguageWindow(AppTheme.Mode(owner),settings.Recognition.Tiny.Languages){Owner=owner.IsVisible?owner:null};
        if(!(ShowForTest!=null?ShowForTest(window):window.ShowDialog()==true))return false;
        var codes=window.Chosen;if(codes.Length==0)return false;var before=settings.Recognition.Tiny.Languages;
        settings.Recognition.Tiny.Languages=codes;TinyAsr.Use(codes);
        try{settings.Save();}catch(Exception ex){settings.Recognition.Tiny.Languages=before;TinyAsr.Use(before);status("Could not save the languages: "+ex.Message);return false;}
        if(window.removeUnused.IsChecked==true)foreach(var file in TinyAsr.Unused(codes))try{File.Delete(ModelStore.PathOf(file));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){status("Could not delete "+file.Name+": "+ex.Message);}
        if(ModelStore.Installed(TinyAsr.Id))ModelStore.NotifyChanged();else status("Downloading TinyASR ("+ModelStore.Size(TinyAsr.FilesFor(codes).Where(f=>!ModelStore.Present(f)).Sum(f=>f.Bytes))+") · verified with SHA-256 before use");
        _=TinyAsr.Fetch();return true;
    }
}
