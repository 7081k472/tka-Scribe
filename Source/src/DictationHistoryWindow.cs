using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// Dictation history: every dictation in the Dictations folder with its text, the prompt result and the recording. Text and result can be
// copied again, the recording played, and a dictation rewritten with another prompt. Shown on the page Settings › Dictation History and
// in its own window (tray menu).
internal sealed class DictationHistoryPanel : DockPanel
{
    readonly AppSettings settings;readonly Func<DictationPrompt,string,Action<string>,Task<string>>? rewrite;
    readonly ListBox list=new(){Name="DictationList",Width=250,Margin=new Thickness(0,0,12,0),MinHeight=200};
    readonly TextBox text=new(){Name="DictationTextBox",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=90,MaxHeight=220,Padding=new Thickness(6)};
    readonly TextBox result=new(){Name="DictationResultBox",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=90,MaxHeight=220,Padding=new Thickness(6)};
    readonly TextBlock resultLabel=new(){FontSize=12,Margin=new Thickness(0,10,0,4)};readonly TextBlock info=new(){FontSize=12,Margin=new Thickness(0,0,0,8),TextWrapping=TextWrapping.Wrap};
    readonly Button play=new(){Name="DictationPlay",Content="▶ Play",Margin=new Thickness(0,0,6,6)};readonly ComboBox prompts=new(){Name="DictationRewritePrompt",Width=170,Margin=new Thickness(0,0,6,6)};readonly Button again=new(){Name="DictationRewrite",Content="Rewrite",Margin=new Thickness(0,0,6,6)};
    NAudio.Wave.WaveOut? player;NAudio.Wave.AudioFileReader? reader;
    internal int Count=>list.Items.Count;
    internal Button PlayButton=>play;
    internal DictationHistoryPanel(AppSettings settings,Func<DictationPrompt,string,Action<string>,Task<string>>? rewrite,bool fillHeight){
        this.settings=settings;this.rewrite=rewrite;LastChildFill=true;
        var note=new TextBlock{Text="Every dictation from "+DictationHistory.Folder(settings)+": play the recording, copy the text or the result again, or rewrite it with another prompt.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12),Tag="keep"};AppTheme.Bind(note,TextBlock.ForegroundProperty,"Muted");SetDock(note,Dock.Top);Children.Add(note);
        var footer=new WrapPanel{Margin=new Thickness(0,8,0,0)};SetDock(footer,Dock.Bottom);Children.Add(footer);
        var copyText=new Button{Name="DictationCopyText",Content="Copy text",Margin=new Thickness(0,0,6,6)};var copyResult=new Button{Name="DictationCopyResult",Content="Copy result",Margin=new Thickness(0,0,6,6)};var folder=new Button{Content="Open folder",Margin=new Thickness(0,0,18,6)};var refresh=new Button{Name="DictationReload",Content="Reload",Margin=new Thickness(0,0,6,6)};
        footer.Children.Add(play);footer.Children.Add(copyText);footer.Children.Add(copyResult);footer.Children.Add(refresh);footer.Children.Add(folder);footer.Children.Add(prompts);footer.Children.Add(again);
        SetDock(list,Dock.Left);if(!fillHeight)list.Height=360;Children.Add(list);AppTheme.Bind(list,Control.BackgroundProperty,"Control");AppTheme.Bind(list,Control.ForegroundProperty,"Ink");AppTheme.Bind(list,Control.BorderBrushProperty,"Line");AppTheme.Bind(info,TextBlock.ForegroundProperty,"Muted");AppTheme.Bind(resultLabel,TextBlock.ForegroundProperty,"Muted");
        var detail=new StackPanel();detail.Children.Add(info);detail.Children.Add(text);detail.Children.Add(resultLabel);detail.Children.Add(result);Children.Add(detail);
        prompts.ItemsSource=settings.Dictation.Prompts.Select(p=>p.Name).ToArray();prompts.SelectedIndex=0;System.Windows.Automation.AutomationProperties.SetName(prompts,"Prompt for rewriting");again.IsEnabled=rewrite!=null;
        list.SelectionChanged+=(_,_)=>Show();
        copyText.Click+=(_,_)=>{if(Selected is {} r)TextPaste.Copy(r.Text);};copyResult.Click+=(_,_)=>{if(Selected is {} r&&(r.Result??r.Corrected) is {} value)TextPaste.Copy(value);};refresh.Click+=(_,_)=>Reload();
        folder.Click+=(_,_)=>{try{string f=DictationHistory.Folder(settings);Directory.CreateDirectory(f);Process.Start(new ProcessStartInfo(f){UseShellExecute=true});}catch(Exception ex){if(Window.GetWindow(this) is {} w)NoticeWindow.Show(w,ex.Message,"Dictation History");}};
        play.Click+=(_,_)=>Play();again.Click+=async(_,_)=>await Rewrite();
        Unloaded+=(_,_)=>StopPlaying();IsVisibleChanged+=(_,_)=>{if(IsVisible)Reload();else StopPlaying();};
        Reload();
    }
    DictationRecord? Selected=>(list.SelectedItem as ListBoxItem)?.Tag as DictationRecord;
    internal void Reload(){
        string? keep=Selected?.Path;list.Items.Clear();
        foreach(var r in DictationHistory.Load(DictationHistory.Folder(settings))){
            string first=r.Shown.Replace('\n',' ');if(first.Length>60)first=first[..57]+" …";
            var item=new ListBoxItem{Tag=r,Padding=new Thickness(6,4,6,4)};var stack=new StackPanel();
            var when=new TextBlock{Text=r.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm")+(r.PromptName!=null?" · "+r.PromptName:""),FontSize=12};AppTheme.Bind(when,TextBlock.ForegroundProperty,"Muted");stack.Children.Add(when);
            var line=new TextBlock{Text=first.Length==0?"(no speech recognized)":first,FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis};AppTheme.Bind(line,TextBlock.ForegroundProperty,"Ink");stack.Children.Add(line);item.Content=stack;list.Items.Add(item);
            if(r.Path==keep)list.SelectedItem=item;
        }
        if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=0;
        if(list.Items.Count==0){info.Text="No dictations yet. Press "+settings.Dictation.PasteShortcut+" anywhere to dictate, or "+settings.Dictation.PromptShortcut+" to choose a prompt afterwards.";text.Text="";result.Text="";resultLabel.Text="";play.IsEnabled=false;}
        Show();
    }
    void Show(){
        StopPlaying();var r=Selected;if(r==null)return;
        info.Text=r.Time.ToLocalTime().ToString("dddd, dd.MM.yyyy HH:mm:ss")+" · "+r.Seconds.ToString("0.0")+" s · "+r.Model+(r.Pasted!=null?" · pasted":"");
        text.Text=r.Text;resultLabel.Text=r.Result!=null?"RESULT · "+r.PromptName:r.Corrected!=null?"CORRECTED · spelling and misheard words":"RESULT · no prompt used";result.Text=r.Result??r.Corrected??"";play.IsEnabled=DictationHistory.AudioOf(r)!=null;
    }
    internal void Play(){
        if(player!=null){StopPlaying();return;}var r=Selected;string? file=r==null?null:DictationHistory.AudioOf(r);if(file==null)return;
        try{reader=new NAudio.Wave.AudioFileReader(file);player=new NAudio.Wave.WaveOut();player.Init(reader);player.PlaybackStopped+=(_,_)=>Dispatcher.InvokeAsync(StopPlaying);player.Play();play.Content="■ Stop";}
        catch(Exception ex){StopPlaying();if(Window.GetWindow(this) is {} w)NoticeWindow.Show(w,"The recording cannot be played: "+ex.Message,"Dictation History");}
    }
    internal bool Playing=>player!=null;
    internal void StopPlaying(){var p=player;player=null;try{p?.Stop();}catch(Exception fault){Faults.Note("dictation playback",fault);}p?.Dispose();reader?.Dispose();reader=null;play.Content="▶ Play";}
    async Task Rewrite(){
        var r=Selected;if(r==null||rewrite==null||prompts.SelectedIndex<0||r.Text.Length==0)return;var prompt=settings.Dictation.Prompts[prompts.SelectedIndex];
        again.IsEnabled=false;resultLabel.Text="RESULT · "+prompt.Name+" · writing …";
        try{string value=await rewrite(prompt,r.Text,partial=>Dispatcher.InvokeAsync(()=>result.Text=partial));r.PromptName=prompt.Name;r.PromptText=prompt.Text;r.Result=value;DictationHistory.Write(r);Reload();}
        catch(Exception ex){resultLabel.Text="RESULT · "+prompt.Name+" · failed: "+ex.Message;}
        finally{again.IsEnabled=true;}
    }
}
internal sealed class DictationHistoryWindow : Window
{
    readonly DictationHistoryPanel panel;
    internal int Count=>panel.Count;
    internal void Reload()=>panel.Reload();
    internal DictationHistoryWindow(AppSettings settings,string theme,Func<DictationPrompt,string,Action<string>,Task<string>>? rewrite){
        Title="Dictation History · tka-Scribe";Width=860;Height=560;MinWidth=560;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterOwner;FontFamily=AppTheme.UiFont;FontSize=14;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=root;
        var heading=new TextBlock{Text="Dictation History",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)};AppTheme.Bind(heading,TextBlock.ForegroundProperty,"Ink");DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        panel=new DictationHistoryPanel(settings,rewrite,true);root.Children.Add(panel);Closed+=(_,_)=>panel.StopPlaying();
    }
}
