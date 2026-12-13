using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
namespace TkaScribe;

// Small window next to the transcript tools: one box per detected speaker. A name typed in replaces "Speaker n" everywhere. The window
// stays open while the meeting runs (new speakers appear in it) and takes no room in the main window.
// Only speakers that hold paragraphs are listed (2026-11-29). A name recognized from a saved voice is shown in light grey inside the empty
// box: it is used only after ✓ (or when the user types it); ✕ withdraws it for this meeting.
internal sealed class SpeakerNamesWindow : Window
{
    readonly Func<IReadOnlyList<int>> speakers;readonly Func<int,string> nameOf;readonly Action<int,string> setName;
    readonly StackPanel list=new();readonly Dictionary<int,TextBox> boxes=new();readonly Dictionary<int,TextBlock> hints=new();readonly Dictionary<int,Button> confirms=new(),rejects=new(),plays=new(),pickers=new();
    readonly Func<int,string>? suggestionOf;readonly Func<int,bool>? hasClip;readonly Action<int>? confirm,play,reject;bool updating;
    internal int BoxCount=>boxes.Count;
    internal TextBox? Box(int speaker)=>boxes.GetValueOrDefault(speaker);internal Button? ConfirmButton(int speaker)=>confirms.GetValueOrDefault(speaker);internal Button? RejectButton(int speaker)=>rejects.GetValueOrDefault(speaker);internal Button? PlayButton(int speaker)=>plays.GetValueOrDefault(speaker);internal Button? PickButton(int speaker)=>pickers.GetValueOrDefault(speaker);
    // 0.12.7: the people with a saved voice, offered with ▾ beside each box (tests pass their own list).
    internal Func<IReadOnlyList<string>> KnownPeople {get;set;}=()=>{var store=VoiceProfiles.Shared;return store.ReadOnly?[]:store.Profiles.Select(p=>p.Name).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToList();};
    // The menu of ▾ for one speaker (made when it opens; tests read it).
    internal ContextMenu KnownMenu(int speaker){
        var menu=new ContextMenu{Name="KnownPeople"+(speaker+1)};var people=KnownPeople();
        if(people.Count==0){menu.Items.Add(new MenuItem{Header="No saved voices yet · type a name; the voice is remembered after Stop",IsEnabled=false});return menu;}
        foreach(string person in people){var item=new MenuItem{Header=person,Tag=person};item.Click+=(_,_)=>Choose(speaker,person);menu.Items.Add(item);}
        return menu;
    }
    // Choosing a known person names the speaker like typing it: after Stop the voice of this meeting is learned for that person, as a new
    // variant when it sounds different (another microphone, a headset, more distance).
    internal void Choose(int speaker,string person){if(boxes.TryGetValue(speaker,out var box)){box.Text=person;box.Focus();box.CaretIndex=box.Text.Length;}}
    // The light grey suggestion shown in an empty box ("" when there is none or it is hidden by typed text).
    internal string ShownSuggestion(int speaker)=>hints.TryGetValue(speaker,out var hint)&&hint.Visibility==Visibility.Visible?hint.Text:"";
    internal SpeakerNamesWindow(string theme,Func<IReadOnlyList<int>> speakers,Func<int,string> nameOf,Action<int,string> setName,Func<int,string>? suggestionOf=null,Action<int>? confirm=null,Func<int,bool>? hasClip=null,Action<int>? play=null,Action<int>? reject=null){
        this.speakers=speakers;this.nameOf=nameOf;this.setName=setName;this.suggestionOf=suggestionOf;this.confirm=confirm;this.hasClip=hasClip;this.play=play;this.reject=reject;
        Title="Speaker names · tka-Scribe";Width=350;SizeToContent=SizeToContent.Height;MaxHeight=460;MinHeight=120;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.Manual;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(14)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=root;
        var intro=new TextBlock{Text="Type a name for each speaker or choose a known person with ▾. It replaces “Speaker n” in the transcript, also for earlier paragraphs. Choose the known person also when the voice was not recognised today (other microphone, headset, more distance): after Stop it is learned as another sound of that person. A grey name was recognized from a saved voice: it is only used after ✓, ✕ dismisses it. Speaker recognition is experimental.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};AppTheme.Bind(intro,TextBlock.ForegroundProperty,"Muted");DockPanel.SetDock(intro,Dock.Top);root.Children.Add(intro);
        var footer=new TextBlock{Text="Enter or Esc closes this window.",FontSize=12,Margin=new Thickness(0,8,0,0)};AppTheme.Bind(footer,TextBlock.ForegroundProperty,"Muted");DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){Close();e.Handled=true;}};
        RefreshList();
    }
    // Adds boxes for speakers found since the window was opened; with rebuild (or when a listed speaker no longer holds paragraphs) the boxes are made again.
    internal void RefreshList(bool rebuild=false){
        var present=speakers();
        if(!rebuild)foreach(int gone in boxes.Keys.Where(k=>!present.Contains(k)).ToArray()){
            if(boxes[gone].Parent is Grid row)list.Children.Remove(row);boxes.Remove(gone);hints.Remove(gone);confirms.Remove(gone);rejects.Remove(gone);plays.Remove(gone);pickers.Remove(gone);
        }
        if(rebuild){boxes.Clear();hints.Clear();confirms.Clear();rejects.Clear();plays.Clear();pickers.Clear();list.Children.Clear();}
        if(present.Count==0&&list.Children.Count==0){var none=new TextBlock{Name="NoSpeakers",Text="No speaker detected yet. They appear here as soon as someone is recognized.",FontSize=14,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};list.Children.Add(none);return;}
        if(present.Count>0&&list.Children.Count>0&&list.Children[0] is TextBlock&&boxes.Count==0)list.Children.Clear();
        foreach(int i in present){
            if(boxes.ContainsKey(i)){Sync(i);continue;}int index=i;
            var row=new Grid{Margin=new Thickness(0,0,0,6)};row.ColumnDefinitions.Add(new(){Width=new(86)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});for(int c=0;c<4;c++)row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            var label=new TextBlock{Text="Speaker "+(i+1),FontSize=14,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(label);
            var box=new TextBox{Name="SpeakerName"+(i+1),MaxLength=30,Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,2,6,2),Text=nameOf(i)};Grid.SetColumn(box,1);row.Children.Add(box);
            System.Windows.Automation.AutomationProperties.SetName(box,$"Name of speaker {i+1}");
            var hint=new TextBlock{FontSize=14,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(9,0,6,0),IsHitTestVisible=false,TextTrimming=TextTrimming.CharacterEllipsis};AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");Grid.SetColumn(hint,1);row.Children.Add(hint);hints[i]=hint;
            box.TextChanged+=(_,_)=>{if(!updating)setName(index,box.Text);Sync(index);};boxes[i]=box;
            var pick=new Button{Name="PickSpeaker"+(i+1),Content=Iconography.Create("\uE70D",16),Width=24,Height=30,Margin=new Thickness(2,0,0,0),Padding=new Thickness(0),ToolTip="Choose a known person · also when the voice sounds different today (other microphone, headset, distance)"};System.Windows.Automation.AutomationProperties.SetName(pick,$"Choose a known person for speaker {i+1}");
            pick.Click+=(_,_)=>{var menu=KnownMenu(index);menu.PlacementTarget=pick;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;pick.ContextMenu=menu;menu.IsOpen=true;};Grid.SetColumn(pick,2);row.Children.Add(pick);pickers[i]=pick;
            var listen=new Button{Name="PlaySpeaker"+(i+1),Content=Iconography.Create("\uE768",16),Width=30,Height=30,Margin=new Thickness(4,0,0,0),Padding=new Thickness(0),ToolTip="Listen to a sample of this voice"};System.Windows.Automation.AutomationProperties.SetName(listen,$"Play a sample of speaker {i+1}");
            listen.Click+=(_,_)=>play?.Invoke(index);Grid.SetColumn(listen,3);row.Children.Add(listen);plays[i]=listen;
            var ok=new Button{Name="ConfirmSpeaker"+(i+1),Content=Iconography.Create("\uE73E",16),Width=30,Height=30,Margin=new Thickness(4,0,0,0),Padding=new Thickness(0),ToolTip="Use the suggested name · the voice is remembered"};System.Windows.Automation.AutomationProperties.SetName(ok,$"Confirm the suggested name of speaker {i+1}");
            ok.Click+=(_,_)=>confirm?.Invoke(index);Grid.SetColumn(ok,4);row.Children.Add(ok);confirms[i]=ok;
            var no=new Button{Name="RejectSpeaker"+(i+1),Content=Iconography.Create("\uE711",16),Width=30,Height=30,Margin=new Thickness(4,0,0,0),Padding=new Thickness(0),ToolTip="Dismiss the suggested name for this meeting"};System.Windows.Automation.AutomationProperties.SetName(no,$"Dismiss the suggested name of speaker {i+1}");
            no.Click+=(_,_)=>reject?.Invoke(index);Grid.SetColumn(no,5);row.Children.Add(no);rejects[i]=no;
            Sync(i);list.Children.Add(row);
        }
        Loaded+=FocusFirst;
    }
    // Keeps a box in step with the main window (a suggestion arrives, is confirmed or withdrawn) without counting as typing.
    void Sync(int i){
        if(!boxes.TryGetValue(i,out var box))return;string want=nameOf(i);
        if(box.Text!=want&&!box.IsKeyboardFocused){updating=true;try{box.Text=want;}finally{updating=false;}}
        string suggestion=suggestionOf?.Invoke(i)??"";bool pending=suggestion.Length>0;
        if(hints.TryGetValue(i,out var hint)){hint.Text=suggestion;hint.Visibility=pending&&box.Text.Length==0?Visibility.Visible:Visibility.Collapsed;}
        if(confirms.TryGetValue(i,out var ok))ok.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        if(rejects.TryGetValue(i,out var no))no.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        if(plays.TryGetValue(i,out var listen))listen.Visibility=hasClip?.Invoke(i)==true?Visibility.Visible:Visibility.Collapsed;
    }
    void FocusFirst(object? sender,RoutedEventArgs e){Loaded-=FocusFirst;var empty=boxes.OrderBy(p=>p.Key).Select(p=>p.Value).FirstOrDefault(b=>b.Text.Length==0)??boxes.Values.FirstOrDefault();empty?.Focus();}
}
