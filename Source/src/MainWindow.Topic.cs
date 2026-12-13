namespace TkaScribe;
// After Stop: a recording saved without a topic suffix is offered one. The question appears once the files are complete; the folders and
// files are renamed after the screen video is finished (it writes into the part folders). Not after Clear all, quitting or a Windows
// shutdown, and not for a recording that already has a suffix or saved nothing.
internal sealed partial class MainWindow
{
    // Tests answer the question instead of the window.
    internal Func<Task<string?>>? TopicAfterStopPrompt;
    internal Task TopicAfterStop {get;private set;}=Task.CompletedTask;
    // Set while Stop was pressed (button, tray menu or taskbar list): only then is the question asked.
    bool userStop;
    void OfferTopicAfterStop(SessionFiles archive){
        if(!userStop||closeRequested||clearing||sessionEnding||archive.Folder.Length==0||archive.Topic.Length>0)return;
        TopicAfterStop=RetitleAfterStop(archive);
    }
    // --ui-test: the question appears only after a Stop of a recording without suffix, an answer renames the files, Esc keeps them.
    internal async Task CheckTopicAfterStop(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-topic-"+Guid.NewGuid().ToString("N"));var saved=TopicAfterStopPrompt;
        // Awaited, never blocked on: End continues on this UI thread.
        async Task<SessionFiles> Recorded(){var s=new AppSettings{DataFolder=folder,RecordingSegmentSeconds=30,SaveAudio=true,SaveText=true};s.Summary.Enabled=false;var f=new SessionFiles(s,_=>{},(w,m)=>{File.Copy(w,m,true);return Task.CompletedTask;});long origin=Clock.Ns;f.Begin(origin,DateTimeOffset.UtcNow);f.Audio(new(0,0,origin,new float[16000]));f.Transcript([new(f.StartUtc.AddSeconds(1),"Microphone","Hello.")]);await f.End();return f;}
        try{
            int asked=0;TopicAfterStopPrompt=()=>{asked++;return Task.FromResult<string?>("Projekt Atlas");};
            var first=await Recorded();OfferTopicAfterStop(first);await TopicAfterStop;RequireTopic(asked==0,"Without a Stop by the user (Clear all, quit, tests) nothing is asked");
            userStop=true;try{OfferTopicAfterStop(first);}finally{userStop=false;}await TopicAfterStop;
            RequireTopic(asked==1&&first.Topic=="Projekt-Atlas"&&Directory.GetDirectories(folder).Single().EndsWith("_Projekt-Atlas")&&System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(first.TextPath),@"_Projekt-Atlas(_part1(-\d+)?)?(_[A-Za-z0-9]+)?\.txt$")&&File.Exists(first.TextPath),"After Stop a recording without suffix is offered one and its folder and files are renamed");
            userStop=true;try{OfferTopicAfterStop(first);}finally{userStop=false;}await TopicAfterStop;RequireTopic(asked==1,"A recording with a suffix is not asked again");
            TopicAfterStopPrompt=()=>Task.FromResult<string?>(null);var second=await Recorded();string before=Path.GetDirectoryName(second.TextPath)!;
            userStop=true;try{OfferTopicAfterStop(second);}finally{userStop=false;}await TopicAfterStop;RequireTopic(Directory.Exists(before)&&second.Topic.Length==0,"Esc keeps the names");
            var prompt=new TopicPromptWindow("",AppTheme.Mode(this),afterStop:true);RequireTopic(prompt.Question=="Add a topic suffix to this recording?"&&prompt.Hint.Contains("Esc"),"The question after Stop says what Enter and Esc do");prompt.Close();
            Console.WriteLine("PASS: after Stop a recording without topic suffix is offered one; the answer renames its folders and files, Esc keeps them");
        }finally{TopicAfterStopPrompt=saved;try{Directory.Delete(folder,true);}catch(IOException){}}
    }
    // --ui-test: on Stop the MP3 is complete before the translation is, and a failing translation does not keep the recording from being saved.
    internal async Task CheckAudioFirstOnStop(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-stop-"+Guid.NewGuid().ToString("N"));bool summary=settings.Summary.Enabled;var order=new List<string>();
        try{
            settings.Summary.Enabled=false;var s=new AppSettings{DataFolder=folder,SaveAudio=true,SaveText=true};s.Summary.Enabled=false;
            var archive=new SessionFiles(s,_=>{},(w,m)=>{File.Copy(w,m,true);return Task.CompletedTask;});long origin=Clock.Ns;archive.Begin(origin,DateTimeOffset.UtcNow);archive.Audio(new(0,0,origin,new float[16000]));
            files=archive;flow.Force(saved:false);var stopping=new Engine(_=>{},_=>{});engine=stopping;
            FinishTranslationForTest=async()=>{for(int i=0;i<100&&!File.Exists(archive.AudioPath);i++)await Task.Delay(50);order.Add(File.Exists(archive.AudioPath)?"mp3":"no mp3");throw new InvalidOperationException("translation failed");};
            await End();await DurationNaming;
            RequireTopic(order.SequenceEqual(["mp3"]),"On Stop the MP3 is finished before the translation");
            RequireTopic(sessionEnded&&Path.GetFileName(archive.MeetingFolder).EndsWith(" min)")&&File.Exists(archive.AudioPath)&&File.Exists(archive.TextPath),"A failing translation does not keep the recording from being saved");
            Console.WriteLine("PASS: Stop finishes the MP3 before the translation and saves the recording when the translation fails");
        }finally{FinishTranslationForTest=null;engine=null;files=null;flow.Force(saved:true);settings.Summary.Enabled=summary;ClearAddInfo();try{Directory.Delete(folder,true);}catch(IOException){}}
    }
    static void RequireTopic(bool ok,string message){if(!ok)throw new Exception(message);}
    // 0.12.7: after Stop (also Clear all and quitting) the length of every part is added to its folder and file names, once the screen
    // video is finished. Quitting waits for it.
    internal Task DurationNaming {get;private set;}=Task.CompletedTask;
    void NameDurationAfterVideo(SessionFiles archive){if(archive.Folder.Length>0)DurationNaming=AddDurationAfterVideo(archive);}
    async Task AddDurationAfterVideo(SessionFiles archive){
        try{await videoTask;}catch(Exception fault){Faults.Note("screen video",fault);}
        try{var failed=archive.AddDuration();if(failed.Count>0)SetStatus("Recording length not added to every name · could not rename: "+string.Join(", ",failed));}
        catch(Exception ex){SetStatus("Recording length not added to the names · "+ex.Message);}
    }
    async Task RetitleAfterStop(SessionFiles archive){
        string? answer;
        try{answer=await (TopicAfterStopPrompt?.Invoke()??TopicPromptWindow.Ask("",AppTheme.Mode(this),this,afterStop:true));}catch(Exception ex){SetStatus("Topic suffix · "+ex.Message);return;}
        if(string.IsNullOrWhiteSpace(answer)||SessionFiles.CleanTopic(answer).Length==0)return;
        if(!videoTask.IsCompleted){SetStatus("The topic suffix is added once the screen video is finished …");try{await videoTask;}catch(Exception fault){Faults.Note("screen video",fault);}}
        try{
            var (clean,failed)=archive.Retitle(answer);
            SetStatus(failed.Count==0?$"Topic suffix “{clean}” added to the folder and file names":"Topic suffix added · could not rename: "+string.Join(", ",failed));
        }catch(Exception ex){SetStatus("Topic suffix not added · "+ex.Message);}
    }
}
