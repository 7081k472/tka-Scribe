using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
namespace TkaScribe;

// 0.12.6: the help chat of Scribe Helper; questions are typed below, answers stream in as the local summary model writes them. Three example
// questions help with the start; "Open the manual" shows the full manual; a running answer can be stopped.
// 0.12.7 (user decision 2026-12-03): a panel inside the main window instead of a window of its own. It opens right above the helper figure,
// so it is always on the monitor of the main window and moves with it. Closing it (✕, Esc, or the figure again) ends the conversation:
// the next opening starts empty.
internal sealed class HelpPanel : Border
{
    readonly HelpAssistant assistant;readonly Action close;readonly StackPanel messages=new();readonly ScrollViewer scroller;readonly TextBox question=new(){Name="HelpQuestion",FontSize=14,Padding=new Thickness(6,4,6,4),VerticalContentAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,MaxHeight=90,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly Button ask=new(){Name="HelpAsk",Content="Ask",Margin=new Thickness(6,0,0,0),MinWidth=64};readonly TextBlock state=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
    readonly List<(string Question,string Answer)> earlier=new();CancellationTokenSource? running;
    internal static readonly string[] Examples=["How do I start the translation?","How do I turn a dictation into an e-mail?","Where are my recordings saved?"];
    internal bool Answering=>running!=null;internal string LastAnswer {get;private set;}="";internal IReadOnlyList<HelpNote> LastNotes {get;private set;}=[];internal Task Current {get;private set;}=Task.CompletedTask;
    internal int Questions=>earlier.Count+(running!=null?1:0);
    internal Button CloseButton {get;}
    // 0.12.8.3 (user request 2026-12-04): a note in the head when the summary model is small (under 6 billion parameters), and "Go to setting"
    // below an answer whose topic is changed in the settings; it opens the settings on that page.
    readonly TextBlock smallModel=new(){Name="HelpSmallModel",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
    readonly Action<int>? openSettings;
    internal TextBlock SmallModelNote=>smallModel;
    internal int SettingButtons {get;private set;}
    readonly ModelCards.Chip chip=new(ModelStore.Summary);internal ModelCards.Chip ModelChip=>chip;
    internal void ShowModel()=>chip.Show(assistant.ModelTitle.Split(" · ")[0],!assistant.ModelInstalled?"missing":assistant.Preparing?"loading":"ready",assistant.ModelId);
    internal HelpPanel(HelpAssistant assistant,Action close,Action<int>? openSettings=null){
        this.assistant=assistant;this.close=close;this.openSettings=openSettings;Name="HelpPanel";BorderThickness=new Thickness(1);CornerRadius=new CornerRadius(8);Padding=new Thickness(14,12,14,12);Focusable=false;
        AppTheme.Bind(this,BackgroundProperty,"Bg");AppTheme.Bind(this,BorderBrushProperty,"Accent");
        var root=new DockPanel();Child=root;
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        CloseButton=MainWindow.IconButton("","Close Scribe Helper · the next question starts a new conversation");CloseButton.Name="HelpClose";CloseButton.Margin=new Thickness(8,0,0,0);CloseButton.VerticalAlignment=VerticalAlignment.Top;CloseButton.Click+=(_,_)=>close();DockPanel.SetDock(CloseButton,Dock.Right);head.Children.Add(CloseButton);
        var bot=new HelperBot(compact:true){Margin=new Thickness(0,2,10,0),VerticalAlignment=VerticalAlignment.Top};DockPanel.SetDock(bot,Dock.Left);head.Children.Add(bot);
        var titles=new StackPanel();head.Children.Add(titles);titles.Children.Add(new TextBlock{Text="Scribe Helper",FontSize=14,FontWeight=FontWeights.SemiBold});
        var sub=new TextBlock{Text="Questions about using tka-Scribe · answered on this PC by the summary model from the built-in help notes",FontSize=12,TextWrapping=TextWrapping.Wrap};AppTheme.Bind(sub,TextBlock.ForegroundProperty,"Muted");titles.Children.Add(sub);
        AppTheme.Bind(smallModel,TextBlock.ForegroundProperty,"AttentionText");titles.Children.Add(smallModel);
        var bottom=new StackPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var row=new DockPanel();DockPanel.SetDock(ask,Dock.Right);row.Children.Add(ask);row.Children.Add(question);bottom.Children.Add(row);ask.SetResourceReference(StyleProperty,"PrimaryButton");
        AutomationProperties.SetName(question,"Your question to Scribe Helper");AutomationProperties.SetName(ask,"Ask Scribe Helper");AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");bottom.Children.Add(state);
        var manual=new Button{Name="HelpManual",Content="Open the manual",HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(8,2,8,2)};manual.Click+=(_,_)=>{if(Window.GetWindow(this) is Window w)ManualWindow.ShowFor(w,manual);};
        // 0.14.0.0 (user request 2026-12-09): the model that answers, as a chip like in the main window (dot: installed / loaded).
        chip.Role.Text="Helper";chip.Arrow.Visibility=Visibility.Collapsed;
        var chipBox=new Border{Name="HelpModelChip",CornerRadius=new CornerRadius(ModelCards.ChipRadius),Padding=new Thickness(10,2,10,2),Height=30,Child=chip.Content,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
        AppTheme.Bind(chipBox,Border.BackgroundProperty,"Selection");AutomationProperties.SetName(chipBox,"Model of Scribe Helper");DockPanel.SetDock(chipBox,Dock.Right);
        var foot=new DockPanel{Margin=new Thickness(0,6,0,0)};foot.Children.Add(chipBox);foot.Children.Add(manual);bottom.Children.Add(foot);
        assistant.Changed+=()=>Dispatcher.BeginInvoke(new Action(ShowModel));ShowModel();
        scroller=new ScrollViewer{Content=messages,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        var card=new Border{Child=scroller,Padding=new Thickness(10),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        Start();
        ask.Click+=(_,_)=>{if(running!=null)running.Cancel();else Send();};
        question.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(running==null)Send();}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;if(running!=null)running.Cancel();else close();}};
        AutomationProperties.SetName(this,"Scribe Helper");
    }
    // The greeting and the example questions: the state of a new conversation.
    void Start(){
        bool small=assistant.SmallModel;smallModel.Visibility=small?Visibility.Visible:Visibility.Collapsed;
        smallModel.Text=small?$"Please note: the selected model ({assistant.ModelTitle}) is small, so mistakes are more likely. A larger summary model (Summary chip) answers more reliably.":"";
        messages.Children.Clear();NoteButtons=0;SettingButtons=0;LastAnswer="";LastNotes=[];earlier.Clear();state.Text="";question.Text="";
        Bubble("Hello! I am Scribe Helper. Ask me how something works in tka-Scribe, for example:",false);
        var examples=new WrapPanel{Name="HelpExamples",Margin=new Thickness(0,0,0,8)};foreach(string example in Examples){var b=new Button{Content=example,Margin=new Thickness(0,0,6,6),Padding=new Thickness(8,2,8,2)};b.Click+=(_,_)=>{question.Text=example;Send();};examples.Children.Add(b);}messages.Children.Add(examples);
        if(!assistant.ModelInstalled)Bubble("No summary model is installed, so I answer with the matching help note as it is. Download one with the Summary chip for answers in your own words.",false);
    }
    // Closing ends the conversation: a running answer stops and the next opening shows only the greeting.
    internal void Reset(){running?.Cancel();running=null;ask.Content="Ask";Current=Task.CompletedTask;Start();}
    internal void FocusQuestion()=>Dispatcher.BeginInvoke(new Action(()=>question.Focus()),System.Windows.Threading.DispatcherPriority.Input);
    TextBlock Bubble(string text,bool mine){
        var block=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14};var border=new Border{Child=block,Padding=new Thickness(10,6,10,6),CornerRadius=new CornerRadius(8),Margin=mine?new Thickness(40,0,0,8):new Thickness(0,0,40,8),HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left};
        AppTheme.Bind(border,Border.BackgroundProperty,mine?"Control":"Bg");AppTheme.Bind(block,TextBlock.ForegroundProperty,"Ink");messages.Children.Add(border);scroller?.ScrollToEnd();return block;
    }
    // The model's answer is AI text; the checked note it comes from can be shown below it (English, as written in the help notes).
    internal int NoteButtons {get;private set;}
    void NoteButton(HelpNote note){
        var note_text=new TextBlock{Text=note.Answer,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,40,8),Visibility=Visibility.Collapsed};AppTheme.Bind(note_text,TextBlock.ForegroundProperty,"Muted");
        var show=new Button{Content="Show the help note: "+note.Title,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,-4,0,8),Padding=new Thickness(6,1,6,1),FontSize=12,FontWeight=FontWeights.Normal,Name="HelpNoteToggle"};
        show.Click+=(_,_)=>{bool open=note_text.Visibility!=Visibility.Visible;note_text.Visibility=open?Visibility.Visible:Visibility.Collapsed;show.Content=(open?"Hide the help note: ":"Show the help note: ")+note.Title;if(open)note_text.BringIntoView();};
        messages.Children.Add(show);messages.Children.Add(note_text);NoteButtons++;
    }
    void SettingButton(string? page){
        int index=page==null?-1:HelpSettings.Page(page);if(index<0||openSettings==null)return;
        var go=new Button{Name="HelpGoToSetting",Content="Go to setting · "+SettingsWindow.PagePath(index),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,-4,0,8),Padding=new Thickness(6,1,6,1),FontSize=12,FontWeight=FontWeights.Normal,ToolTip="Opens the settings on this page"};
        AutomationProperties.SetName(go,"Go to setting: "+SettingsWindow.PagePath(index));go.Click+=(_,_)=>openSettings(index);messages.Children.Add(go);SettingButtons++;
    }
    internal void PreviewConversation(string question,string answer){Bubble(question,true);Bubble(answer,false);var notes=HelpNotes.Find(question);if(notes.Count>0){SettingButton(new HelpAnswer("",notes,true).Setting);NoteButton(notes[0]);state.Text="From the help notes: "+string.Join(" · ",notes.Select(n=>n.Title));}}
    internal void Send(){
        string text=question.Text.Trim();if(text.Length==0||running!=null)return;question.Text="";Localization.Keep(Bubble(text,true));var answer=Localization.Keep(Bubble("…",false));
        var cancel=running=new CancellationTokenSource();ask.Content="Stop";state.Text="Thinking …";Current=Answer(text,answer,cancel);
    }
    async Task Answer(string text,TextBlock answer,CancellationTokenSource cancel){
        try{
            var result=await assistant.Ask(text,earlier,value=>Dispatcher.InvokeAsync(()=>{if(running==cancel){answer.Text=value;state.Text="Writing …";scroller.ScrollToEnd();}}),message=>Dispatcher.InvokeAsync(()=>{if(running==cancel)state.Text=message;}),cancel.Token);
            if(running!=cancel)return; // the conversation was closed meanwhile
            answer.Text=result.Text;LastAnswer=result.Text;LastNotes=result.Notes;earlier.Add((text,result.Text));
            state.Text=result.Notes.Count>0?"From the help notes: "+string.Join(" · ",result.Notes.Take(3).Select(n=>n.Title))+(result.FromModel?"":" · shown as written"):result.OffTopic?"Not a question about tka-Scribe · not meant seriously":"";
            SettingButton(result.Setting);
            if(result.FromModel&&result.Notes.Count>0)NoteButton(result.Notes[0]);
        }catch(OperationCanceledException){if(running==cancel){answer.Text=answer.Text=="…"?Localization.T("Stopped."):answer.Text+" …";state.Text="Stopped";}}
        catch(Exception ex){if(running==cancel){var notes=HelpNotes.Find(text);answer.Text=HelpNotes.Plain(notes,text,assistant.Settings);SettingButton(new HelpAnswer("",notes,false).Setting);LastAnswer=answer.Text;LastNotes=notes;state.Text="The summary model did not answer ("+ex.Message+") · shown the matching help note";}}
        finally{if(running==cancel){running=null;ask.Content="Ask";scroller.ScrollToEnd();if(IsVisible)question.Focus();}cancel.Dispose();}
    }
}
