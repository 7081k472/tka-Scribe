using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
namespace TkaScribe;

// 0.15.0.1 (user request 2026-12-12): program language English (default) or German, chosen in Settings · General and applied at once.
// The code keeps writing English; every text shown in a TextBlock (labels, buttons, menus, list entries, tool tips, notes) and every window
// title is looked up in assets/i18n/de.json when it is shown or changed. Values (combo box items, settings) stay English, so nothing that is
// saved or compared changes. Texts that combine parts ("A · B", several lines) are translated part by part when at least one part is
// known; unknown parts (names, models, values) are kept. Content (transcript, translation, summary, dictated text, notes) is marked Keep and never translated.
internal static class Localization
{
    internal const string English="English",German="Deutsch";
    internal static readonly string[] Languages=[English,German];
    internal static bool IsGerman {get;private set;}
    internal static string Code=>IsGerman?"de":"en";
    static Dictionary<string,string> toGerman=new(StringComparer.Ordinal),toEnglish=new(StringComparer.Ordinal);
    static readonly Dictionary<string,string> anyCase=new(StringComparer.OrdinalIgnoreCase); // headings are written in Title Case (Titles)
    static List<(Regex English,string German,Regex Back,string Forward)> patterns=new();
    static bool loaded,installed;
    // Texts shown in German without a translation (design review: --ui-preview … --german --missing <file>).
    internal static readonly SortedSet<string> Missing=new(StringComparer.Ordinal);internal static string? LoadError;
    // 0.15.1.3: parts of combined texts that stayed English (names and values are listed too; the review sorts them out).
    internal static readonly SortedSet<string> MissingParts=new(StringComparer.Ordinal);
    internal static readonly DependencyProperty KeepProperty=DependencyProperty.RegisterAttached("Keep",typeof(bool),typeof(Localization),new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.Inherits));
    internal static T Keep<T>(T element) where T:DependencyObject{element.SetValue(KeepProperty,true);return element;}
    internal static string Normalize(string? value)=>value is German or "German" or "de"?German:English;

    internal static void Set(string? language){
        bool german=Normalize(language)==German;if(german)Load();
        if(german==IsGerman)return;IsGerman=german;
        if(Application.Current is {} app)foreach(Window window in app.Windows)Retranslate(window);Changed?.Invoke();
    }
    // Texts outside WPF (tray menu, taskbar list, Windows dialogs) are translated by those who show them, again after a change of language.
    internal static event Action? Changed;
    internal static bool Ask(string text,string title)=>MessageBox.Show(T(text),T(title),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    static void Load(){
        if(loaded)return;loaded=true;
        try{
            using var stream=typeof(Localization).Assembly.GetManifestResourceStream("TkaScribe.i18n.de.json")!;
            var file=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(stream)!;
            foreach(var p in file["texts"].EnumerateObject()){string de=p.Value.GetString()!;toGerman[p.Name]=de;toEnglish.TryAdd(de,p.Name);anyCase.TryAdd(p.Name,de);}
            if(file.TryGetValue("patterns",out var list))foreach(var item in list.EnumerateArray()){
                string en=item[0].GetString()!,de=item[1].GetString()!;
                patterns.Add((new Regex("^"+en+"$",RegexOptions.CultureInvariant),de,new Regex("^"+Reverse(en,de)+"$",RegexOptions.CultureInvariant),Forward(en)));
            }
        }catch(Exception ex){Faults.Note("program language",ex);LoadError=ex.Message;}
    }
    // A pattern "Screen (?<n>\d+) · …" with German "Bildschirm ${n} · …": the way back matches the German text with the same groups.
    static string Reverse(string en,string de){
        var groups=Regex.Matches(en,@"\(\?<(\w+)>((?:[^()]|\([^()]*\))*)\)").ToDictionary(m=>m.Groups[1].Value,m=>m.Value);
        var parts=Regex.Split(de,@"(\$\{\w+\})");
        return string.Concat(parts.Select(p=>Regex.Match(p,@"^\$\{(\w+)\}$") is {Success:true} m&&groups.TryGetValue(m.Groups[1].Value,out var g)?g:Regex.Escape(p)));
    }
    static string Forward(string en)=>Regex.Replace(en,@"\(\?<(\w+)>(?:[^()]|\([^()]*\))*\)",m=>"${"+m.Groups[1].Value+"}").Replace("\\","");

    // The text in the current language (English texts are the keys; German texts are turned back when English is chosen again).
    internal static string T(string? text){
        if(string.IsNullOrEmpty(text))return text??"";
        if(!loaded)return text;
        return IsGerman?Sizes(Translate(text,true)??text,true):Original(text);
    }
    // The English original of a shown text (code that compares what a TextBlock shows).
    internal static string Original(string? text){if(string.IsNullOrEmpty(text)||!loaded)return text??"";string dots=Sizes(text,false);return Sizes(Translate(text,false)??Translate(dots,false)??dots,false);}
    // 0.15.4.2: data sizes with the decimal sign of the language ("18.3 GB" is shown as "18,3 GB"); version numbers and model names have no unit and stay.
    static readonly Regex DotSize=SizePattern("."),CommaSize=SizePattern(",");
    static Regex SizePattern(string sign)=>new(@"(?<![\d.,])(\d{1,4})"+Regex.Escape(sign)+@"(\d{1,2})(?=(?: (?:of|von) \d{1,4}(?:[.,]\d{1,2})?)? (?:TB|GB|MB|KB|GiB|MiB)\b)",RegexOptions.CultureInvariant);
    static string Sizes(string text,bool german)=>german?DotSize.Replace(text,"$1,$2"):CommaSize.Replace(text,"$1.$2");
    static readonly string[] Joints=["\n"," · "," › "," · ",": ","; "," – "," — ",". "];
    static string? Translate(string text,bool german){
        var map=german?toGerman:toEnglish;
        if(map.TryGetValue(text,out var direct))return direct;
        if(german&&anyCase.TryGetValue(text,out direct))return direct;
        // 0.15.1.3: "Show the help note: X" is split at ": " and its first part is stored with the colon; "· loading" is a state after a name
        if(map.TryGetValue(text+":",out var withColon)&&withColon.EndsWith(':'))return withColon[..^1];
        if(text.StartsWith("· ")&&text.Length>2&&Translate(text[2..],german) is {} afterDot)return "· "+afterDot;
        if(text.Trim() is var trimmed&&trimmed.Length<text.Length&&trimmed.Length>0){var inner=Translate(trimmed,german);if(inner!=null)return text.Replace(trimmed,inner);}
        foreach(var (en,de,back,forward) in patterns){
            var m=(german?en:back).Match(text);if(!m.Success)continue;
            string result=german?de:forward;
            foreach(Group g in m.Groups)if(!int.TryParse(g.Name,out _))result=result.Replace("${"+g.Name+"}",Translate(g.Value,german)??g.Value);
            return result;
        }
        // 0.15.1.3: two known texts joined by code ("<model description> <extra sentence>"): the longest known sentence at the start, then the rest
        if(text.Length>40)foreach(var key in SentenceKeys(german))if(text.Length>key.Length+1&&text[key.Length]==' '&&text.StartsWith(key,StringComparison.Ordinal)){string rest=text[(key.Length+1)..];return map[key]+" "+(Translate(rest,german)??rest);}
        foreach(string joint in Joints){
            if(!text.Contains(joint))continue;
            var parts=text.Split(joint);var done=new string[parts.Length];bool any=false;
            for(int i=0;i<parts.Length;i++){
                string part=parts[i];
                if(part.Length==0||Neutral(part)){done[i]=part;continue;}
                var t=Translate(part,german);if(t==null){if(joint==". "&&i==parts.Length-1&&part.EndsWith('.')&&Translate(part[..^1],german) is {} cut){done[i]=cut+".";any=true;continue;}done[i]=part;if(german&&Regex.IsMatch(part,"[A-Za-z]{3}")&&!toEnglish.ContainsKey(part))MissingParts.Add(part);continue;} // unknown parts (names, models, values) stay
                done[i]=t;any=true;
            }
            if(any)return string.Join(joint,done);
        }
        if(text.EndsWith('.')&&text.Length>1&&map.TryGetValue(text[..^1],out var noDot))return noDot+".";
        if(text.EndsWith('…')&&text.Length>1&&map.TryGetValue(text[..^1],out var noDots))return noDots+"…";
        if(text.EndsWith(':')&&text.Length>1&&map.TryGetValue(text[..^1],out var noColon))return noColon+":";
        return null;
    }
    static string[]? sentenceKeysDe,sentenceKeysEn;
    static string[] SentenceKeys(bool german)=>german?sentenceKeysDe??=Sentences(toGerman):sentenceKeysEn??=Sentences(toEnglish);
    static string[] Sentences(Dictionary<string,string> map)=>map.Keys.Where(k=>k.Length>20&&k.EndsWith('.')&&!k.Contains('\n')).OrderByDescending(k=>k.Length).ToArray();
    // Numbers, sizes, times, shortcuts, model names: the same in both languages.
    static bool Neutral(string part)=>Regex.IsMatch(part,@"^[\d\s.,:%×x/+\-–()≈~<>=°]*(ms|s|GB|MB|KB|px|dB|Hz|kHz|%|×)?[\d\s.,:%×x/+\-–()≈~]*$")||KeepAsIs.Contains(part.Trim());
    internal static readonly HashSet<string> KeepAsIs=new(StringComparer.Ordinal){"tka-Scribe","TinyASR","Parakeet","Whisper","Cohere","Vulkan","CUDA","CPU","GPU","SSD","RAM","NPU","MP3","MP4","JPEG","PNG","OCR","AC","OK","Ctrl","Alt","Shift","Win"};

    // Installed once: every TextBlock and window is translated when it gets its size (before it is drawn) and whenever its text changes.
    // 0.15.2.2 (user report 2026-12-23: "Start recording" in the German program): this used Loaded until then, but WPF raises Loaded only in
    // parts of the tree that hold a handler of their own, so many labels were never watched and stayed English after their next change.
    // SizeChanged reaches every element; a binding of the text to an own property reports later changes and is released with the element.
    internal static void Install(){
        if(installed)return;installed=true;
        EventManager.RegisterClassHandler(typeof(TextBlock),FrameworkElement.SizeChangedEvent,new SizeChangedEventHandler((sender,_)=>{var text=(TextBlock)sender;if((bool)text.GetValue(KeepProperty))return;Watch(text,TextBlock.TextProperty);Apply(text);}),true);
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.SizeChangedEvent,new SizeChangedEventHandler((sender,_)=>{var window=(Window)sender;Watch(window,Window.TitleProperty);ApplyTitle(window);}),true);
    }
    static readonly DependencyProperty SeenProperty=DependencyProperty.RegisterAttached("Seen",typeof(string),typeof(Localization),new PropertyMetadata(null,(d,_)=>{if(applying)return;if(d is TextBlock text)Apply(text);else if(d is Window window)ApplyTitle(window);}));
    static void Watch(DependencyObject element,DependencyProperty property){
        if(System.Windows.Data.BindingOperations.GetBindingExpressionBase(element,SeenProperty)==null)
            System.Windows.Data.BindingOperations.SetBinding(element,SeenProperty,new System.Windows.Data.Binding{Path=new PropertyPath(property),RelativeSource=System.Windows.Data.RelativeSource.Self,Mode=System.Windows.Data.BindingMode.OneWay});
    }
    static bool applying;
    static void ApplyTitle(Window window){string t=IsGerman?T(window.Title):Titles.Case(T(window.Title));if(t!=window.Title){applying=true;try{window.Title=t;}finally{applying=false;}}}
    static void Apply(TextBlock text){
        if(!loaded||(bool)text.GetValue(KeepProperty))return;
        applying=true;
        try{
            if(text.Inlines.Count>1||text.Inlines.FirstInline is not (null or Run)){foreach(var run in Runs(text.Inlines).ToArray()){string t=T(run.Text); /* a copy: the new text changes the collection (crash 2026-12-14) */ if(t!=run.Text)run.Text=t;}}
            else{string t=T(text.Text);if(!IsGerman&&Titles.Is(text))t=Titles.Case(t);if(t!=text.Text)text.SetCurrentValue(TextBlock.TextProperty,t);else if(IsGerman&&System.Text.RegularExpressions.Regex.IsMatch(t,"[A-Za-z]{3}")&&!toEnglish.ContainsKey(t))Missing.Add(t);}
        }finally{applying=false;}
    }
    static IEnumerable<Run> Runs(InlineCollection inlines){foreach(var inline in inlines){if(inline is Run run)yield return run;else if(inline is Span span)foreach(var inner in Runs(span.Inlines))yield return inner;}}
    // A change of language: everything already shown is translated again (popups and pages that open later translate when they load).
    static void Retranslate(Window window){ApplyTitle(window);ApplyTree(window);}
    internal static void ApplyTree(DependencyObject root){foreach(var item in Tree(root).ToArray())if(item is TextBlock text)Apply(text);}
    static IEnumerable<DependencyObject> Tree(DependencyObject parent){
        yield return parent;
        int n=parent is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetChildrenCount(parent):0;
        for(int i=0;i<n;i++)foreach(var c in Tree(VisualTreeHelper.GetChild(parent,i)))yield return c;
    }
}
