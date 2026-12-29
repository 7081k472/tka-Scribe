using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
namespace TkaScribe;

// One dictation at a time: shortcut → start sound, overlay, microphone; the recognition model loads meanwhile (the audio waits for it);
// shortcut again (or releasing a held shortcut) → stop sound, transcription; then the text is pasted, or, with the prompt shortcut, the
// prompt menu appears, the summary model rewrites the text and a short countdown (with a tick per second) gives time to click into the
// right place before the result is pasted into the window in front. ✕ or Esc cancel in every phase: nothing is pasted, and nothing is
// saved unless a prompt result already exists (then it stays in the clipboard and the history). Not while a recording runs (both would
// need the microphone and the graphics chip).
internal sealed class DictationController : IAsyncDisposable
{
    enum Phase{Idle,Recording,Finishing,Menu,Rewriting,Countdown,Pasting}
    readonly AppSettings settings;readonly Func<bool> blocked;readonly Action<string> status;readonly Dispatcher dispatcher;
    GlobalHotKeys? keys;readonly List<int> sessionKeys=new(),menuKeys=new();DictationOverlay? overlay;
    volatile Phase phase=Phase.Idle;bool withPrompt;IntPtr target;
    // captureStopped is true outside a dictation: a microphone kept open delivers audio all the time, and it is discarded then.
    Capture? capture;readonly List<float> audio=new();readonly object gate=new();bool captureStopped=true;
    // 0.12.8.4: the microphone kept open between dictations (Settings › Dictation › Keep the microphone open), for the device it was opened on.
    Capture? openMic;string? openMicKey;bool warmedWindow;
    // 0.15.2.1: after a dictation the microphone stays open for some minutes (MicrophoneMinutes); the timer closes it.
    DispatcherTimer? micTimer;bool micWaiting;
    bool KeepsMicrophone=>settings.Dictation.Enabled&&(settings.Dictation.KeepMicrophoneOpen||settings.Dictation.MicrophoneMinutes>0);
    void CloseMicrophoneLater(){
        int minutes=settings.Dictation.MicrophoneMinutes;if(settings.Dictation.KeepMicrophoneOpen||minutes<=0)return;
        micTimer??=new DispatcherTimer(TimeSpan.FromMinutes(5),DispatcherPriority.Background,(_,_)=>{micTimer!.Stop();micWaiting=false;if(phase==Phase.Idle)ReadyMicrophone();},dispatcher);
        micTimer.Stop();micTimer.Interval=MicrophoneTimeForTest??TimeSpan.FromMinutes(minutes);micWaiting=true;micTimer.Start();
    }
    internal TimeSpan? MicrophoneTimeForTest {get;set;}
    Task<Engine?>? engineTask;Task? feeder;readonly Segments segments=new();CancellationTokenSource? run;TaskCompletionSource<bool>? countdownDone;
    SummaryModel? rewriter;DispatcherTimer? unloadTimer;DateTimeOffset started;string modelName="";long lastLevelTicks;
    float heardPeak;bool silenceShown;
    // True while a meeting recording runs: then the loudspeakers are never muted (the computer audio is being recorded).
    internal Func<bool>? MeetingRunning;
    internal string Problem {get;private set;}="";
    internal bool Active=>phase!=Phase.Idle;
    internal DictationOverlay? Overlay=>overlay;
    // True while a dictation runs (the program icon turns orange), false when it ended.
    internal event Action<bool>? ActiveChanged;
    // True while the dictation records from the microphone (a running recording pauses its microphone meanwhile), false once it stopped.
    internal event Action<bool>? MicrophoneInUse;bool micInUse;
    void UseMicrophone(bool on){if(micInUse==on)return;micInUse=on;MicrophoneInUse?.Invoke(on);}
    // Tests: recognition and rewriting without models, audio without a microphone, the end of a dictation, the paste target and the countdown.
    internal Func<float[],Task<string>>? TranscribeForTest;internal Func<DictationPrompt,string,Action<string>,CancellationToken,Task<string>>? RewriteForTest;internal bool NoMicrophoneForTest;
    internal Func<IntPtr>? TargetForTest;internal Func<IntPtr,bool>? UsableTargetForTest;internal TimeSpan CountdownStep=TimeSpan.FromSeconds(1);
    internal Task Finished {get;private set;}=Task.CompletedTask;
    // Countdown steps shown (tests: one tick per second).
    internal int TicksPlayed {get;private set;}
    internal DictationRecord? LastRecord {get;private set;}
    internal DictationController(AppSettings settings,Func<bool> blocked,Action<string> status,Dispatcher dispatcher){this.settings=settings;this.blocked=blocked;this.status=status;this.dispatcher=dispatcher;}
    void SetPhase(Phase value){bool was=phase!=Phase.Idle;phase=value;bool now=phase!=Phase.Idle;if(was!=now)ActiveChanged?.Invoke(now);if(was&&!now&&ApplyPending)dispatcher.InvokeAsync(Apply);}
    // Registers the shortcuts from the settings (again after Settings › Apply). Problem names a shortcut Windows refused.
    internal void Apply(){
        if(disposed)return;if(Active){ApplyPending=true;return;}ApplyPending=Suspended=false;
        var options=settings.Dictation;options.Normalize();keys??=new GlobalHotKeys();keys.Clear();sessionKeys.Clear();menuKeys.Clear();Problem="";
        PruneHistory();
        // 0.12.6: a model kept ready that no longer fits the settings is closed; "never unload" also prepares one shortly after the start.
        if(spare!=null&&(!options.Enabled||options.KeepModelMinutes==0||spareKey!=EngineKey(settings.Recognition.SelectedModel)))DropSpare();
        if(options.Enabled&&options.KeepModelMinutes<0&&spare==null&&TranscribeForTest==null)_=dispatcher.InvokeAsync(async()=>{await Task.Delay(TimeSpan.FromSeconds(20));if(phase==Phase.Idle)KeepEngineReady();});
        // The dictation window is created ahead (hidden), so its first appearance does not wait for the window to be built.
        // 0.12.8.4 (user request 2026-12-04, no felt delay): it is also shown once off-screen and hidden again at once (layout and window
        // shown once), the code of a start is compiled ahead, and the microphone is prepared (or kept open, if chosen).
        if(options.Enabled)_=dispatcher.InvokeAsync(()=>{if(disposed)return;var v=View();new System.Windows.Interop.WindowInteropHelper(v).EnsureHandle();
            if(!warmedWindow&&phase==Phase.Idle){warmedWindow=true;v.WarmUp();}ReadyMicrophone();_=Task.Run(PrepareCode);},DispatcherPriority.ApplicationIdle);
        else{CloseMicrophone();MicrophonePrep.Drop();}
        if(!options.Enabled)return;var failed=new List<string>();
        foreach(var (text,prompt) in new[]{(options.PasteShortcut,false),(options.PromptShortcut,true)}){
            var shortcut=Shortcut.Parse(text);if(shortcut==null){failed.Add(text);continue;}
            if(keys.Register(shortcut,()=>Pressed(prompt,shortcut.Key))==0)failed.Add(shortcut.ToString());
        }
        if(failed.Count>0){Problem="Dictation shortcut in use by another program: "+string.Join(", ",failed)+" · choose another one in Settings › Dictation";status(Problem);}
    }
    // While a shortcut box of the settings has the focus the shortcuts are released, so they can be typed into it. Until 0.14.0.2 they were
    // released as long as Settings was open, so no dictation could be started (defect 2026-12-09). A running dictation keeps its keys.
    internal bool Suspended {get;private set;}
    internal void Suspend(){if(Active)return;Suspended=true;keys?.Clear();sessionKeys.Clear();menuKeys.Clear();}
    internal void Resume(){if(Suspended)Apply();}
    internal static IDisposable WhileSettingsOpen(DictationController? controller){
        void Typing(bool on){if(on)controller?.Suspend();else controller?.Resume();}
        ShortcutBox.Typing+=Typing;return new Released(()=>ShortcutBox.Typing-=Typing);
    }
    sealed class Released(Action end) : IDisposable{public void Dispose()=>end();}
    // Settings applied during a dictation take effect when it ends (registering again would release its Esc and menu keys).
    internal bool ApplyPending {get;private set;}
    internal void Pressed(bool prompt,Key key){
        switch(phase){
            case Phase.Idle:Begin(prompt,key);break;
            case Phase.Recording:if(prompt)withPrompt=true;_=End();break;
            case Phase.Menu:Cancel();break;
            case Phase.Countdown:countdownDone?.TrySetResult(true);break;
        }
    }
    DictationOverlay View(){if(overlay==null){overlay=new DictationOverlay(settings.Theme);overlay.Cancelled+=Cancel;overlay.Finished+=Finish;overlay.PromptsChosen+=ToPrompts;}return overlay;}
    // ✎ in a plain dictation: stop like ⏎, then show the prompt menu instead of pasting (0.12.3).
    internal void ToPrompts(){if(phase!=Phase.Recording)return;withPrompt=true;overlay?.PromptsButton.SetCurrentValue(System.Windows.UIElement.VisibilityProperty,System.Windows.Visibility.Collapsed);Prepare(run?.Token??CancellationToken.None);_=End();}
    // ⏎: recording → stop and use the text; menu → paste the text without a prompt; countdown → paste at once.
    internal void Finish(){
        switch(phase){
            case Phase.Recording:_=End();break;
            case Phase.Menu:overlay?.Choose(-1);break;
            case Phase.Countdown:countdownDone?.TrySetResult(true);break;
        }
    }
    internal void Begin(bool prompt,Key key=Key.None){
        if(phase!=Phase.Idle)return;
        if(blocked()){var o=View();o.Message("Dictation is not available right now · a recording is being finished or files are transcribed");HideLater(2500);return;}
        string id=settings.Recognition.SelectedModel;
        if(TranscribeForTest==null&&!ModelStore.Installed(id)){var o=View();o.Message(Models.Name(id)+" is not installed · download it in Settings › Models");HideLater(3500);return;}
        SetPhase(Phase.Recording);withPrompt=prompt;micTimer?.Stop();micWaiting=false;target=TargetForTest?.Invoke()??TextPaste.GetForegroundWindow();started=DateTimeOffset.Now;modelName=Models.Name(id);
        lock(gate){audio.Clear();captureStopped=false;}lock(segments)segments.Clear();run=new();var token=run.Token;
        heardPeak=0;silenceShown=false;microphoneReady=0;pressedTicks=Stopwatch.GetTimestamp();beganNs=Clock.Ns;StartTimes=new();
        // 0.12.6: the window comes first (it says at once that the shortcut was heard); everything slow runs afterwards or off the UI thread.
        var view=View();view.Reset(false);view.Recording("Starting microphone …");view.PromptsButton.Visibility=prompt?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
        var times=StartTimes;dispatcher.InvokeAsync(()=>times.WindowMs=Since(pressedTicks),DispatcherPriority.Loaded);
        DictationSounds.Muted=NoMicrophoneForTest;
        if(settings.Dictation.StartSound||settings.Dictation.StopSound)DictationSounds.Wake(); // 0.12.9.15: keeps a wireless headset's output awake for the sounds
        // 0.12.8.4: a microphone kept open records from this moment (ready at once); otherwise the capture opens the device prepared ahead and
        // reports its first packet (FirstAudio), not only the first full frame of 0.32 s.
        if(!NoMicrophoneForTest)try{
                if(openMic is {FatalError:null} open&&openMicKey==settings.MicrophoneId){openMic=null;capture=open;times.MicrophoneKeptOpen=true;if(open.HasFirstAudio)MicrophoneReady();}
                else{CloseMicrophone();capture=NewCapture();capture.Start();}
            }
            catch(Exception ex){SetPhase(Phase.Idle);DictationSounds.Sleep(0);lock(gate)captureStopped=true;view.Message("Microphone not available · "+ex.Message);HideLater(3500);return;}
        UseMicrophone(true);SessionKey(Key.Escape,Cancel);
        // The transcription model starts on a worker thread (process start and checks no longer hold up the window); a model kept ready is taken at once.
        if(TranscribeForTest==null){engineTask=TakeEngine(id);feeder=Feed(token);}
        if(prompt||settings.Dictation.CorrectText)Prepare(token);
        if(key!=Key.None&&settings.Dictation.Mode!="Toggle")_=WatchRelease(key);
        Finished=new TaskCompletionSource().Task; // replaced in End
        if(NoMicrophoneForTest)MicrophoneReady();
    }
    // 0.12.6: the start sound plays when the microphone really delivers audio, so everything said after the sound is recorded. The microphone
    // is opened before the sound (on its own thread); on most devices this takes a few hundredths of a second, on Bluetooth headsets longer.
    int microphoneReady;long pressedTicks,beganNs;
    internal sealed class StartTiming{public double WindowMs=-1,MicrophoneMs=-1,ModelMs=-1,DeviceMs=-1,WholeMs=-1;public bool ModelWasReady,MicrophoneKeptOpen;}
    // 0.12.8.7: a passing note of the capture (an audio gap was marked, the device reconnected) goes to the status line; the dictation window
    // keeps its recording dot. Only a microphone that is not available replaces it ("Microphone · …").
    internal static bool ShowsInWindow(string message)=>message.Contains("unavailable",StringComparison.OrdinalIgnoreCase)||message.Contains("failed",StringComparison.OrdinalIgnoreCase);
    Capture NewCapture(){
        Capture? c=null;
        c=new(0,false,Heard,message=>dispatcher.InvokeAsync(()=>{status("Dictation · "+message);if(phase==Phase.Recording&&ShowsInWindow(message))overlay?.State("Microphone · "+message);}),settings.MicrophoneId,(_,bands)=>Bands(bands)){UsePrepared=true,
            FirstAudio=()=>{if(phase!=Phase.Recording)return;long opened=c!.StartedTicks;if(opened!=0)StartTimes.DeviceMs=Math.Round(Stopwatch.GetElapsedTime(pressedTicks,opened).TotalMilliseconds,1);MicrophoneReady();}};
        return c;
    }
    // Between dictations: the microphone kept open (when chosen), otherwise only the device prepared for the next start (not opened).
    internal void ReadyMicrophone(){
        if(disposed||NoMicrophoneForTest)return;var o=settings.Dictation;
        if(!o.Enabled){CloseMicrophone();MicrophonePrep.Drop();return;}
        if(!o.KeepMicrophoneOpen&&micWaiting&&o.MicrophoneMinutes>0&&openMic is {FatalError:null}&&openMicKey==settings.MicrophoneId)return;
        if(!o.KeepMicrophoneOpen){micTimer?.Stop();micWaiting=false;CloseMicrophone();MicrophonePrep.Warm(settings.MicrophoneId);return;}
        if(openMic!=null&&(openMicKey!=settings.MicrophoneId||openMic.FatalError!=null))CloseMicrophone();
        if(openMic==null&&phase==Phase.Idle){try{var c=NewCapture();c.Start();openMic=c;openMicKey=settings.MicrophoneId;}catch(Exception ex){status("Dictation · the microphone could not be kept open: "+ex.Message);}}
    }
    internal bool MicrophoneKeptOpen=>openMic!=null;
    void CloseMicrophone(){var c=openMic;openMic=null;if(c!=null)_=Task.Run(c.Dispose);}
    // The code of a start is compiled once ahead (a first dictation otherwise compiles it while you wait).
    static int codePrepared;
    static void PrepareCode(){
        if(Interlocked.Exchange(ref codePrepared,1)==1)return;
        const System.Reflection.BindingFlags all=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.DeclaredOnly;
        foreach(var type in new[]{typeof(DictationController),typeof(DictationOverlay),typeof(Capture),typeof(Resampler),typeof(LevelMeter),typeof(Spectrum),typeof(DictationSounds)})
            foreach(var m in type.GetMethods(all).Cast<System.Reflection.MethodBase>().Concat(type.GetConstructors(all)))
                if(!m.IsAbstract&&!m.ContainsGenericParameters&&!m.DeclaringType!.ContainsGenericParameters)try{System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle);}catch(Exception){}
    }
    // Measured times of the last start (tests and the diagnostics log).
    internal StartTiming StartTimes {get;private set;}=new();
    static double Since(long ticks)=>Math.Round(Stopwatch.GetElapsedTime(ticks).TotalMilliseconds,1);
    void MicrophoneReady(){
        if(Interlocked.Exchange(ref microphoneReady,1)==1)return;var times=StartTimes;times.MicrophoneMs=Since(pressedTicks);var thisRun=run;
        dispatcher.InvokeAsync(()=>{if(phase==Phase.Recording&&run==thisRun&&!silenceShown)overlay?.Live();});
        bool sound=settings.Dictation.StartSound,mute=settings.Dictation.MuteOutput&&MeetingRunning?.Invoke()!=true;
        // 0.12.4: the loudspeakers are muted once the start sound has played (it would be muted too), never during a meeting recording.
        _=Task.Run(async()=>{
            if(sound)DictationSounds.PlayStart();
            if(!mute)return;for(int i=0;i<40&&DictationSounds.Playing>0;i++)await Task.Delay(25);
            await dispatcher.InvokeAsync(()=>{if(phase==Phase.Recording&&run==thisRun)OutputMute.Mute();});
        });
    }
    // ✕ or Esc. While recording the capture stops at once; later phases notice the cancelled token. A prompt result that is ready stays in the clipboard.
    internal void Cancel(){
        if(phase==Phase.Idle)return;var token=run;
        if(phase==Phase.Recording){_=End(cancelled:true);return;}
        if(phase==Phase.Menu){overlay?.Choose(-3);return;}
        if(phase==Phase.Countdown){countdownDone?.TrySetResult(false);return;}
        token?.Cancel();
    }
    // Automatic: a press held longer than 0.4 s is push-to-talk and releasing it ends the dictation. Hold: releasing always ends it.
    async Task WatchRelease(Key key){
        await Task.Delay(400);if(phase!=Phase.Recording)return;
        if(!KeyboardState.Down(key)){if(settings.Dictation.Mode=="Hold")_=End();return;}
        while(phase==Phase.Recording&&KeyboardState.Down(key))await Task.Delay(25);
        if(phase==Phase.Recording)_=End();
    }
    void Heard(Frame frame){
        if(frame.Samples.Length==0)return;if(phase==Phase.Recording&&Volatile.Read(ref microphoneReady)==0)MicrophoneReady();
        int heard;float framePeak=DictationSilence.Peak(frame.Samples);lock(gate){if(captureStopped)return;audio.AddRange(frame.Samples);heard=audio.Count;if(framePeak>heardPeak)heardPeak=framePeak;}
        // 0.12.4: after a stretch of nothing but digital silence the window says so while you still speak.
        // 0.12.9.15 (user report 2026-12-07, notice although the microphone works): microphones with built-in noise suppression (here a
        // built-in microphone array) deliver near-digital silence in pauses, measured up to 2.5 s, also before the first word; two seconds were too
        // short and the notice then stayed although speech came. It now waits NoticeAfter and gives way to the recording dot at the first sound.
        if(DictationSilence.NoticeChange(silenceShown,heard,heardPeak) is bool show){silenceShown=show;dispatcher.InvokeAsync(()=>{if(phase!=Phase.Recording)return;if(show)overlay?.State(DictationSilence.Notice);else overlay?.Live();});}
    }
    // 0.12.7.3: the frequency bands of the microphone for the visualizer, as in the main window (Capture measures them per packet); at most
    // about 60 updates per second reach the window.
    void Bands(float[] bands){
        if(phase!=Phase.Recording)return; // a microphone kept open measures all the time; only a dictation shows it
        long now=Environment.TickCount64;if(now-Interlocked.Read(ref lastLevelTicks)<15)return;Interlocked.Exchange(ref lastLevelTicks,now);
        dispatcher.InvokeAsync(()=>{if(phase==Phase.Recording)overlay?.Level(bands);});
    }
    internal void FeedForTest(float[] samples){lock(gate)audio.AddRange(samples);}
    internal void HeardForTest(float[] samples)=>Heard(new Frame(0,0,0,samples));
    internal int HeardSamples{get{lock(gate)return audio.Count;}}
    async Task<Engine?> StartEngine(string id,CancellationToken token){
        var engine=new Engine(Recognized,message=>{if(message.StartsWith("ERROR",StringComparison.Ordinal)||message.StartsWith("Recognition stopped",StringComparison.Ordinal))dispatcher.InvokeAsync(()=>status("Dictation · "+message));}){FinalizationTimeout=TimeSpan.FromSeconds(60),ProbeRole="dictation",OwnsDiagnostics=false};
        try{
            await engine.Start(Models.PathFor(id),false,false,true,language:"auto",drafts:true,levelAdjustment:settings.LevelAdjustment,glossary:settings.ActiveGlossary,configuration:settings.Recognition);
            return engine;
        }catch(Exception ex){try{await engine.DisposeAsync();}catch{}if(!token.IsCancellationRequested)await dispatcher.InvokeAsync(()=>status("Dictation · the transcription model did not start: "+ex.Message));return null;}
    }
    // 0.12.6: after a dictation the next transcription model is started in the background and kept ready (as long as Settings › Prompts & Style
    // keeps models loaded; "right away" keeps none). The next dictation then shows text at once instead of after the model load. A changed
    // model or changed settings start a fresh one. Audio is never lost either way: it is kept from the first moment and fed once the model is there.
    Task<Engine?>? spare;string spareKey="";DispatcherTimer? spareTimer;bool disposed;
    string EngineKey(string id)=>id+"|"+System.Text.Json.JsonSerializer.Serialize(settings.Recognition)+"|"+settings.LevelAdjustment+"|"+string.Join("\n",settings.ActiveGlossary);
    internal bool EngineKeptReady=>spare!=null;
    // Model and settings of the engine in use; Reused counts dictations that took over a loaded model (tests).
    string engineModel="",engineKey="";internal int Reused {get;private set;}
    // The whole dictation once more in one piece: only when it was longer than one window and the graphics chip computes it (about 1 s per minute).
    bool WholePass(Engine engine,float[] samples)=>Models.IsParakeet(engineModel)&&engine.OnGpu&&samples.Length>(settings.Recognition.Parakeet.WindowSeconds+settings.Recognition.Parakeet.RightContextSeconds)*16000&&!DictationSilence.Only(samples);
    Task<Engine?> TakeEngine(string id){
        engineModel=id;engineKey=EngineKey(id);
        var times=StartTimes;long from=pressedTicks;var ready=spare;spare=null;spareTimer?.Stop();
        if(ready!=null&&spareKey==EngineKey(id)&&!(ready.IsCompleted&&(!ready.IsCompletedSuccessfully||ready.Result==null||ready.Result.Failed))){times.ModelWasReady=ready.IsCompletedSuccessfully;if(ready.IsCompletedSuccessfully&&ready.Result!.FeedSequence>0)Reused++;return Measure(ready);}
        if(ready!=null)_=DisposeEngine(ready);
        return Measure(Task.Run(()=>StartEngine(id,run?.Token??CancellationToken.None)));
        async Task<Engine?> Measure(Task<Engine?> task){var engine=await task;times.ModelMs=Since(from);return engine;}
    }
    // used: the engine of the dictation that just ended; it is kept as it is when it still fits the settings (0.15.2.1), otherwise a new one starts.
    void KeepEngineReady(Task<Engine?>? used=null){
        string id=settings.Recognition.SelectedModel;
        if(disposed||TranscribeForTest!=null||!settings.Dictation.Enabled||settings.Dictation.KeepModelMinutes==0||spare!=null||!ModelStore.Installed(id)){if(used!=null)_=DisposeEngine(used);return;}
        string key=EngineKey(id);if(used!=null&&engineKey!=key){_=DisposeEngine(used);used=null;}
        spareKey=key;spare=used??Task.Run(async()=>{await Task.Delay(1500);return await StartEngine(id,CancellationToken.None);});
        int minutes=settings.Dictation.KeepModelMinutes;if(minutes<0)return;
        spareTimer??=new DispatcherTimer(TimeSpan.FromMinutes(10),DispatcherPriority.Background,(_,_)=>{spareTimer!.Stop();if(phase==Phase.Idle)DropSpare();},dispatcher);
        spareTimer.Stop();spareTimer.Interval=TimeSpan.FromMinutes(minutes);spareTimer.Start();
    }
    void DropSpare(){var s=spare;spare=null;spareTimer?.Stop();if(s!=null)_=DisposeEngine(s);}
    static async Task DisposeEngine(Task<Engine?> task){try{var engine=await task;if(engine!=null){engine.FinalizationTimeout=TimeSpan.FromSeconds(1);await engine.DisposeAsync();}}catch(Exception fault){Faults.Note("closing the dictation model",fault);}}
    internal string StartSummary(){var t=StartTimes;return $"window {Ms(t.WindowMs)} · microphone {Ms(t.MicrophoneMs)}{(t.MicrophoneKeptOpen?" (kept open)":t.DeviceMs>=0?" (device open "+Ms(t.DeviceMs)+")":"")} · model {(t.ModelWasReady?"kept ready":Ms(t.ModelMs))}{(t.WholeMs>=0?" · whole pass "+Ms(t.WholeMs):"")}";static string Ms(double v)=>v<0?"–":v.ToString("0",System.Globalization.CultureInfo.InvariantCulture)+" ms";}
    void Recognized(TranscriptEvent e){
        if(e.kind is not ("final" or "partial"))return;string text;
        lock(segments){segments.Apply(e);text=CurrentText();}
        dispatcher.InvokeAsync(()=>{if(phase==Phase.Recording)overlay?.Text(text);});
    }
    string CurrentText()=>string.Join(" ",segments.Ordered.Where(e=>e.kind is "final" or "partial"&&!string.IsNullOrWhiteSpace(e.text)).Select(e=>e.text.Trim()));
    // The recorded audio goes to the recognizer once it is ready (as fast as it takes it), then live until the dictation ends.
    async Task Feed(CancellationToken token){
        var engine=await engineTask!;if(engine==null)return;int fed=0;
        // The first frame of a further dictation starts a new recognition window (Reset); its time follows the one before.
        bool again=engine.FeedSequence>0;long basis=Math.Max(engine.FeedEndNs,Math.Max(engine.OriginNs,beganNs));
        while(!token.IsCancellationRequested){
            float[]? chunk=null;bool done;
            lock(gate){int available=audio.Count-fed;done=captureStopped&&available==0;if(available>=5120||captureStopped&&available>0){int n=Math.Min(5120,available);chunk=audio.GetRange(fed,n).ToArray();}}
            if(done)break;
            if(chunk==null){await Task.Delay(30);continue;}
            if(engine.PendingSamples>48000){await Task.Delay(15);continue;}
            engine.Enqueue(new Frame(1,engine.FeedSequence++,basis+(long)(fed/16000.0*1e9),chunk,Reset:again));again=false;fed+=chunk.Length;engine.FeedEndNs=basis+(long)(fed/16000.0*1e9);
        }
    }
    void Prepare(CancellationToken token){
        if(RewriteForTest!=null)return;unloadTimer?.Stop();
        var package=ModelStore.SummaryFor(settings.Summary.Model);if(package==null||!ModelStore.Installed(package.Id))return;
        rewriter??=new SummaryModel(settings.Summary,_=>{});var model=rewriter;
        _=Task.Run(async()=>{try{await model.Prepare(token);}catch(Exception fault){Faults.Note("loading the dictation prompt model",fault);}});
    }
    internal Task End()=>End(false);
    async Task End(bool cancelled){
        if(phase!=Phase.Recording)return;SetPhase(Phase.Finishing);overlay?.PromptsButton.SetCurrentValue(System.Windows.UIElement.VisibilityProperty,System.Windows.Visibility.Collapsed);var done=new TaskCompletionSource();Finished=done.Task;var token=run?.Token??CancellationToken.None;if(cancelled)run?.Cancel();
        var view=View();Task<Engine?>? used=null;
        try{
            OutputMute.Restore();
            if(!cancelled&&settings.Dictation.StopSound)DictationSounds.PlayStop();
            // A microphone kept open stays open: only the audio that waits for a full frame is handed over (Flush).
            var c=capture;capture=null;
            if(c!=null){if(KeepsMicrophone&&openMic==null&&c.FatalError==null&&!disposed){await c.Flush();openMic=c;openMicKey=settings.MicrophoneId;CloseMicrophoneLater();}else await Task.Run(c.Dispose);}
            UseMicrophone(false);
            float[] samples;lock(gate){captureStopped=true;samples=audio.ToArray();}
            if(cancelled){await DropEngine();Cancelled();return;}
            view.Working("Transcribing …");
            string text;
            if(TranscribeForTest!=null)text=await TranscribeForTest(samples);
            else{
                if(engineTask!=null&&!engineTask.IsCompleted)view.Working("Loading model …");
                var engine=engineTask==null?null:await engineTask;
                if(token.IsCancellationRequested){await DropEngine();Cancelled();return;}
                if(engine==null){view.Message("The transcription model did not start · see the status line");HideLater(4000);Save("",samples);return;}
                view.Working("Transcribing …");if(feeder!=null)await feeder;
                if(token.IsCancellationRequested){await DropEngine();Cancelled();return;}
                // The worker stays: the next dictation uses the loaded model at once. Nemotron streams cannot be started again after their end.
                bool complete=Models.IsParakeet(engineModel)||Models.IsChunked(engineModel);
                if(complete)complete=await engine.Complete(1,token);else await engine.DisposeAsync();
                lock(segments)text=CurrentText();
                if(complete){
                    if(!token.IsCancellationRequested&&WholePass(engine,samples)){
                        var clock=Stopwatch.GetTimestamp();string? whole=await engine.Whole(samples,settings.LevelAdjustment,TimeSpan.FromSeconds(5+samples.Length/16000.0*.2),token);
                        if(whole!=null&&DictationPieces.Plausible(text,whole))text=whole;StartTimes.WholeMs=whole==null?-1:Since(clock);
                    }
                    if(!engine.Failed&&engine.Restarts==0){used=engineTask;engineTask=null;}
                }
                if(used==null&&engineTask is {} ended)_=DisposeEngine(ended);
            }
            if(token.IsCancellationRequested){Cancelled();return;}
            text=text.Trim();if(settings.Dictation.RemoveFillers)text=DictationFillers.Remove(text);
            // Nemotron already gets the glossary while it recognizes.
            if(TranscribeForTest!=null||settings.Recognition.SelectedModel!="nemotron")text=GlossaryMatcher.Apply(text,settings.ActiveGlossary);
            if(!DictationSilence.HasWords(text)){bool silent=DictationSilence.Only(samples);view.Message(silent?DictationSilence.Notice:"No speech recognized");HideLater(silent?5000:2000);return;}
            if(!withPrompt){await PasteDictated(text,samples,target,token);return;}
            SetPhase(Phase.Menu);var prompts=settings.Dictation.Prompts;var chosen=new TaskCompletionSource<int>();
            view.Menu(text,prompts,i=>chosen.TrySetResult(i));MenuKeys(prompts.Count);
            int index=await chosen.Task;RemoveMenuKeys();
            if(index==-3||token.IsCancellationRequested){Cancelled();return;}
            if(index<0||index>=prompts.Count){await PasteDictated(text,samples,target,token);return;}
            await Rewrite(prompts[index],text,samples,token);
        }catch(OperationCanceledException){Cancelled();}
        catch(Exception ex){status("Dictation · "+ex.Message);view.Message("Dictation failed · "+ex.Message);HideLater(4000);}
        finally{OutputMute.Restore();DictationSounds.Sleep();UseMicrophone(false);RemoveMenuKeys();RemoveSessionKeys();SetPhase(Phase.Idle);engineTask=null;feeder=null;run?.Cancel();run=null;lock(gate)captureStopped=true;done.TrySetResult();KeepEngineReady(used);ReadyMicrophone();}
    }
    // The dictated text without a prompt: corrected first when that option is on (a failed correction pastes the recognized text).
    async Task PasteDictated(string text,float[] samples,IntPtr into,CancellationToken token){
        string? corrected=null;
        if(settings.Dictation.CorrectText){
            SetPhase(Phase.Rewriting);var view=View();view.State("Correcting …");view.FinishButton.Visibility=System.Windows.Visibility.Collapsed;view.Progress(null);
            var meter=new RewriteProgress(text.Length,1.0);
            try{corrected=await CorrectText(text,token,value=>dispatcher.InvokeAsync(()=>{if(phase==Phase.Rewriting){var (share,left)=meter.Update(value);view.Progress(share);view.State("Correcting …"+RewriteProgress.Left(left));}}));}
            catch(OperationCanceledException) when(token.IsCancellationRequested){Cancelled();return;}
            catch(Exception ex){status("Dictation correction skipped · "+ex.Message);}
            if(token.IsCancellationRequested){Cancelled();return;}
        }
        var record=Save(text,samples,corrected:corrected);await Paste(corrected??text,record,into,submit:settings.Dictation.SubmitPlain);
    }
    // Spelling and misheard words, with the glossary as correct spellings; no rewording.
    internal Func<string,CancellationToken,Task<string>>? CorrectForTest;
    internal async Task<string> CorrectText(string text,CancellationToken token,Action<string>? partial=null){
        if(CorrectForTest!=null)return await CorrectForTest(text,token);
        var package=ModelStore.SummaryFor(settings.Summary.Model);if(package==null||!ModelStore.Installed(package.Id))throw new FileNotFoundException("No summary model is installed");
        rewriter??=new SummaryModel(settings.Summary,_=>{});unloadTimer?.Stop();using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);limit.CancelAfter(TimeSpan.FromMinutes(2));
        try{var result=await rewriter.Rewrite(DictationPromptText.CorrectSystem,DictationPromptText.Correct(text,settings.ActiveGlossary),partial,limit.Token);return result.Trim().Length==0?text:result.Trim();}
        finally{ScheduleUnload();}
    }
    async Task DropEngine(){var task=engineTask;engineTask=null;if(task==null)return;try{var engine=await task;if(engine!=null){engine.FinalizationTimeout=TimeSpan.FromSeconds(1);await engine.DisposeAsync();}}catch(Exception fault){Faults.Note("closing the dictation model",fault);}}
    void Cancelled(){overlay?.Message("Dictation cancelled · nothing was pasted");HideLater(1200);}
    async Task Rewrite(DictationPrompt prompt,string text,float[] samples,CancellationToken token){
        SetPhase(Phase.Rewriting);var view=View();view.State("“"+prompt.Name+"” …");view.Result("");view.FinishButton.Visibility=System.Windows.Visibility.Collapsed;view.Progress(null);
        var meter=new RewriteProgress(text.Length,RewriteProgress.LengthFactor(prompt));LastProgress.Clear();
        string result;
        try{result=await RewriteText(prompt,text,value=>dispatcher.InvokeAsync(()=>{if(phase!=Phase.Rewriting)return;view.Result(value);var (share,left)=meter.Update(value);LastProgress.Add(share);view.Progress(share);view.State("“"+prompt.Name+"” …"+RewriteProgress.Left(left));}),token);}
        catch(OperationCanceledException) when(token.IsCancellationRequested){Cancelled();return;}
        catch(Exception ex){TextPaste.Copy(text);Faults.Note("dictation prompt",ex);view.Message("Prompt failed · your text is in the clipboard");HideLater(5000);status("Dictation prompt · "+ex.Message);Save(text,samples);return;}
        if(token.IsCancellationRequested){Cancelled();return;}
        var record=Save(text,samples,prompt,result);view.Result(result);view.Progress(1);
        // Countdown: time to click into the right place; the text goes into the window that is in front when it ends.
        var into=await CountdownTarget();
        if(into==null){TextPaste.Copy(result);view.Reset(false);view.Message(countdownCancelled?"Not pasted · the text is in the clipboard":"No window to paste into · the text is in the clipboard");HideLater(3500);return;}
        await Paste(result,record,into.Value,1200,prompt.Submit);
    }
    bool countdownCancelled;
    internal readonly List<double> LastProgress=[];
    // Returns the window to paste into, or null (cancelled, or nothing usable in front: desktop, taskbar, this app).
    async Task<IntPtr?> CountdownTarget(){
        int seconds=settings.Dictation.CountdownSeconds;countdownCancelled=false;
        if(seconds>0){
            SetPhase(Phase.Countdown);countdownDone=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);int enter=SessionKey(Key.Enter,()=>countdownDone?.TrySetResult(true));
            try{
                for(int left=seconds;left>0;left--){
                    View().Countdown(left,TargetWindow.Describe(CurrentTarget()));if(settings.Dictation.CountdownTicks)DictationSounds.PlayTick();TicksPlayed++;
                    var step=Task.Delay(CountdownStep);var refresh=Task.Run(async()=>{for(int i=0;i<4;i++){await Task.Delay(CountdownStep/5);await dispatcher.InvokeAsync(()=>{if(phase==Phase.Countdown)View().Countdown(left,TargetWindow.Describe(CurrentTarget()));});}});
                    if(await Task.WhenAny(step,countdownDone.Task)==countdownDone.Task){if(!countdownDone.Task.Result){countdownCancelled=true;return null;}break;}
                }
            }finally{keys?.Unregister(enter);sessionKeys.Remove(enter);}
        }
        SetPhase(Phase.Pasting);var window=CurrentTarget();
        return (UsableTargetForTest??TargetWindow.Usable)(window)?window:null;
    }
    IntPtr CurrentTarget()=>TargetForTest?.Invoke()??TextPaste.GetForegroundWindow();
    // Rewrites a text with a prompt (also used by the history); the summary model stays loaded for a while afterwards.
    internal async Task<string> RewriteText(DictationPrompt prompt,string text,Action<string> partial,CancellationToken token=default){
        if(RewriteForTest!=null)return await RewriteForTest(prompt,text,partial,token);
        var package=ModelStore.SummaryFor(settings.Summary.Model);if(package==null||!ModelStore.Installed(package.Id))throw new FileNotFoundException("No summary model is installed · download one in Settings › Models");
        rewriter??=new SummaryModel(settings.Summary,_=>{});unloadTimer?.Stop();using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);limit.CancelAfter(TimeSpan.FromMinutes(5));
        try{return await rewriter.Rewrite(DictationPromptText.System,DictationPromptText.User(prompt,text,settings.Dictation.WritingStyle,settings.Dictation.CorrectText,settings.ActiveGlossary),partial,limit.Token);}
        finally{ScheduleUnload();}
    }
    // 0.12.4: optionally with a space after the text (the next dictation follows on) and Enter afterwards (sends a chat message).
    async Task Paste(string text,DictationRecord? record,IntPtr into,int showMs=500,bool submit=false){
        SetPhase(Phase.Pasting);var view=View();view.Working(submit?"Pasting and sending …":"Pasting …");
        bool ok=await TextPaste.Paste(settings.Dictation.AppendSpace&&!submit?text+" ":text,into,submit:submit);
        if(!ok){view.Message("The clipboard is busy · the text is in the history");HideLater(3000);return;}
        if(record!=null){record.Pasted=text;try{DictationHistory.Write(record);}catch(Exception fault){Faults.Note("saving the dictation",fault);}}
        view.Working("Pasted",false);HideLater(showMs);
    }
    DictationRecord? Save(string text,float[] samples,DictationPrompt? prompt=null,string? result=null,string? corrected=null){
        try{
            var record=DictationHistory.Save(DictationHistory.Folder(settings),new DictationRecord{Time=started,Seconds=samples.Length/16000.0,Model=modelName,Start=StartSummary(),Text=text,Corrected=corrected,PromptName=prompt?.Name,PromptText=prompt?.Text,Result=result});LastRecord=record;
            if(samples.Length>0)_=Task.Run(()=>DictationHistory.SaveAudio(record,samples));
            PruneHistory();
            return record;
        }catch(Exception ex){status("Dictation could not be saved · "+ex.Message);return null;}
    }
    // Keys that belong to a running dictation (Esc; Enter during the countdown) are global only while it runs.
    int SessionKey(Key key,Action action){if(keys==null)return 0;int id=keys.RegisterKey(key,action);if(id!=0)sessionKeys.Add(id);return id;}
    void RemoveSessionKeys(){foreach(int id in sessionKeys)keys?.Unregister(id);sessionKeys.Clear();}
    // While the prompt menu is open, 0–6 (also on the number pad) choose without moving the focus to the menu.
    void MenuKeys(int count){
        if(keys==null)return;var o=overlay;if(o==null)return;
        void Add(Key key,int index){int id=keys.RegisterKey(key,()=>o.Choose(index));if(id!=0)menuKeys.Add(id);}
        for(int i=0;i<=count;i++){Add(Key.D0+i,i-1);Add(Key.NumPad0+i,i-1);}
    }
    void RemoveMenuKeys(){foreach(int id in menuKeys)keys?.Unregister(id);menuKeys.Clear();}
    // Settings › Prompts & Style: unload right away (0), after some minutes, or never (-1, until the program ends). A dictation still running
    // keeps the timer waiting until it is over.
    internal int Unloads {get;private set;}
    void ScheduleUnload(){
        unloadTimer??=new DispatcherTimer(TimeSpan.FromMinutes(10),DispatcherPriority.Background,async(_,_)=>{if(phase is not Phase.Idle)return;unloadTimer!.Stop();if(rewriter!=null)try{await rewriter.Unload();Unloads++;}catch(Exception fault){Faults.Note("unloading the dictation prompt model",fault);}},dispatcher);
        unloadTimer.Stop();int minutes=settings.Dictation.KeepModelMinutes;if(minutes<0)return;
        unloadTimer.Interval=minutes==0?TimeSpan.FromSeconds(1):TimeSpan.FromMinutes(minutes);unloadTimer.Start();
    }
    // History limits (0.12.4), after every saved dictation and when the settings are applied.
    internal void PruneHistory(){
        int days=settings.Dictation.HistoryDays,max=settings.Dictation.HistoryMax;if(days<=0&&max<=0)return;string folder=DictationHistory.Folder(settings);
        _=Task.Run(()=>{try{DictationHistory.Prune(folder,days,max,DateTime.Now);}catch(Exception fault){Faults.Note("dictation history clean-up",fault);}});
    }
    DispatcherTimer? hideTimer;
    void HideLater(int ms){hideTimer?.Stop();hideTimer=new DispatcherTimer(TimeSpan.FromMilliseconds(ms),DispatcherPriority.Normal,(_,_)=>{hideTimer!.Stop();if(phase==Phase.Idle)overlay?.Reset(true);},dispatcher);hideTimer.Start();}
    public async ValueTask DisposeAsync(){
        disposed=true;OutputMute.Restore();micTimer?.Stop();run?.Cancel();keys?.Dispose();keys=null;try{capture?.Dispose();}catch{}capture=null;try{openMic?.Dispose();}catch{}openMic=null;MicrophonePrep.Drop();
        spareTimer?.Stop();if(spare is {} kept){spare=null;await DisposeEngine(kept);}
        if(engineTask!=null)try{var e=await engineTask;if(e!=null)await e.DisposeAsync();}catch(Exception fault){Faults.Note("closing the dictation model",fault);}
        if(rewriter!=null)try{await rewriter.DisposeAsync();}catch(Exception fault){Faults.Note("closing the dictation prompt model",fault);}
        overlay?.Close();overlay=null;
    }
}

