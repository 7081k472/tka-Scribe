using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
namespace TkaScribe;

// "Search all meetings" (header of the extended view, Ctrl+F in both views): the meetings on the left, newest first; on the right the passages of
// the chosen one with the words marked. The passages can be selected and copied; every text and the folder can be opened.
internal sealed class MeetingSearchWindow : Window
{
    readonly MeetingSearch search;readonly DispatcherTimer pause=new(){Interval=TimeSpan.FromMilliseconds(250)};CancellationTokenSource? running;
    readonly TextBox query=new(){Name="MeetingSearchQuery",Height=30,Padding=new Thickness(8,4,8,4)};
    readonly TextBlock hint=new(){Text="Search in transcripts, summaries, translations and screen texts",IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,8,0),TextTrimming=TextTrimming.CharacterEllipsis};
    readonly TextBlock status=new(){Name="MeetingSearchStatus",FontSize=12,Margin=new Thickness(0,8,0,8),TextWrapping=TextWrapping.Wrap};
    readonly ListBox list=new(){Name="MeetingSearchList",Width=250,Margin=new Thickness(0,0,12,0)};
    readonly RichTextBox passages=new(){Name="MeetingSearchPassages",IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(1),Padding=new Thickness(6,4,6,4),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Button openText=new(){Name="MeetingSearchOpenText",Content="Open text",Margin=new Thickness(0,0,8,0),IsEnabled=false},openFolder=new(){Name="MeetingSearchOpenFolder",Content="Open folder",IsEnabled=false};
    // Rows like those of the drop-down lists: rounded, tinted when chosen.
    const string RowStyle="<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'><Setter Property='Margin' Value='0,0,0,2'/><Setter Property='Padding' Value='8,4,8,4'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='Row' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource Selection}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Row' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
    string[] words=[];
    // Tests replace the program that opens a file or folder.
    internal Action<string> Open=path=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true})?.Dispose();
    internal static void ShowFor(Window owner,AppSettings settings,FrameworkElement? anchor=null){
        var window=owner.OwnedWindows.OfType<MeetingSearchWindow>().FirstOrDefault();
        if(window==null){window=new(settings.ArchiveFolder,AppTheme.Mode(owner)){Owner=owner};WindowPlacement.PlaceNear(window,owner,anchor);window.Show();}
        else{if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();}
        window.query.Focus();window.query.SelectAll();
    }
    internal MeetingSearchWindow(string folder,string theme){
        search=new(folder);Title="Search All Meetings · tka-Scribe";Width=860;Height=600;MinWidth=560;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=Page=root;
        var heading=title=new TextBlock{Text="Search All Meetings",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)};AppTheme.Bind(heading,TextBlock.ForegroundProperty,"Ink");DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var field=new Grid();field.Children.Add(query);AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");field.Children.Add(hint);DockPanel.SetDock(field,Dock.Top);root.Children.Add(field);AutomationProperties.SetName(query,"Search all meetings");
        query.ToolTip="Several words must all occur in one text of a meeting. \"Words in quotation marks\" are searched exactly as they stand.";
        AppTheme.Bind(status,TextBlock.ForegroundProperty,"Muted");AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);DockPanel.SetDock(status,Dock.Top);root.Children.Add(status);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};footer.Children.Add(openText);footer.Children.Add(openFolder);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        DockPanel.SetDock(list,Dock.Left);root.Children.Add(list);AutomationProperties.SetName(list,"Meetings found");list.ItemContainerStyle=(Style)XamlReader.Parse(RowStyle);list.Padding=new Thickness(4);AppTheme.Bind(list,Control.BackgroundProperty,"Card");AppTheme.Bind(list,Control.ForegroundProperty,"Ink");AppTheme.Bind(list,Control.BorderBrushProperty,"Line");ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        AppTheme.Bind(passages,Control.BackgroundProperty,"Card");AppTheme.Bind(passages,Control.BorderBrushProperty,"Line");AutomationProperties.SetName(passages,"Passages found");root.Children.Add(passages);passages.Document=NewPage();
        query.TextChanged+=(_,_)=>{hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;pause.Stop();pause.Start();};
        pause.Tick+=async(_,_)=>{pause.Stop();await Run();};
        query.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;pause.Stop();await Run();}else if(e.Key==Key.Down&&list.Items.Count>0){e.Handled=true;if(list.SelectedIndex<0)list.SelectedIndex=0;(list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem)?.Focus();}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;query.Focus();query.SelectAll();}};
        list.SelectionChanged+=(_,_)=>ShowMeeting();list.MouseDoubleClick+=(_,_)=>OpenText();
        openText.Click+=(_,_)=>OpenText();openFolder.Click+=(_,_)=>{if(Selected is {} m)TryOpen(m.Folder);};
        root.Loaded+=async(_,_)=>await Run();Closed+=(_,_)=>{pause.Stop();running?.Cancel();};
    }
    // The window layout "Sheet" shows the content on its page: without the heading and the margins of the window.
    internal DockPanel Page {get;private set;}=null!;TextBlock title=null!;
    internal void Embed(){Content=null;Page.Margin=new Thickness(0);AppTheme.Bind(Page,Panel.BackgroundProperty,"Clear");title.Visibility=Visibility.Collapsed;}
    FlowDocument NewPage(){var page=new FlowDocument{PagePadding=new Thickness(0),FontFamily=AppTheme.UiFont,FontSize=14};page.SetResourceReference(FlowDocument.ForegroundProperty,"Ink");return page;}
    MeetingSearch.Meeting? Selected=>(list.SelectedItem as ListBoxItem)?.Tag as MeetingSearch.Meeting;
    internal IReadOnlyList<MeetingSearch.Meeting> Results=>list.Items.OfType<ListBoxItem>().Select(i=>(MeetingSearch.Meeting)i.Tag).ToArray();
    internal string Status=>status.Text;internal string Shown=>new TextRange(passages.Document.ContentStart,passages.Document.ContentEnd).Text;internal int Marked {get;private set;}
    internal TextBox Query=>query;internal ListBox List=>list;internal Button TextButton=>openText;internal Button FolderButton=>openFolder;
    // The texts are read when the window opens and brought up to date with every search.
    internal async Task Run(){
        running?.Cancel();var mine=running=new();
        try{
            if(search.Count==0)status.Text="Reading the saved meetings …";
            await search.Refresh(mine.Token);var wanted=MeetingSearch.Words(query.Text);var found=await search.Find(wanted,mine.Token);
            if(mine.IsCancellationRequested)return;words=wanted;Fill(found);
        }catch(OperationCanceledException){}
        catch(Exception ex){Faults.Note("searching the meetings",ex);status.Text="The search failed: "+ex.Message;}
    }
    static string Counted(int n,string one,string many)=>n==1?"1 "+one:n+" "+many;
    void Fill(IReadOnlyList<MeetingSearch.Meeting> found){
        string? keep=Selected?.Folder;list.Items.Clear();
        foreach(var m in found){
            var stack=new StackPanel();var when=Line(m.Start.ToString("dd.MM.yyyy HH:mm")+(m.Minutes>0?" · "+m.Minutes+" min":""),12,"Muted");stack.Children.Add(when);
            var topic=Line(m.Topic.Length>0?m.Topic:"No topic",14,"Ink");if(m.Topic.Length>0)Localization.Keep(topic);stack.Children.Add(topic);
            stack.Children.Add(Line(m.Hits==0?"Found in the topic":Counted(m.Hits,"hit","hits")+" · "+string.Join(" · ",m.Texts.Select(t=>MeetingSearch.Name(t.Kind)).Distinct()),12,"Muted"));
            var item=new ListBoxItem{Tag=m,Content=stack};AutomationProperties.SetName(item,m.Start.ToString("dd.MM.yyyy HH:mm")+" "+m.Topic);list.Items.Add(item);if(m.Folder==keep)list.SelectedItem=item;
        }
        if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=0;
        status.Text=!MeetingSearch.Enough(words)?(search.Count==0?"No saved meetings yet.":Counted(search.Count,"saved meeting","saved meetings")+" · Type at least two letters."):found.Count==0?"Nothing found.":Counted(found.Count,"meeting","meetings")+" · "+Counted(found.Sum(m=>m.Hits),"hit","hits");
        ShowMeeting();
    }
    static TextBlock Line(string text,double size,string colour){var line=new TextBlock{Text=text,FontSize=size,TextTrimming=TextTrimming.CharacterEllipsis};AppTheme.Bind(line,TextBlock.ForegroundProperty,colour);return line;}
    void ShowMeeting(){
        var page=NewPage();Marked=0;var m=Selected;openText.IsEnabled=m?.Texts.Count>0;openFolder.IsEnabled=m!=null;
        if(m!=null)foreach(var text in m.Texts){
            var title=new Paragraph{FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,page.Blocks.Count==0?0:16,0,4)};title.Inlines.Add(new Run(Localization.T(MeetingSearch.Name(text.Kind))+" · "+Localization.T(Counted(text.Hits,"hit","hits"))+" · "));
            var link=new Hyperlink(new Run(Localization.T("Open text"))){ToolTip=Path.GetFileName(text.Path)};link.SetResourceReference(TextElement.ForegroundProperty,"AccentLabel");link.Click+=(_,_)=>TryOpen(text.Path);title.Inlines.Add(link);page.Blocks.Add(title);
            foreach(var passage in text.Passages){
                if(passage.Heading.Length>0){var head=new Paragraph(new Run(passage.Heading)){FontSize=12,Margin=new Thickness(0,8,0,0)};head.SetResourceReference(TextElement.ForegroundProperty,"Muted");page.Blocks.Add(head);}
                page.Blocks.Add(Highlight(passage.Text,passage.Heading.Length>0?0:8));
            }
            if(text.Passages.Count==MeetingSearch.PassagesPerText){var more=new Paragraph(new Run(Localization.T("Only the first passages are shown; open the text to see all."))){FontSize=12,Margin=new Thickness(0,8,0,0)};more.SetResourceReference(TextElement.ForegroundProperty,"Muted");page.Blocks.Add(more);}
        }
        passages.Document=page;passages.ScrollToHome();
    }
    Paragraph Highlight(string text,double above){
        var line=new Paragraph{Margin=new Thickness(0,above,0,0)};int at=0;
        foreach(var (start,length) in MeetingSearch.Marks(text,words)){
            if(start>at)line.Inlines.Add(new Run(text[at..start]));
            var mark=new Run(text.Substring(start,length)){FontWeight=FontWeights.SemiBold};mark.SetResourceReference(TextElement.BackgroundProperty,"OrangeMuted");line.Inlines.Add(mark);Marked++;at=start+length;
        }
        if(at<text.Length)line.Inlines.Add(new Run(text[at..]));return line;
    }
    void OpenText(){if(Selected?.Texts.FirstOrDefault() is {} text)TryOpen(text.Path);}
    void TryOpen(string path){try{Open(path);}catch(Exception ex){NoticeWindow.Show(GetWindow(Page)??this,ex.Message,"Search all meetings");}}
}