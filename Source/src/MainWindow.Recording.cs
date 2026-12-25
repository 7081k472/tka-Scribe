using System.Windows.Threading;
using System.Windows.Controls;
namespace TkaScribe;
// Start, Pause and Stop of a recording, step by step. Where it stands and which buttons are available: RecordingFlow.
internal sealed partial class MainWindow
{
    readonly RecordingFlow flow=new();
    bool busy=>flow.Loading;bool capturing=>flow.Live;bool paused=>flow.Paused;bool ending=>flow.Finishing;bool sessionEnded=>flow.Saved;
    void ShowFlow(){
        play.IsEnabled=mic.IsEnabled=loop.IsEnabled=microphone.IsEnabled=playback.IsEnabled=flow.CanStart;
        pause.IsEnabled=stop.IsEnabled=flow.CanStop;topic.IsEnabled=flow.Idle;FoldSources();
    }
    async Task Begin(bool resume=false)
    {
        if(clearing||closeRequested||!flow.BeginStart())return;EnableFollowing();state.Text="Loading …";
        try{
            await recoveryTask;if(closeRequested)return;settings.GlossaryTerms=Glossary.Load(settings.GlossaryTerms);
            settings.Recognition.Validate();settings.Save();
            if(!ModelStore.Installed(settings.Recognition.SelectedModel))throw new FileNotFoundException(Models.Name(settings.Recognition.SelectedModel)+" is not installed. Download it from the Transcription chip in the status bar, or choose another model.");
            settings.MicrophoneId=(microphone.SelectedItem as AudioDevice)?.Id;settings.PlaybackId=(playback.SelectedItem as AudioDevice)?.Id;
            if(resume)SetStatus("Resumed · new recording segments");else await PrepareRecording();
            engine=CreateEngine(files!,resume);savedSessions.Add(engine.SessionId);
            settings.Language="auto";await engine.Start(Models.PathFor(settings.Recognition.SelectedModel),mic.IsChecked==true,loop.IsChecked==true,language:"auto",microphoneId:settings.MicrophoneId,playbackId:settings.PlaybackId,drafts:true,microphoneFilter:settings.MicrophoneFilter,levelAdjustment:settings.LevelAdjustment,glossary:settings.ActiveGlossary,configuration:settings.Recognition,echoCancellation:settings.EchoCancellation);RefreshOutputMode();
            flow.Started();meetingTime.Start();SetStatus("Recording · "+Models.Name(settings.Recognition.SelectedModel)+" · "+RecordingMode+(settings.Screenshots.Enabled?" · Screen images every "+ScreenshotOptions.IntervalLabel(settings.Screenshots.IntervalSeconds):"")+" · Automatic language detection");state.Text="● Live";state.ToolTip=null;AppTheme.Bind(state,TextBlock.ForegroundProperty,"AttentionText");
        }catch(Exception ex){Faults.Note("starting the recording",ex);await End();SetStatus(ex.Message);}finally{flow.StartDone();}
    }
    // A new recording (not a resume): files, screen images, screen text, speakers and summary start afresh.
    async Task PrepareRecording(){
        summaryLanguage=null;await summaryTask;if(meeting!=null){await meeting.DisposeAsync();meeting=null;}AddInfoForNewRecording();
        files=new(settings,SetStatus,topic:topic.Text);StartSpeakerTracker();topic.Text=SessionFiles.CleanTopic(topic.Text);
        var archive=files;screens?.Dispose();screens=null;screens=new(settings.Screenshots,utc=>archive.ScreenshotFolder(utc),SetStatus){Active=()=>capturing};
        ocr?.Dispose();ocr=settings.Screenshots.Ocr?new ScreenOcr(SetStatus):null;if(ocr!=null){screens.Saved=ocr.Enqueue;ocr.Read=AddScreenText;}usedScreenText.Clear();
        savedSessions.Clear();currentStart=DateTimeOffset.UtcNow;flow.NewRecording();skipAutomaticFinal=false;UpdateSummaryIndicator();meetingTime.Reset();summaryPane.Reset();nextSummary=settings.Summary.IntervalMinutes*60;
    }
    // The recognition of one segment (Start or Resume): its audio goes to the files and the speaker recognition, its text to the window.
    Engine CreateEngine(SessionFiles archive,bool resume){
        Engine made=null!;made=new(SplitOrApply,SetStatus){
            Meter=(s,v)=>{levels[s]=v;Interlocked.Exchange(ref meterTime[s],Clock.Ns);},
            Ready=(origin,utc)=>{if(!resume)archive.Begin(origin,utc);else archive.Resume(origin);currentStart=utc;epochs[made.SessionId]=utc;BeginPauses(made.SessionId);speakerTracker?.Register(made.SessionId,origin);}};
        var session=made.SessionId;made.AudioSink=f=>{archive.Audio(f);speakerTracker?.Feed(session,f);};
        return made;
    }
    internal Func<Task>? FinishTranslationForTest;
    // Pause (keep) or Stop. A step that fails must not keep the recording from being saved, so every step is on its own.
    async Task End(bool keep=false)
    {
        if(!flow.BeginFinish())return;meetingTime.Stop();state.Text="Finishing …";
        var active=engine;var archive=files;engine=null;var endUtc=DateTimeOffset.UtcNow;
        try{
            Stage("Finalizing recognition and transcript …");
            // The MP3 is finished first, beside the rest: recognition, translation and speakers may take minutes, or fail.
            if(!keep&&active!=null&&archive!=null)active.CapturesClosed=()=>_=archive.EndAudio();
            if(active!=null)await Step("Recognition",()=>active.DisposeAsync().AsTask());if(!keep)_=archive?.EndAudio();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);FlushPauses(true,endUtc);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            if(!keep){await Step("Translation",()=>FinishTranslationForTest?.Invoke()??FinishTranslation());await Step("Speaker recognition",RefineSpeakers);screens?.Dispose();}
            if(archive!=null){archive.TranscriptLater(ArchiveText());if(keep)await archive.TextsWritten();else await SaveRecording(active,archive,endUtc);}
        }catch(Exception ex){SetStatus(ex.Message);Faults.Note("stopping the recording",ex);if(!keep&&archive!=null)await SaveAfterError(archive);}
        finally{levels[0]=new float[7];levels[1]=new float[7];state.Text=keep?"Paused":"Ready";state.Foreground=Muted;flow.Finished(keep);}
    }
    async Task Step(string name,Func<Task> work){try{await work();}catch(Exception ex){SetStatus(name+" not completed: "+ex.Message);Faults.Note(name+" on Stop",ex);}}
    void Stage(string text,string? message=null){finishStage=text;UpdateFinishing();if(message!=null)SetStatus(message);}
    // Stop: the files are completed, the rest of the screen text and additional information is read, the last summary is written.
    async Task SaveRecording(Engine? active,SessionFiles archive,DateTimeOffset endUtc){
        Stage("Saving transcript and finishing MP3 …","Finishing files …");await archive.End();flow.FilesSaved();StartScreenVideo(screens?.Shots,archive,endUtc);
        if(ocr is {} reading){Stage("Reading the remaining screen text …","Reading the remaining screen text …");await Task.Run(()=>reading.Complete(TimeSpan.FromSeconds(90)));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);if(screenNotes.Count>0)archive.TranscriptLater(ArchiveText());}
        if(addInfo.HasContent)Stage("Reading the additional information …","Reading the additional information …");await FinishAddInfo(archive);
        await FinalSummary();
        SetStatus(archive.LastError??(settings.Summary.Enabled&&!skipAutomaticFinal&&meeting?.Finished!=true&&SummarySnapshot().Count>0?"Recording saved · Meeting Summary incomplete; open Summary to retry":null)??(active?.Failed==true?"Session ended · Some unfinished text could not be finalized.":archive.Folder.Length==0?"Session ended · Nothing saved":"Session ended · Files in the transcript folder"));
        NameDurationAfterVideo(archive);OfferTopicAfterStop(archive);
    }
    async Task FinalSummary(){
        await summaryTask;if(!settings.Summary.Enabled||skipAutomaticFinal||SummarySnapshot().Count==0)return;
        Stage("Finishing the remaining Meeting Summary interval …");RequestSummary();await summaryTask;
        if(settings.Summary.OverallOnStop){RequestSummary(true);await summaryTask;}
        else if(meeting!=null&&!meeting.HasUnprocessed(SummarySnapshot()))await meeting.Complete();
        else if(meeting!=null)await meeting.Unload();
    }
    // Something unexpected went wrong on Stop: at least the transcript and the audio are completed.
    async Task SaveAfterError(SessionFiles archive){
        try{archive.TranscriptLater(ArchiveText());await archive.End();flow.FilesSaved();NameDurationAfterVideo(archive);}
        catch(Exception ex){Faults.Note("saving after a failed stop",ex);}
    }
}