// Progress of a rewrite by the summary model (0.12.3): the model writes its answer piece by piece, so the share of the expected length is a fair
// measure. The expected length is the dictation times a factor that depends on the prompt (a summary is shorter, an e-mail a bit longer);
// the time left comes from the writing speed so far. The bar never shows more than 95 % before the answer is complete.
internal sealed class RewriteProgress(int inputChars,double factor)
{
    readonly double expected=Math.Max(40,inputChars*factor);readonly System.Diagnostics.Stopwatch clock=new();
    internal static double LengthFactor(DictationPrompt prompt){
        string t=(prompt.Name+" "+prompt.Text).ToLowerInvariant();
        if(t.Contains("summar")||t.Contains("bullet")||t.Contains("short")||t.Contains("zusammenfass")||t.Contains("stichpunkt"))return .5;
        if(t.Contains("e-mail")||t.Contains("email")||t.Contains("mail")||t.Contains("message")||t.Contains("nachricht"))return 1.25;
        return 1.05;
    }
    internal (double Share,double? SecondsLeft) Update(string partial){
        int n=partial.Length;if(!clock.IsRunning)clock.Start();double share=Math.Min(.95,n/expected);
        double seconds=clock.Elapsed.TotalSeconds;double? left=seconds>.5&&n>10?Math.Max(0,(expected-n)/(n/seconds)):null;
        return (share,left);
    }
    internal static string Left(double? seconds)=>seconds is double s&&s>=2?$" about {Math.Ceiling(s):0} s left":"";
}