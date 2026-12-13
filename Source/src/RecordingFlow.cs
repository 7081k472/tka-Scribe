namespace TkaScribe;

// Where the recording stands, and what the buttons may do then. Until 0.14.0.6 five separate fields of the window said so, and every step
// of Start, Pause and Stop set the buttons itself. Now the window only reports what happened; which control is available follows from it.
// No window needed (tests: Unit).
internal sealed class RecordingFlow
{
    // A start or resume is under way: the model loads. A failed start is finished (Finishing) while it still counts as loading.
    internal bool Loading {get;private set;}
    // Audio is being recorded and recognized.
    internal bool Live {get;private set;}
    internal bool Paused {get;private set;}
    // Pause or Stop is under way: the recognition is closed, on Stop the files are completed.
    internal bool Finishing {get;private set;}
    // The files of the last recording are complete (also before the first recording).
    internal bool Saved {get;private set;}=true;
    // Started and neither paused nor stopped; stays true when the recognition failed, so that Stop can still save.
    internal bool Open {get;private set;}
    internal event Action? Changed;

    internal bool CanStart=>!Loading&&!Finishing&&!Open; // also resumes
    internal bool CanStop=>!Loading&&!Finishing&&(Open||Paused); // Pause and Stop
    internal bool Idle=>CanStart&&!Paused; // no recording at all: the topic can be changed

    // Start or resume; false while one is already starting or ending.
    internal bool BeginStart(){if(Loading||Finishing)return false;Loading=true;Live=false;Report();return true;}
    // The start is a new recording, not a resume.
    internal void NewRecording(){Saved=false;Report();}
    internal void Started(){Paused=false;Live=Open=true;Report();}
    internal void StartDone(){Loading=false;Report();}
    // The recognition failed while recording.
    internal void Lost(){if(!Live)return;Live=false;Report();}
    // Pause or Stop; false while one is already under way.
    internal bool BeginFinish(){if(Finishing)return false;Finishing=true;Live=false;Report();return true;}
    internal void FilesSaved(){Saved=true;Report();}
    internal void Finished(bool paused){Finishing=Live=Open=false;Paused=paused;Report();}
    // Clear all: ready for a new meeting.
    internal void Reset(){Live=Open=Paused=false;Saved=true;Report();}
    void Report()=>Changed?.Invoke();
    // The checks inside the window show single states.
    internal void Force(bool? live=null,bool? loading=null,bool? finishing=null,bool? saved=null){Live=live??Live;Loading=loading??Loading;Finishing=finishing??Finishing;Saved=saved??Saved;}

    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var f=new RecordingFlow();int reports=0;f.Changed+=()=>reports++;
        Check(f.CanStart&&!f.CanStop&&f.Idle&&f.Saved,"At first only Start is available");
        Check(f.BeginStart()&&!f.CanStart&&!f.CanStop&&!f.Idle&&!f.BeginStart(),"While the model loads nothing can be started or stopped");
        f.NewRecording();f.Started();f.StartDone();Check(f.Live&&!f.CanStart&&f.CanStop&&!f.Idle&&!f.Saved,"While recording, Pause and Stop are available");
        Check(f.BeginFinish()&&!f.Live&&!f.CanStart&&!f.CanStop&&!f.BeginFinish(),"While pausing nothing else can be done");
        f.Finished(paused:true);Check(f.Paused&&f.CanStart&&f.CanStop&&!f.Idle&&!f.Saved,"Paused: resume or stop; the topic stays as it is");
        Check(f.BeginStart()&&f.Paused&&!f.CanStop,"Resuming");f.Started();f.StartDone();Check(!f.Paused&&f.Live&&f.CanStop&&!f.CanStart,"Resumed");
        f.Lost();Check(!f.Live&&f.CanStop&&!f.CanStart,"After a failed recognition the recording can still be stopped and saved");
        f.BeginFinish();f.FilesSaved();f.Finished(paused:false);Check(f.Idle&&f.Saved&&!f.CanStop&&!f.Paused,"After Stop a new recording can start");
        // the start fails: it is finished like a stop while it still counts as loading
        f.BeginStart();f.NewRecording();Check(f.BeginFinish(),"A failed start can be finished");f.Finished(paused:false);Check(!f.CanStart,"A failed start ends only after it was cleaned up");f.StartDone();Check(f.Idle&&!f.CanStop,"After a failed start a new one is possible");
        f.BeginStart();f.Started();f.StartDone();f.BeginFinish();f.Finished(true);f.Reset();Check(f.Idle&&f.Saved&&!f.CanStop,"Clear all ends a paused recording");
        Check(reports>15,"Every change is reported to the window");
        Console.WriteLine("PASS: start, pause, resume, stop, failed start and failed recognition allow the right controls");
    }
}
