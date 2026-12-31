using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
namespace TkaScribe;
// Meeting summary: screen text evidence, automatic and requested summaries, and the summary column (drawer).
internal sealed partial class MainWindow
{
    // The border between summary and transcript can be moved for this session; the transcript never gets narrower than its opening width.
    const double SummaryMinWidth=232;double drawerGrowth;
    internal void SetSummaryWidth(double width){if(!drawerOpen||drawerAnimating)return;double high=Math.Max(SummaryMinWidth,workspace.ActualWidth-TranscriptMinimum);summaryHost.Width=Math.Clamp(width,SummaryMinWidth,high);UpdateMinWidth();}
    internal void ResizeSummary(double delta)=>SetSummaryWidth(summaryHost.Width+delta);
    // Smallest window: transcript at its opening width plus the summary column as currently set.
    internal void UpdateMinWidth(){if(!IsLoaded||workspace.ActualWidth<=0)return;double scale=TextSize.Of(this),chrome=Math.Max(0,ActualWidth/scale-workspace.ActualWidth);MinWidth=Math.Min(SystemParameters.WorkArea.Width,scale*(chrome+TranscriptMinimum+(drawerOpen?summaryHost.Width:0)));}
    internal double SummaryWidth=>summaryHost.ActualWidth;internal System.Windows.Controls.Primitives.Thumb Splitter=>splitter;
    // Text recognized on the displays (OCR) supplements the transcript in summaries. Each text is offered once per interval;
    // Rebuild all and the overall summary re-offer the whole meeting within a larger budget. Per interval budget: Settings.
    ScreenOcr? ocr;readonly HashSet<string> usedScreenText=new();
    List<SummaryEvidence>? ScreenTextEvidence(bool whole){
        if(!settings.Screenshots.SummaryText||ocr==null)return null;
        var all=ocr.Texts.OrderBy(t=>t.Time).ToList();var candidates=(whole?all:all.Where(t=>!usedScreenText.Contains(ScreenTextKey(t)))).ToList();if(candidates.Count==0)return null;
        int intervals=whole?(int)Math.Max(1,Math.Ceiling(meetingTime.Elapsed.TotalMinutes/Math.Max(.5,settings.Summary.IntervalMinutes))):1;int budget=Math.Min(40000,settings.Screenshots.SummaryTextChars*intervals);
        var chosen=new List<SummaryEvidence>();int used=0;
        foreach(var t in Enumerable.Reverse(candidates)){string text=t.Text.Replace("\n"," / ");if(text.Length>1500)text=text[..1500]+" …";if(used+text.Length>budget&&chosen.Count>0)break;used+=text.Length;chosen.Add(new SummaryEvidence(ScreenTextKey(t),t.Time,t.Time,text));}
        foreach(var t in candidates)usedScreenText.Add(ScreenTextKey(t));
        chosen.Reverse();return chosen;
    }
    // 0.14.0.0: the additional information (pasted text, text of pasted screenshots) joins the screen text for the summaries after Stop
    // and for the overall summary.
    List<SummaryEvidence>? WithAddInfo(List<SummaryEvidence>? screen,bool add){var info=add?AddInfoEvidence():null;if(info==null)return screen;return (screen??[]).Concat(info).ToList();}
    static string ScreenTextKey(ScreenText t)=>$"screen:Screen {t.Display}:{t.Time.UtcTicks}";
    void SaveSummaryPreferences(){try{settings.Save();}catch(Exception ex){summaryPane.Status("Could not save summary settings: "+ex.Message);}}
    internal static double SummaryEnableDeadline(double elapsed,double intervalMinutes)=>elapsed>=intervalMinutes*60?elapsed:intervalMinutes*60;
    async Task SetAutomaticSummary(bool enabled,bool persist=true){
        settings.Summary.Enabled=enabled;if(persist)SaveSummaryPreferences();
        if(!enabled){if(meeting!=null){meeting.Cancel();summaryTask=UnloadSummary(summaryTask,meeting);}return;}
        await CatchUpSummary(meetingTime.Elapsed.TotalSeconds,contentGeneration);
    }
    async Task CatchUpSummary(double elapsed,int generation){
        nextSummary=SummaryEnableDeadline(elapsed,settings.Summary.IntervalMinutes);
        await summaryTask;
        if(!settings.Summary.Enabled||generation!=contentGeneration||clearing||closeRequested)return;
        if(files!=null&&Math.Max(elapsed,meetingTime.Elapsed.TotalSeconds)>=nextSummary)RequestSummary(false,meeting?.Finished==true);
    }
    static async Task UnloadSummary(Task pending,MeetingSummary meeting){await pending;await meeting.Unload();}
    List<SummaryEvidence> SummarySnapshot()=>TranscriptContent.Evidence(savedSessions);
    void RequestSummary(bool overall=false,bool replace=false){
        if(clearing)return;if(!summaryTask.IsCompleted||files==null){if(files==null)summaryPane.Status("Start a recording first.");return;}
        if(SummaryModelFactory==null&&!summaryPane.ModelAvailable){summaryPane.Status("No model selected · Summary is not possible");nextSummary=meetingTime.Elapsed.TotalSeconds+settings.Summary.IntervalMinutes*60;return;}
        var evidence=SummarySnapshot();if(evidence.Count==0){summaryPane.Status("Waiting for transcript …");nextSummary=meetingTime.Elapsed.TotalSeconds+settings.Summary.IntervalMinutes*60;return;}
        if(meeting?.Finished==true&&!replace)return;
        if(meeting==null){var archive=files;int generation=contentGeneration;void StatusForMeeting(string value){if(generation==contentGeneration)SummaryStatus(value);}meeting=new(SummaryModelFactory?.Invoke()??new SummaryModel(settings.Summary,StatusForMeeting),items=>Dispatcher.InvokeAsync(()=>{if(generation==contentGeneration){summaryPane.ShowSections(items);UpdateSummaryIndicator();}}),StatusForMeeting,archive.Summary);}
        nextSummary=meetingTime.Elapsed.TotalSeconds+settings.Summary.IntervalMinutes*60;
        UpdateSummaryIndicator();summaryTask=UpdateSummary(evidence,overall,replace);
    }
    void SummaryStatus(string value)=>Dispatcher.InvokeAsync(()=>{summaryPane.Status(value);if(closeRequested){finishStage=value;UpdateFinishing();}UpdateSummaryIndicator();if(value.StartsWith("Summary failed:",StringComparison.Ordinal)){status.Text=value;status.ToolTip=value;}});
    void UpdateSummaryIndicator(){bool hasContent=meeting?.Sections.Count>0;summaryDot.Visibility=!drawerOpen&&hasContent?Visibility.Visible:Visibility.Collapsed;summaryToggle.ToolTip=hasContent?"Show / hide Meeting Summary · Summary available":summaryTask.IsCompleted?"Show / hide Meeting Summary":"Show / hide Meeting Summary · Processing";}
    async Task UpdateSummary(IReadOnlyList<SummaryEvidence> evidence,bool overall,bool replace){summaryLanguage=LanguageDetector.Resolve(settings.Summary.Language,evidence.Select(e=>e.Text),summaryLanguage);await meeting!.Update(evidence,DateTimeOffset.Now,summaryLanguage,overall,replace,WithAddInfo(ScreenTextEvidence(overall||replace),overall||replace||sessionEnded));if(replace&&sessionEnded&&!meeting.HasUnprocessed(evidence))await meeting.Complete();UpdateSummaryIndicator();}
    static readonly DependencyProperty DrawerProgressProperty=DependencyProperty.Register("DrawerProgress",typeof(double),typeof(MainWindow),new PropertyMetadata(0d,(d,e)=>((MainWindow)d).ApplyDrawerProgress((double)e.NewValue)));
    // Default column widths in device-independent pixels. The summary host also holds the 12 px gap to the transcript.
    internal const double TranscriptColumnWidth=560,SummaryColumnWidth=270,SummaryHostWidth=SummaryColumnWidth+12;
    DrawerMotion? drawerMotion;double drawerFrom,drawerTo,paneFrom,paneTo;
    void ApplyDrawerProgress(double progress){if(!drawerAnimating||drawerMotion==null)return;drawerMotion.Apply(drawerFrom+(drawerTo-drawerFrom)*progress);summaryHost.Width=paneFrom+(paneTo-paneFrom)*progress;}
    internal void ToggleSummary(bool? open=null,bool animate=true){
        bool show=open??!drawerOpen;if(show==drawerOpen||drawerAnimating||translationAnimating)return;
        drawerMotion=new(this,SheetLayout);drawerFrom=drawerMotion.Width;double scale=TextSize.Of(this);double height=Height,top=Top;
        // Opening adds the summary column to the left of the unchanged transcript column; closing removes exactly that width again.
        // The window grows only as far as the screen allows (not at all when maximized or full screen); the summary column then takes
        // its width from the transcript column instead. Closing gives back exactly the width the window gained.
        double growth=show?Math.Max(0,Math.Min(drawerMotion.AvailableWidth,drawerFrom+SummaryHostWidth*scale)-drawerFrom):-Math.Min(drawerGrowth,Math.Max(0,drawerFrom-Math.Min(460,drawerFrom)));
        if(show)drawerGrowth=growth;else drawerGrowth=0;drawerTo=drawerFrom+growth;
        if(show){compactWidth=drawerFrom;summaryHost.Visibility=Visibility.Visible;}
        // Do not let MinWidth enlarge the window before the first anchored animation frame.
        MinWidth=show?Math.Min(drawerFrom,Math.Min(760,drawerTo)):Math.Min(460,drawerTo);
        drawerOpen=show;drawerAnimating=true;FoldSources();summaryToggleLabel.Text="Summary";SummaryToggleTint();UpdateSummaryIndicator();paneFrom=summaryHost.ActualWidth;paneTo=show?Math.Max(SummaryMinWidth,Math.Min(SummaryHostWidth,workspace.ActualWidth+growth/scale-TranscriptMinimum)):0;
        SetValue(DrawerProgressProperty,0d);ApplyDrawerProgress(0);
        void Complete(){SetValue(DrawerProgressProperty,1d);BeginAnimation(DrawerProgressProperty,null);ApplyDrawerProgress(1);drawerAnimating=false;if(show)summaryHost.Width=Math.Max(SummaryMinWidth,paneTo);else{summaryHost.Width=0;summaryHost.Visibility=Visibility.Collapsed;}Height=height;Top=top;Dispatcher.BeginInvoke(new Action(TrackPlacement),DispatcherPriority.ApplicationIdle);Dispatcher.BeginInvoke(new Action(UpdateMinWidth),DispatcherPriority.Loaded);}
        if(!animate){Complete();return;}
        var slide=new DoubleAnimation(0,1,new Duration(TimeSpan.FromMilliseconds(220))){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};slide.Completed+=(_,_)=>Complete();BeginAnimation(DrawerProgressProperty,slide);
    }
}
