using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace TkaScribe;

// The "Additional information" card below the transcript, extended view only (AdditionalInfo.cs). It belongs to the current meeting: what
// is added before Start goes to the coming recording, what is added during or after a recording to that recording, until "AC · Clear all"
// or the next Start after a saved one. Since 0.14.0.3 every entry is part of the transcript at its time (window, text file, copies), and
// the text of a screenshot is recognized as soon as it is added; neither can be switched off (user decision 2026-12-09).
internal sealed partial class MainWindow
{
    internal readonly AdditionalInfo addInfo=new();
    internal AdditionalInfoPane addInfoPane=null!;internal bool AddInfoOpen=>settings.AddInfoOpen;
    SessionFiles? addInfoArchive;readonly List<AddInfoItem> addInfoEarlier=new();
    // 0.15.1.4: the screen text of the current recording, as transcript entries (not in the card, not as additional summary evidence).
    readonly List<AddInfoItem> screenNotes=new();
    bool addInfoMeetingForTest;bool InfoBelongsToMeeting=>files!=null||addInfoMeetingForTest;
    // Entries that are part of the transcript in the window: those of earlier recordings still shown, and the current ones.
    IEnumerable<AddInfoItem> TranscriptInfo(bool onlyCurrent)=>(onlyCurrent?[]:addInfoEarlier).Concat(InfoBelongsToMeeting?addInfo.Items.Concat(screenNotes):[]);
    // New screen text (from the OCR thread): an entry in the transcript at the time of its screen image; the saved transcript follows.
    internal void AddScreenText(ScreenText text){
        if(text.Text.Trim().Length<AdditionalInfo.ScreenMinimum)return;
        Dispatcher.BeginInvoke(new Action(()=>{screenNotes.Add(AdditionalInfo.FromScreen(text));UpdateAddInfoMarks(InfoBelongsToMeeting);if(files is {} archive)archive.TranscriptLater(ArchiveText());}));
    }
    void SetUpAdditionalInfo(){
        // 0.14.0.1 (user request 2026-12-09, design variant B): an own card in a second row of the transcript frame, full width, below
        // the transcript card; it takes a fixed height from the transcript (it does not grow with the window) instead of covering it. The summary column still ends with the frame.
        addInfoPane=new AdditionalInfoPane(addInfo){VerticalAlignment=VerticalAlignment.Bottom,Side=ShellPadding,FieldHeight=CompactLayout?AdditionalInfoPane.CompactField:AdditionalInfoPane.NormalField};addInfoPane.HintText=AddInfoHint;addInfoPane.Removed+=(item,index)=>OfferUndo("Entry removed",()=>addInfo.Restore(item,index));addInfoPane.Refresh();addInfoPane.Fold(!settings.AddInfoOpen&&!previewWindow);addInfoPane.FoldChanged+=()=>{if(settings.AddInfoOpen==!addInfoPane.Folded)return;settings.AddInfoOpen=!addInfoPane.Folded;if(!previewWindow)try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}};
        transcriptFrame.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});transcriptFrame.RowDefinitions.Add(new(){Height=GridLength.Auto});
        Grid.SetRow(addInfoPane,1);transcriptFrame.Children.Add(addInfoPane);
        // The transcript keeps at least 120 px: below that the card shows only its title line until the window is taller again.
        transcriptFrame.SizeChanged+=(_,_)=>addInfoPane.Squeeze(transcriptFrame.ActualHeight<FullCardHeight+8+120);extendedOnly.Add(addInfoPane);Dense(addInfoPane,false,new Thickness(0,8,0,0),new Thickness(0,4,0,0));
        addInfo.Changed+=()=>Dispatcher.BeginInvoke(new Action(AddInfoChanged));
    }
    double FullCardHeight=>(CompactLayout?AdditionalInfoPane.CompactField:AdditionalInfoPane.NormalField)+60;
    string AddInfoHint()=>"Everything added here appears in the transcript at that time. Text in screenshots is recognized automatically; the images are kept in “"+AdditionalInfo.Folder+"”.";
    void AddInfoChanged(){
        if(addInfo.Items.Any(i=>i.State=="waiting"))_=ReadAddInfo();
        UpdateAddInfoMarks(InfoBelongsToMeeting);
        if((files??addInfoArchive) is {} archive)SaveAddInfo(archive);
    }
    // One reading at a time; what is added meanwhile is read right after it.
    Task readingAddInfo=Task.CompletedTask;
    Task ReadAddInfo(){
        if(!readingAddInfo.IsCompleted)return readingAddInfo;
        async Task Read(){
            try{while(addInfo.Items.Any(i=>i.State=="waiting"))await addInfo.ReadAll();}
            catch(Exception ex){SetStatus("Could not read the additional information: "+ex.Message);}
        }
        return readingAddInfo=Read();
    }
    void SaveAddInfo(SessionFiles archive){
        try{addInfo.SaveImages(archive.MeetingFolder);}catch(Exception ex){SetStatus("Could not save the screenshots of the additional information: "+ex.Message);}
        if(archive==files){archive.TranscriptLater(ArchiveText());SaveTranslation();}
    }
    // After Stop: screenshots still being read are finished and saved before the final summary uses them.
    internal async Task FinishAddInfo(SessionFiles archive){
        addInfoArchive=archive;if(!addInfo.HasContent)return;
        await ReadAddInfo();SaveAddInfo(archive);
    }
    // At Start of a new recording: entries that belong to a saved recording are cleared; entries added before Start go to the new one.
    void AddInfoForNewRecording(){
        if(addInfoArchive!=null){addInfoArchive=null;addInfoEarlier.AddRange(addInfo.Items);addInfoEarlier.AddRange(screenNotes);screenNotes.Clear();ForgetAddInfoMarks(false);addInfo.Clear();}
        else if(screenNotes.Count>0){addInfoEarlier.AddRange(screenNotes);foreach(var note in screenNotes)addInfoMarks.Remove(note);screenNotes.Clear();}
        Dispatcher.BeginInvoke(new Action(AddInfoChanged));
    }
    void ClearAddInfo(){addInfoArchive=null;addInfoEarlier.Clear();screenNotes.Clear();ForgetAddInfoMarks(true);addInfo.Clear();}
    // The additional information as evidence for the summary (pasted text and recognized screenshot text).
    List<SummaryEvidence>? AddInfoEvidence(){
        var items=addInfo.Items.Where(i=>!i.IsImage||i.State=="done").ToList();if(items.Count==0)return null;
        return items.Select(i=>{string text=(i.IsImage?i.Recognized!:i.Text!).Replace("\n"," / ");if(text.Length>2000)text=text[..2000]+" …";return new SummaryEvidence($"info:Additional information {i.Number}:{i.Added.UtcTicks}",i.Added.ToUniversalTime(),i.Added.ToUniversalTime(),text);}).ToList();
    }
    internal static IEnumerable<DependencyObject> Visuals(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var c in Visuals(VisualTreeHelper.GetChild(parent,i)))yield return c;}
    // Design review (--ui-preview … --addinfo <any>): sample entries next to a sample line.
    internal void PreviewAddInfo(string variant){
        state.Text="Ready";SetStatus("Session ended · Files in the transcript folder");if(variant.Contains("compact"))ApplyDensity(true);
        Apply(new(13,Guid.Empty,0,3,2,"final",14000,22000,"I would suggest we send the updated offer to Kaiyuan before Friday and align the slides with the numbers from the screenshot."));
        addInfo.AddText("Kaiyuan Zhang – Head of Procurement, Shenzhen office");
        string sample=Environment.GetEnvironmentVariable("TKA_PREVIEW_IMAGE") is {Length:>0} given?given:Path.Combine(AppContext.BaseDirectory,"Manual","images","settings.png");
        if(File.Exists(sample)){var item=addInfo.AddPng(File.ReadAllBytes(sample));item.State="done";item.Recognized="Settings · General · Appearance · Layout Compact";}
        if(File.Exists(sample)&&variant.Contains("waiting")){var waiting=addInfo.AddPng(File.ReadAllBytes(sample));waiting.State="waiting";}
        addInfo.AddText("Offer #4711 valid until 19 December");
        addInfoPane.Refresh();if(variant.EndsWith("folded"))addInfoPane.Fold(true);
        if(variant.StartsWith("m"))Dispatcher.InvokeAsync(()=>PreviewMark(variant.Contains("open")));UpdateLayout();
    }
}
