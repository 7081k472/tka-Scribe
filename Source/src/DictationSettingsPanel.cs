using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace TkaScribe;

// Settings › Dictation: shortcuts (with a note whether each one is free), how they work, sounds, the countdown before a prompt result is
// pasted, the prompts of the menu and a description of the user's own writing style.
internal sealed class DictationSettingsPanel : StackPanel
{
    readonly CheckBox enabled=new(){Name="DictationEnabled",Content="Dictation with shortcuts (default: on)",Margin=new Thickness(0,0,0,10)};
    internal readonly ShortcutBox PasteKey=new("DictationPasteShortcut"),PromptKey=new("DictationPromptShortcut");
    readonly ComboBox mode=new(){Name="DictationMode",Height=32,Margin=new Thickness(0,0,0,8)};
    internal readonly CheckBox StartSound=new(){Name="DictationStartSound",Content="Sound when the recording starts (default: on)",Margin=new Thickness(0,4,0,6)},StopSound=new(){Name="DictationStopSound",Content="Sound when the recording ends (default: on)",Margin=new Thickness(0,0,0,6)},TickSound=new(){Name="DictationTickSound",Content="Tick every second of the countdown before a prompt result is pasted (default: on)",Margin=new Thickness(0,0,0,10)};
    readonly ComboBox keep=new(){Name="DictationKeepModel",Height=32,Margin=new Thickness(0,0,8,8)};
    readonly ComboBox countdown=new(){Name="DictationCountdown",Height=32,Margin=new Thickness(0,0,0,8)};
    internal readonly CheckBox Correct=new(){Name="DictationCorrect",Content="Correct spelling and misheard words, using the glossary (default: off)",Margin=new Thickness(0,4,0,4),ToolTip="After recognition the summary model fixes spelling and words that were obviously misheard; glossary terms count as correct spellings. Nothing is reworded. Without a prompt this adds a few seconds; with a prompt it happens in the same step."};
    internal readonly TextBlock PasteKeyState=new(){Name="DictationPasteShortcutState",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,8),TextWrapping=TextWrapping.Wrap,Tag="keep"},PromptKeyState=new(){Name="DictationPromptShortcutState",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,8),TextWrapping=TextWrapping.Wrap,Tag="keep"};
    readonly string savedPaste,savedPrompt;
    readonly List<(TextBox Name,TextBox Text)> rows=new();readonly TextBox style=new(){Name="DictationStyle",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=90,MaxHeight=200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLength=4000,Padding=new Thickness(6)};
    static readonly int[] KeepMinutes=DictationOptions.KeepChoices;
    // 0.12.4 (from Handy): what happens around the paste, the loudspeakers while you speak, and how long the history is kept.
    internal readonly CheckBox AppendSpace=new(){Name="DictationAppendSpace",Content="Add a space after the pasted text (default: off)",Margin=new Thickness(0,4,0,6),ToolTip="The next dictation can follow straight on."},
        SubmitPlain=new(){Name="DictationSubmitPlain",Content="Press Enter after pasting a dictation without prompt (default: off)",Margin=new Thickness(0,0,0,6),ToolTip="Sends the text at once in chats such as Teams. Prompts have their own switch on the page Prompts & Style."},
        RemoveFillers=new(){Name="DictationRemoveFillers",Content="Remove hesitation sounds such as “äh”, “ähm”, “uh”, “hm” (default: on)",Margin=new Thickness(0,0,0,6),ToolTip="Only pure hesitation sounds are removed, instantly and without a model; words such as “also” or “um” stay."},
        MuteOutput=new(){Name="DictationMuteOutput",Content="Mute the loudspeakers while dictating (default: off)",Margin=new Thickness(0,0,0,10),ToolTip="Videos and calls do not run into the dictation. Not during a meeting recording, whose computer audio is being recorded. A loudspeaker that was already muted stays muted."},
        // 0.12.8.4 (user request 2026-12-04): start without any delay.
        KeepMicrophoneOpen=new(){Name="DictationKeepMicrophoneOpen",Content="Keep the microphone open for an instant start (default: off)",Margin=new Thickness(0,4,0,4),ToolTip="The dictation records from the moment you press the shortcut. Windows shows the microphone as in use all the time; a Bluetooth headset stays in its call mode (music sounds worse). Nothing is recorded or recognized outside a dictation."};
    // 0.15.2.1: how long the microphone stays open after a dictation, so the next one starts at once.
    internal readonly ComboBox MicrophoneMinutes=new(){Name="DictationMicrophoneMinutes",Height=32,Margin=new Thickness(0,0,0,8)};
    readonly ComboBox historyDays=new(){Name="DictationHistoryDays",Height=32,Margin=new Thickness(0,0,0,8)},historyMax=new(){Name="DictationHistoryMax",Height=32,Margin=new Thickness(0,0,0,8)};
    readonly List<CheckBox> submits=new();
    internal IReadOnlyList<CheckBox> PromptSubmits=>submits;
    static readonly string[] ModeNames=["Automatic · press to start and again to stop, or hold while speaking","Toggle · every press starts or stops","Hold · records while the keys are held"];
    internal IReadOnlyList<(TextBox Name,TextBox Text)> PromptRows=>rows;
    // Settings › Prompts & Style (its own page since 2026-12-02): the prompts, the writing style and how long the model stays loaded; stored by Store like the rest.
    internal readonly StackPanel PromptsPage=new(){Name="PromptsPanel"};
    internal DictationSettingsPanel(DictationOptions options,Func<string,int,TextBlock> label,Action? openHistory=null){
        options.Normalize();savedPaste=options.PasteShortcut;savedPrompt=options.PromptShortcut;
        Children.Add(label("Dictation",14));
        Children.Add(label("Anywhere in Windows: press the shortcut, speak, press it again. You hear a short sound at the start and at the end; a small window at the bottom of the screen shows the level and the recognized text. The text is pasted where the cursor is (the clipboard is restored afterwards). With the prompt shortcut a menu of your prompts appears instead: the summary model rewrites the dictation and the result is pasted. Dictation uses the transcription model chosen for transcription; during a recording it loads it a second time and pauses the microphone of the recording while you dictate (a note in the transcript marks that span). Every dictation is kept in the dictation history (page Dictation History or the tray menu). ✕ or Esc cancels a dictation at any time.",12));
        enabled.IsChecked=options.Enabled;Children.Add(enabled);
        Grid KeyRow(ShortcutBox box,TextBlock state){var row=new Grid();row.ColumnDefinitions.Add(new(){Width=new(260)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.Children.Add(box);Grid.SetColumn(state,1);row.Children.Add(state);return row;}
        Children.Add(label("Dictate and paste",12));PasteKey.Value=options.PasteShortcut;Children.Add(KeyRow(PasteKey,PasteKeyState));
        Children.Add(label("Dictate, then choose a prompt",12));PromptKey.Value=options.PromptShortcut;Children.Add(KeyRow(PromptKey,PromptKeyState));
        PasteKey.Changed+=CheckKeys;PromptKey.Changed+=CheckKeys;Loaded+=(_,_)=>CheckKeys();
        Children.Add(label("Click a box and press the new combination (with Ctrl, Alt or Win).",12));
        Children.Add(label("How the shortcut works",12));mode.ItemsSource=ModeNames;mode.SelectedIndex=Math.Max(0,Array.IndexOf(DictationOptions.Modes,options.Mode));Children.Add(mode);
        Children.Add(label("Keep the microphone open after a dictation",12));MicrophoneMinutes.ItemsSource=DictationOptions.MicrophoneChoices.Select(m=>m==0?"Off · close it at once":m+" minutes"+(m==5?" (default)":"")).ToArray();MicrophoneMinutes.SelectedIndex=Array.IndexOf(DictationOptions.MicrophoneChoices,options.MicrophoneMinutes);if(MicrophoneMinutes.SelectedIndex<0)MicrophoneMinutes.SelectedIndex=Array.IndexOf(DictationOptions.MicrophoneChoices,5);System.Windows.Automation.AutomationProperties.SetName(MicrophoneMinutes,"Keep the microphone open after a dictation");Children.Add(MicrophoneMinutes);
        KeepMicrophoneOpen.IsChecked=options.KeepMicrophoneOpen;Children.Add(KeepMicrophoneOpen);Children.Add(label("Opening the microphone takes about a second on many devices, on Bluetooth headsets up to about 2 seconds; the start sound tells you when it records. While it stays open the next dictation starts at once, but Windows shows the microphone as in use and a Bluetooth headset stays in its call mode. Audio outside a dictation is discarded at once, never stored.",12));
        Correct.IsChecked=options.CorrectText;Children.Add(Correct);Children.Add(label("Uses the summary model and the terms from Settings › Glossary. Only spelling, punctuation and obviously misheard words change; wording, order and tone stay. Without a prompt a dictation takes about 1–3 seconds longer (estimate).",12));
        Children.Add(label("Pasting",14));AppendSpace.IsChecked=options.AppendSpace;SubmitPlain.IsChecked=options.SubmitPlain;RemoveFillers.IsChecked=options.RemoveFillers;MuteOutput.IsChecked=options.MuteOutput;
        Children.Add(RemoveFillers);Children.Add(AppendSpace);Children.Add(SubmitPlain);Children.Add(MuteOutput);
        Children.Add(label("Sounds",14));StartSound.IsChecked=options.StartSound;StopSound.IsChecked=options.StopSound;TickSound.IsChecked=options.CountdownTicks;Children.Add(StartSound);Children.Add(StopSound);Children.Add(TickSound);
        Children.Add(label("Countdown before a prompt result is pasted",12));countdown.ItemsSource=DictationOptions.Countdowns.Select(s=>s==0?"Off · paste at once":s+" seconds"+(s==3?" (default)":"")).ToArray();countdown.SelectedIndex=Math.Max(0,Array.IndexOf(DictationOptions.Countdowns,options.CountdownSeconds));Children.Add(countdown);
        Children.Add(label("Time to click into the place where the text belongs, with a soft tick per second. The text goes into the window that is in front when the countdown ends; Enter pastes at once, ✕ or Esc keeps it in the clipboard.",12));
        Children.Add(label("Dictation History",14));
        Children.Add(label("Keep dictations for",12));historyDays.ItemsSource=DictationOptions.HistoryDayChoices.Select(d=>d==0?"Always (default)":d+" days").ToArray();historyDays.SelectedIndex=Math.Max(0,Array.IndexOf(DictationOptions.HistoryDayChoices,options.HistoryDays));Children.Add(historyDays);
        Children.Add(label("Keep at most",12));historyMax.ItemsSource=DictationOptions.HistoryCountChoices.Select(n=>n==0?"No limit (default)":n+" dictations").ToArray();historyMax.SelectedIndex=Math.Max(0,Array.IndexOf(DictationOptions.HistoryCountChoices,options.HistoryMax));Children.Add(historyMax);
        Children.Add(label("Older dictations are deleted with their text and audio when a new one is saved and when you apply the settings. This cannot be undone.",12));
        PromptsPage.Children.Add(label("Prompts",14));
        PromptsPage.Children.Add(label("Up to six prompts appear in the menu after the prompt shortcut, numbered 1 to 6. Empty rows are left out. Tick ⏎ to press Enter after the result is pasted, for example to send a Teams message at once.",12));
        for(int i=0;i<DictationOptions.MaxPrompts;i++){
            var p=i<options.Prompts.Count?options.Prompts[i]:null;
            var grid=new Grid{Margin=new Thickness(0,0,0,8)};grid.ColumnDefinitions.Add(new(){Width=new(24)});grid.ColumnDefinitions.Add(new(){Width=new(170)});grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            var number=new TextBlock{Text=(i+1).ToString(),FontFamily=AppTheme.UiFont,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,6,0,0)};AppTheme.Bind(number,TextBlock.ForegroundProperty,"Accent");grid.Children.Add(number);
            var name=new TextBox{Name="DictationPromptName"+(i+1),Text=p?.Name??"",MaxLength=40,Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Top};Grid.SetColumn(name,1);grid.Children.Add(name);
            var text=new TextBox{Name="DictationPromptText"+(i+1),Text=p?.Text??"",MaxLength=2000,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=30,MaxHeight=110,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6,4,6,4)};Grid.SetColumn(text,2);grid.Children.Add(text);
            System.Windows.Automation.AutomationProperties.SetName(name,$"Name of prompt {i+1}");System.Windows.Automation.AutomationProperties.SetName(text,$"Instruction of prompt {i+1}");
            var submit=new CheckBox{Name="DictationPromptSubmit"+(i+1),Content="⏎",IsChecked=p?.Submit==true,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(10,6,0,0),ToolTip="Press Enter after pasting the result (sends it in chats such as Teams)"};System.Windows.Automation.AutomationProperties.SetName(submit,$"Press Enter after prompt {i+1}");Grid.SetColumn(submit,3);grid.Children.Add(submit);submits.Add(submit);
            rows.Add((name,text));PromptsPage.Children.Add(grid);
        }
        var reset=new Button{Content="Reset prompts to defaults",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,12)};reset.Click+=(_,_)=>{var d=DictationOptions.DefaultPrompts();for(int i=0;i<rows.Count;i++){rows[i].Name.Text=i<d.Count?d[i].Name:"";rows[i].Text.Text=i<d.Count?d[i].Text:"";submits[i].IsChecked=false;}};PromptsPage.Children.Add(reset);
        PromptsPage.Children.Add(label("My writing style",14));
        PromptsPage.Children.Add(label("Describe how you write, as precisely as needed: greeting and sign-off, formal or informal (Sie/du), tone, sentence length, emojis yes or no, words and phrases you use or avoid. Prompts that mention your style, and messages and e-mails in your name, follow this description.",12));
        style.Text=options.WritingStyle;System.Windows.Automation.AutomationProperties.SetName(style,"Description of my writing style");PromptsPage.Children.Add(style);
        PromptsPage.Children.Add(label("Keep the models ready after a dictation (summary model and a transcription model for the next dictation)",12));keep.ItemsSource=KeepMinutes.Select(m=>m==0?"Right away · frees the memory at once":m<0?"Never · until the program ends":"After "+m+" minutes"+(m==10?" (default)":"")).ToArray();keep.SelectedIndex=Array.IndexOf(KeepMinutes,options.KeepModelMinutes);if(keep.SelectedIndex<0)keep.SelectedIndex=Array.IndexOf(KeepMinutes,10);PromptsPage.Children.Add(keep);
        PromptsPage.Children.Add(label("The summary model is loaded while you speak with the prompt shortcut. While it stays loaded the next prompt starts at once, but it needs memory (about 1.5 GB for the fast model, more for the larger ones). “Right away” saves memory; every prompt then loads it again while you speak.",12));
    }
    // Writes the choices into the settings; throws with a message when a shortcut is not usable.
    internal void Store(AppSettings settings){
        var paste=Shortcut.Parse(PasteKey.Value)??throw new InvalidDataException("The dictation shortcut is not valid. Use Ctrl, Alt or Win with a key.");
        var prompt=Shortcut.Parse(PromptKey.Value)??throw new InvalidDataException("The prompt shortcut is not valid. Use Ctrl, Alt or Win with a key.");
        if(paste==prompt)throw new InvalidDataException("The two dictation shortcuts must be different.");
        // A changed shortcut must be free; an unchanged one is kept as it is (another program may have taken it meanwhile: the status line says so).
        foreach(var (shortcut,saved,other) in new[]{(paste,savedPaste,prompt),(prompt,savedPrompt,paste)})
            if(shortcut.ToString()!=Shortcut.Parse(saved)?.ToString()&&ShortcutCheck.Of(shortcut,other) is var r&&r!=ShortcutCheck.Result.Free)throw new InvalidDataException("The dictation shortcut "+shortcut+" cannot be used: "+ShortcutCheck.Text(r)+".");
        var prompts=rows.Select((r,i)=>(r,i)).Where(x=>x.r.Name.Text.Trim().Length>0&&x.r.Text.Text.Trim().Length>0).Select(x=>new DictationPrompt{Name=x.r.Name.Text.Trim(),Text=x.r.Text.Text.Trim(),Submit=submits[x.i].IsChecked==true}).ToList();
        if(prompts.Count==0)throw new InvalidDataException("Keep at least one prompt with a name and an instruction (Settings › Dictation).");
        var d=settings.Dictation;d.Enabled=enabled.IsChecked==true;d.PasteShortcut=paste.ToString();d.PromptShortcut=prompt.ToString();d.Mode=DictationOptions.Modes[Math.Max(0,mode.SelectedIndex)];d.CorrectText=Correct.IsChecked==true;d.StartSound=StartSound.IsChecked==true;d.StopSound=StopSound.IsChecked==true;d.CountdownTicks=TickSound.IsChecked==true;
        d.Prompts=prompts;d.WritingStyle=style.Text.Trim();d.CountdownSeconds=DictationOptions.Countdowns[Math.Max(0,countdown.SelectedIndex)];d.KeepModelMinutes=KeepMinutes[Math.Max(0,keep.SelectedIndex)];
        d.AppendSpace=AppendSpace.IsChecked==true;d.SubmitPlain=SubmitPlain.IsChecked==true;d.RemoveFillers=RemoveFillers.IsChecked==true;d.MuteOutput=MuteOutput.IsChecked==true;d.KeepMicrophoneOpen=KeepMicrophoneOpen.IsChecked==true;d.MicrophoneMinutes=DictationOptions.MicrophoneChoices[Math.Max(0,MicrophoneMinutes.SelectedIndex)];
        d.HistoryDays=DictationOptions.HistoryDayChoices[Math.Max(0,historyDays.SelectedIndex)];d.HistoryMax=DictationOptions.HistoryCountChoices[Math.Max(0,historyMax.SelectedIndex)];d.Normalize();
    }
    // The note beside each shortcut box: free, the other shortcut, a Windows shortcut or taken by another program.
    internal void CheckKeys(){
        var paste=Shortcut.Parse(PasteKey.Value);var prompt=Shortcut.Parse(PromptKey.Value);
        void Show(TextBlock state,Shortcut? s,Shortcut? other){
            if(s==null){state.Text="not a valid shortcut";AppTheme.Bind(state,TextBlock.ForegroundProperty,"ErrorText");return;}
            var r=ShortcutCheck.Of(s,other);state.Text=ShortcutCheck.Text(r);AppTheme.Bind(state,TextBlock.ForegroundProperty,r==ShortcutCheck.Result.Free?"SuccessText":"ErrorText");
        }
        Show(PasteKeyState,paste,prompt);Show(PromptKeyState,prompt,paste);
    }
}
// A box that records a key combination: click it and press the keys. Backspace or Delete restores the previous combination.
internal sealed class ShortcutBox : TextBox
{
    string value="";
    internal string Value{get=>value;set{this.value=value;Text=Shortcut.Parse(value)?.ToString()??value;Changed?.Invoke();}}
    internal event Action? Changed;
    internal ShortcutBox(string name){Name=name;IsReadOnly=true;IsReadOnlyCaretVisible=false;Height=32;Margin=new Thickness(0,0,0,8);Width=260;HorizontalAlignment=HorizontalAlignment.Left;VerticalContentAlignment=VerticalAlignment.Center;Padding=new Thickness(8,2,8,2);FontFamily=AppTheme.UiFont;ToolTip="Click and press the new key combination";System.Windows.Automation.AutomationProperties.SetName(this,name=="DictationPasteShortcut"?"Shortcut: dictate and paste":"Shortcut: dictate and choose a prompt");}
    protected override void OnPreviewKeyDown(KeyEventArgs e){
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key is Key.Tab){base.OnPreviewKeyDown(e);return;}
        e.Handled=true;if(key is Key.Back or Key.Delete||key==Key.Escape){Value=value;return;}
        var combo=Shortcut.From(Keyboard.Modifiers,key);if(combo!=null)Value=combo.ToString();else Text=string.Join("+",Modifiers())+"+…";
    }
    static IEnumerable<string> Modifiers(){var m=Keyboard.Modifiers;if(m.HasFlag(ModifierKeys.Control))yield return "Ctrl";if(m.HasFlag(ModifierKeys.Alt))yield return "Alt";if(m.HasFlag(ModifierKeys.Shift))yield return "Shift";if(m.HasFlag(ModifierKeys.Windows))yield return "Win";}
    // True while a shortcut is being typed: the program's own shortcuts are released meanwhile (DictationController.WhileSettingsOpen).
    internal static event Action<bool>? Typing;
    internal static void RaiseTyping(bool on)=>Typing?.Invoke(on);
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnGotKeyboardFocus(e);RaiseTyping(true);}
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e){Text=Shortcut.Parse(value)?.ToString()??value;base.OnLostKeyboardFocus(e);RaiseTyping(false);}
    // Tests: a combination as if it had been pressed.
    internal void Press(ModifierKeys mods,Key key){var combo=Shortcut.From(mods,key);if(combo!=null)Value=combo.ToString();}
}
