using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
namespace TkaScribe;

// "Transcribe files": choose audio or video files, the transcription model, whether speakers are labelled, whether a summary is written
// (and with which model: greyed out without a summary) and where the results go: the transcript folder (default), the folder of each
// original file or a chosen folder. Every file gets its own folder with transcript (and summary). The models apply to this job only;
// the folder choice is remembered for the next job.
internal sealed class FileTranscriptionWindow : Window
{
    readonly AppSettings settings;
    readonly CheckBox speakers=new(){Name="FileSpeakers",Content="Recognize speakers (Speaker 1, 2, …)",Margin=new Thickness(0,4,0,6)};
    readonly CheckBox summary=new(){Name="FileSummary",Content="Also write a summary",Margin=new Thickness(0,0,0,6)};
    readonly StackPanel list=new();readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,8,0,0)},intro=new(){TextWrapping=TextWrapping.Wrap,FontSize=14,Margin=new Thickness(0,0,0,12)};
    readonly ProgressBar progress=new(){Height=6,Minimum=0,Maximum=1,Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
    readonly Button add=new(){Content="Add files …",Padding=new Thickness(12,4,12,4),Margin=new Thickness(0,0,8,0)},start=new(){Name="StartFileTranscription",Content="Start",Padding=new Thickness(14,4,14,4),Margin=new Thickness(0,0,8,0),IsEnabled=false},open=new(){Content="Open folder",Padding=new Thickness(12,4,12,4),Margin=new Thickness(0,0,8,0),Visibility=Visibility.Collapsed},close=new(){Content="Close",IsCancel=true,Padding=new Thickness(12,4,12,4)};
    // Models for this job only: the choices do not change the settings of the main window.
    readonly ComboBox recognitionChoice=new(){Name="FileRecognitionModel",Height=30,Margin=new Thickness(0,0,0,8)},summaryChoice=new(){Name="FileSummaryModel",Height=30,Margin=new Thickness(24,0,0,8)},destinationChoice=new(){Name="FileDestination",Height=30,Margin=new Thickness(0,0,0,8)};
    readonly string[] recognitionIds,summaryFiles;
    // 0.12: the models are chosen with the same chips and cards as in the main window; the drop-downs only hold the choice for this job.
    readonly RecognitionPicker recognitionChip;readonly SummaryModelPicker summaryChip;
    internal RecognitionPicker RecognitionChip=>recognitionChip;internal SummaryModelPicker SummaryChip=>summaryChip;
    readonly List<string> files=new();readonly Dictionary<string,TextBlock> states=new();
    // Destination list: transcript folder, folder of the original file, the chosen folder (once one was chosen) and "Choose a folder …".
    readonly List<(FileDestination Kind,string? Folder)> destinations=new();string? chosenFolder;int destinationShown;bool choosing;
    // Tests replace the folder dialog.
    internal Func<string?>? FolderPicker;
    // A copy of the settings with the models chosen for one job; the original stays untouched.
    internal static AppSettings Effective(AppSettings source,string recognitionId,string? summaryFile){
        var copy=System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(source))!;
        copy.Recognition.Select(recognitionId);if(summaryFile!=null)copy.Summary.Model=summaryFile;return copy;
    }
    internal AppSettings JobSettings()=>Effective(settings,recognitionIds[Math.Max(0,recognitionChoice.SelectedIndex)],summaryFiles.Length==0?null:summaryFiles[Math.Max(0,summaryChoice.SelectedIndex)]);
    internal FileTranscriptionOptions JobOptions(){var (kind,folder)=destinations[Math.Clamp(destinationChoice.SelectedIndex,0,destinations.Count-1)];return new(speakers.IsChecked==true,summary.IsChecked==true,kind,folder);}
    internal ComboBox SummaryModelBox=>summaryChoice;internal CheckBox SummaryBox=>summary;internal CheckBox SpeakersBox=>speakers;internal ComboBox DestinationBox=>destinationChoice;internal ComboBox RecognitionBox=>recognitionChoice;
    CancellationTokenSource? cancel;string? lastFolder;bool running,closeWhenDone,finished;
    internal bool Running=>running;
    internal FileTranscriptionWindow(AppSettings settings,string theme,IEnumerable<string>? initial=null){
        this.settings=settings;Title="Transcribe Files · tka-Scribe";Width=Math.Min(640,SystemParameters.WorkArea.Width*.92);Height=Math.Min(720,SystemParameters.WorkArea.Height*.92);MinWidth=420;MinHeight=380;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(MainWindow.Styles));AppTheme.Apply(this,theme);
        var root=new DockPanel{Margin=new Thickness(16)};AppTheme.Bind(root,Panel.BackgroundProperty,"Bg");Content=Page=root;
        intro.Text="Choose audio or video files, the models and where the results go. The models apply only to this job; the models of the main window stay as they are. Every file gets a folder of its own.";AppTheme.Bind(intro,TextBlock.ForegroundProperty,"Secondary");
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);top.Children.Add(intro);
        recognitionIds=ModelStore.Of(ModelStore.Recognition).Where(p=>ModelStore.Installed(p.Id)).Select(p=>p.Id).ToArray();if(recognitionIds.Length==0)recognitionIds=[settings.Recognition.SelectedModel];
        recognitionChoice.ItemsSource=recognitionIds.Select(Models.Name).ToArray();recognitionChoice.SelectedIndex=Math.Max(0,Array.IndexOf(recognitionIds,settings.Recognition.SelectedModel));DefaultMark.Index(recognitionChoice,Array.IndexOf(recognitionIds,new ModelOptions().SelectedModel));System.Windows.Automation.AutomationProperties.SetName(recognitionChoice,"Transcription model for these files");
        var summaryPackages=ModelStore.Of(ModelStore.Summary).Where(p=>ModelStore.Installed(p.Id)).ToArray();summaryFiles=summaryPackages.Select(p=>p.Files[0].Name).ToArray();
        summaryChoice.ItemsSource=summaryPackages.Length==0?new[]{"No summary model installed"}:summaryPackages.Select(p=>p.Title).ToArray();summaryChoice.SelectedIndex=Math.Max(0,Array.IndexOf(summaryFiles,settings.Summary.Model));if(summaryPackages.Length>0)DefaultMark.Index(summaryChoice,Array.FindIndex(summaryPackages,p=>p.Files[0].Name==ModelStore.DefaultSummary));System.Windows.Automation.AutomationProperties.SetName(summaryChoice,"Summary model for these files");
        recognitionChip=new RecognitionPicker(()=>new ModelOptions{SelectedModel=recognitionIds[Math.Max(0,recognitionChoice.SelectedIndex)]},id=>{int i=Array.IndexOf(recognitionIds,id);if(i<0)return false;recognitionChoice.SelectedIndex=i;return true;}){Margin=new Thickness(0,0,0,8),HorizontalAlignment=HorizontalAlignment.Left};recognitionChip.ChooseLanguages=()=>TinyLanguageWindow.Choose(Stage,settings,text=>status.Text=text);recognitionChip.Menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        summaryChip=new SummaryModelPicker(()=>summaryFiles.Length==0?settings.Summary.Model:summaryFiles[Math.Max(0,summaryChoice.SelectedIndex)],package=>{int i=Array.IndexOf(summaryFiles,package.Files[0].Name);if(i<0)return false;summaryChoice.SelectedIndex=i;return true;}){Margin=new Thickness(24,0,0,8),HorizontalAlignment=HorizontalAlignment.Left};
        TextBlock Caption(string text){var block=new TextBlock{Text=text,FontSize=12,Margin=new Thickness(0,0,0,3)};AppTheme.Bind(block,TextBlock.ForegroundProperty,"Muted");return block;}
        speakers.IsChecked=settings.Speakers&&SpeakerEmbedder.Available;speakers.ToolTip="Labels who speaks. Works best with up to about six people, and not for overlapping speech.";
        summary.ToolTip="Writes a summary of every file with the summary model chosen below.";summary.Checked+=(_,_)=>UpdateEnabled();summary.Unchecked+=(_,_)=>UpdateEnabled();
        top.Children.Add(Caption("Transcription model"));top.Children.Add(recognitionChip);top.Children.Add(speakers);top.Children.Add(summary);top.Children.Add(summaryChip);
        top.Children.Add(Caption("Save transcripts in"));top.Children.Add(destinationChoice);System.Windows.Automation.AutomationProperties.SetName(destinationChoice,"Folder for the transcripts of these files");
        chosenFolder=settings.FileChosenFolder is {Length:>0} remembered&&Directory.Exists(remembered)?remembered:null;
        var kind=Enum.TryParse<FileDestination>(settings.FileDestination,out var saved)&&(saved!=FileDestination.Chosen||chosenFolder!=null)?saved:FileDestination.Transcripts;
        FillDestinations(kind);destinationChoice.SelectionChanged+=(_,_)=>DestinationChanged();
        root.Children.Add(top);UpdateEnabled();
        var buttons=new DockPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var right=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(right,Dock.Right);buttons.Children.Add(right);right.Children.Add(open);right.Children.Add(start);right.Children.Add(close);
        var left=new StackPanel{Orientation=Orientation.Horizontal};buttons.Children.Add(left);left.Children.Add(add);
        var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);footer.Children.Add(progress);footer.Children.Add(status);root.Children.Add(footer);
        var card=new Border{Child=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(10),Margin=new Thickness(0,8,0,0)};frame=card;AppTheme.Bind(card,Border.BackgroundProperty,"Card");AppTheme.Bind(card,Border.BorderBrushProperty,"Line");root.Children.Add(card);
        start.SetResourceReference(StyleProperty,"PrimaryButton");AppTheme.Bind(status,TextBlock.ForegroundProperty,"Muted");
        System.Windows.Automation.AutomationProperties.SetName(add,"Add audio or video files");System.Windows.Automation.AutomationProperties.SetName(start,"Start transcription");
        add.Click+=(_,_)=>Pick();start.Click+=async(_,_)=>await RunAll();open.Click+=(_,_)=>{try{if(lastFolder!=null)System.Diagnostics.Process.Start(new ProcessStartInfo(lastFolder){UseShellExecute=true});}catch(Exception ex){status.Text=ex.Message;}};
        close.Click+=(_,_)=>Close();
        Closing+=(_,e)=>{if(!running)return;e.Cancel=true;closeWhenDone=true;cancel?.Cancel();status.Text="Cancelling …";};
        AllowDrop=root.AllowDrop=true;void Dropped(object s,DragEventArgs e){e.Handled=true;if(!running&&e.Data.GetData(DataFormats.FileDrop) is string[] dropped)Add(dropped);}Drop+=Dropped;root.Drop+=Dropped;
        Render();if(initial!=null)Add(initial);
    }
    // The summary model belongs to the summary: greyed out without one; nothing is changeable while a job runs.
    void UpdateEnabled(){
        add.IsEnabled=recognitionChoice.IsEnabled=destinationChoice.IsEnabled=!running;speakers.IsEnabled=!running&&SpeakerEmbedder.Available;
        summary.IsEnabled=!running&&summaryFiles.Length>0;summaryChoice.IsEnabled=!running&&summaryFiles.Length>0&&summary.IsChecked==true;
        recognitionChip.IsEnabled=recognitionChoice.IsEnabled;summaryChip.IsEnabled=summaryChoice.IsEnabled;
    }
    void FillDestinations(FileDestination select){
        destinations.Clear();var names=new List<string>();
        destinations.Add((FileDestination.Transcripts,null));names.Add("Transcript folder (default) · "+settings.ArchiveFolder);
        destinations.Add((FileDestination.BesideOriginal,null));names.Add("Folder of each original file");
        if(chosenFolder!=null){destinations.Add((FileDestination.Chosen,chosenFolder));names.Add("Chosen folder · "+chosenFolder);}
        destinations.Add((FileDestination.Chosen,null));names.Add("Choose a folder …");
        choosing=true;try{destinationChoice.ItemsSource=names;destinationChoice.SelectedIndex=Math.Max(0,destinations.FindIndex(d=>d.Kind==select&&(select!=FileDestination.Chosen||d.Folder!=null)));destinationShown=destinationChoice.SelectedIndex;}finally{choosing=false;}
        destinationChoice.ToolTip=destinations[destinationChoice.SelectedIndex].Kind==FileDestination.BesideOriginal?"A folder for every file is created next to the original file; if that folder cannot be written, the transcript folder is used.":names[destinationChoice.SelectedIndex];
    }
    void DestinationChanged(){
        if(choosing||destinationChoice.SelectedIndex<0)return;var picked=destinations[destinationChoice.SelectedIndex];
        if(picked.Kind==FileDestination.Chosen&&picked.Folder==null){
            string? folder=(FolderPicker??PickFolder)();
            if(folder==null){choosing=true;destinationChoice.SelectedIndex=destinationShown;choosing=false;return;}
            chosenFolder=folder;FillDestinations(FileDestination.Chosen);return;
        }
        destinationShown=destinationChoice.SelectedIndex;FillDestinations(picked.Kind);
    }
    string? PickFolder(){
        var dialog=new Microsoft.Win32.OpenFolderDialog{Title=Localization.T("Folder for the transcripts"),InitialDirectory=chosenFolder??(files.Count>0?System.IO.Path.GetDirectoryName(files[0]):settings.ArchiveFolder)};
        return dialog.ShowDialog(Stage)==true?dialog.FolderName:null;
    }
    // The folder choice is kept for the next job (models are not: they belong to the main window).
    void RememberDestination(){
        var (kind,folder)=destinations[destinationChoice.SelectedIndex];settings.FileDestination=kind.ToString();if(kind==FileDestination.Chosen)settings.FileChosenFolder=folder;
        try{settings.Save();}catch(Exception ex){status.Text="The folder choice could not be saved: "+ex.Message;}
    }
    // The window layout "Sheet" shows the content on its page: without the margins and the close button of the window.
    internal DockPanel Page {get;private set;}=null!;Border frame=null!;
    Window Stage=>GetWindow(Page)??this;
    // Why files cannot be transcribed now (a recording runs); null = go ahead.
    internal Func<string?> Blocked=()=>null;
    internal void Embed(bool on){
        if(on)Content=null;Page.Margin=new Thickness(on?0:16);AppTheme.Bind(Page,Panel.BackgroundProperty,on?"Clear":"Bg");close.Visibility=on?Visibility.Collapsed:Visibility.Visible;close.IsCancel=!on;
        frame.BorderThickness=new Thickness(on?0:1);frame.Padding=on?new Thickness(0):new Thickness(10);if(!on)Content=Page;
    }
    internal IReadOnlyList<string> Files=>files;
    internal void Add(IEnumerable<string> paths){
        if(finished){files.Clear();finished=false;lastFolder=null;open.Visibility=Visibility.Collapsed;}
        foreach(string path in paths){if(!File.Exists(path)||files.Contains(path,StringComparer.OrdinalIgnoreCase))continue;files.Add(path);}Render();
    }
    void Pick(){
        var dialog=new Microsoft.Win32.OpenFileDialog{Title=Localization.T("Choose audio or video files"),Multiselect=true,Filter=FileTranscriber.DialogFilter};
        if(dialog.ShowDialog(Stage)==true)Add(dialog.FileNames);
    }
    void Render(){
        list.Children.Clear();states.Clear();
        if(files.Count==0){var hint=new TextBlock{Text="No files yet. Click “Add files …” or drop files here.",FontSize=14,TextWrapping=TextWrapping.Wrap};AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");list.Children.Add(hint);}
        foreach(string file in files){
            var row=new DockPanel{Margin=new Thickness(0,0,0,6)};var state=new TextBlock{Text="Waiting",FontSize=12,Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");DockPanel.SetDock(state,Dock.Right);row.Children.Add(state);
            row.Children.Add(new TextBlock{Text=System.IO.Path.GetFileName(file),FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=file,VerticalAlignment=VerticalAlignment.Center});list.Children.Add(row);states[file]=state;
        }
        start.IsEnabled=files.Count>0&&!running&&!finished;
    }
    async Task RunAll(){
        if(running){cancel?.Cancel();start.IsEnabled=false;status.Text="Cancelling …";return;}
        if(Blocked() is {} reason){status.Text=reason;return;}
        var options=JobOptions();RememberDestination();
        running=true;cancel=new();var token=cancel.Token;UpdateEnabled();open.Visibility=Visibility.Collapsed;progress.Visibility=Visibility.Visible;progress.Value=0;start.Content="Cancel";start.IsEnabled=true;
        var job=JobSettings();int done=0,failed=0;AllowDrop=Page.AllowDrop=false;
        foreach(string file in files.ToArray()){
            if(token.IsCancellationRequested){states[file].Text="Cancelled";continue;}
            var state=states[file];state.Text="Transcribing …";AppTheme.Bind(state,TextBlock.ForegroundProperty,"Ink");
            var transcriber=new FileTranscriber(job,message=>Dispatcher.InvokeAsync(()=>status.Text=message));int index=done+failed;
            try{
                var result=await transcriber.Run(file,options,fraction=>Dispatcher.InvokeAsync(()=>{progress.Value=(index+fraction)/files.Count;state.Text=$"Transcribing {fraction*100:0} %";}),token);
                state.Text="Done"+(result.Speakers>1?$" · {result.Speakers} speakers":"");state.ToolTip=result.Folder;AppTheme.Bind(state,TextBlock.ForegroundProperty,"Muted");lastFolder=result.Folder;done++;
                status.Text="Saved in "+result.Folder;
            }catch(OperationCanceledException){state.Text="Cancelled";}
            catch(Exception ex){failed++;state.Text="Failed";AppTheme.Bind(state,TextBlock.ForegroundProperty,"ErrorText");state.ToolTip=ex.Message;status.Text=System.IO.Path.GetFileName(file)+": "+ex.Message;}
        }
        running=false;progress.Visibility=Visibility.Collapsed;start.Content="Start";UpdateEnabled();AllowDrop=Page.AllowDrop=true;
        finished=true;start.IsEnabled=false;
        string where=options.Destination==FileDestination.BesideOriginal?"next to the original files":"in "+System.IO.Path.GetDirectoryName(lastFolder??options.RootFor(files.FirstOrDefault()??"",settings)+System.IO.Path.DirectorySeparatorChar);
        status.Text=token.IsCancellationRequested?$"Cancelled · {done} of {done+failed} finished files saved":failed>0?$"{done} file(s) transcribed, {failed} failed · "+status.Text:$"{done} file(s) transcribed · saved {where}";
        if(lastFolder!=null)open.Visibility=Visibility.Visible;
        if(closeWhenDone)Close();
    }
}
