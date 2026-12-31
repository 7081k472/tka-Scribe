using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
namespace TkaScribe;
// Dictation (2026-11-29) and the speaker notice: shortcuts, options, prompt text, history files, sounds (--test) and the whole flow in a real
// window with recognition, rewriting and the paste keys replaced (--ui-test).
internal static class DictationTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        // shortcuts
        Check(Shortcut.Parse("Ctrl+Alt+Space") is {Modifiers:ModifierKeys.Control|ModifierKeys.Alt,Key:Key.Space}&&Shortcut.Parse("strg+alt+umschalt+leertaste")?.ToString()=="Ctrl+Alt+Shift+Space"&&Shortcut.Parse("Win+Shift+D")?.ToString()=="Shift+Win+D","Shortcuts are read in English and German and written in one form");
        Check(Shortcut.Parse("Shift+A")==null&&Shortcut.Parse("Space")==null&&Shortcut.Parse("Ctrl+Alt")==null&&Shortcut.Parse("Ctrl+A+B")==null&&Shortcut.Parse("")==null,"A shortcut needs Ctrl, Alt or Win and exactly one key");
        Check(Shortcut.Parse("Ctrl+Alt+5")?.Key==Key.D5&&Shortcut.Parse("Ctrl+Alt+5")!.ToString()=="Ctrl+Alt+5"&&Shortcut.From(ModifierKeys.Control,Key.LeftShift)==null,"Digits work and a modifier alone is no shortcut");
        // options
        var defaults=new DictationOptions();using(var endWave=new NAudio.Wave.WaveFileReader(new MemoryStream(DictationSounds.StopWave)))Check(endWave.TotalTime.TotalSeconds>.2&&endWave.WaveFormat.SampleRate==44100,"The end sound is a valid wave for the audio output ("+endWave.TotalTime.TotalSeconds.ToString("0.00")+" s)");
        Check(defaults.Enabled&&defaults.PasteShortcut=="Ctrl+Space"&&defaults.PromptShortcut=="Ctrl+Alt+Space"&&defaults.Mode=="Automatic"&&defaults.StartSound&&defaults.StopSound&&defaults.CountdownTicks&&defaults.Prompts.Count==6&&defaults.KeepModelMinutes==10,"Dictation defaults: on, Ctrl+Space and Ctrl+Alt+Space, automatic mode, all three sounds on, six prompts, model kept 10 minutes");
        var quiet=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>("{\"Sounds\":false}")!;quiet.Normalize();var loud=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>("{\"Sounds\":true}")!;loud.Normalize();
        Check(!quiet.StartSound&&!quiet.StopSound&&!quiet.CountdownTicks&&quiet.Sounds==null&&loud.StartSound&&loud.StopSound&&loud.CountdownTicks&&!System.Text.Json.JsonSerializer.Serialize(loud).Contains("\"Sounds\""),"A former \"sounds off\" switches all three sounds off; the former setting is not written again");
        var odd=new DictationOptions{Mode="x",PasteShortcut="A",PromptShortcut="",KeepModelMinutes=999,Prompts=[new(){Name=" ",Text="x"},new(){Name="Mail",Text=" Write a mail. "},..Enumerable.Range(0,9).Select(i=>new DictationPrompt{Name="P"+i,Text="T"})]};odd.Normalize();
        Check(odd.Mode=="Automatic"&&odd.PasteShortcut=="Ctrl+Space"&&odd.PromptShortcut=="Ctrl+Alt+Space"&&odd.KeepModelMinutes==120&&odd.Prompts.Count==6&&odd.Prompts[0].Name=="Mail"&&odd.Prompts[0].Text=="Write a mail.","Invalid dictation settings are repaired, at most six prompts are kept");
        // 0.15.1.2: the former default pair moves to the new one once; own shortcuts and a pair chosen after the move stay
        var formerKeys=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>("{\"PasteShortcut\":\"Ctrl+Alt+Space\",\"PromptShortcut\":\"Ctrl+Alt+Shift+Space\"}")!;formerKeys.Normalize();
        var own=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>("{\"PasteShortcut\":\"Ctrl+Alt+D\",\"PromptShortcut\":\"Ctrl+Alt+Shift+Space\"}")!;own.Normalize();
        var chosen=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>("{\"PasteShortcut\":\"Ctrl+Alt+Space\",\"PromptShortcut\":\"Ctrl+Alt+Shift+Space\",\"ShortcutDefaults\":2}")!;chosen.Normalize();
        Check(formerKeys.PasteShortcut=="Ctrl+Space"&&formerKeys.PromptShortcut=="Ctrl+Alt+Space"&&formerKeys.ShortcutDefaults==2&&own.PasteShortcut=="Ctrl+Alt+D"&&own.PromptShortcut=="Ctrl+Alt+Shift+Space"&&chosen.PasteShortcut=="Ctrl+Alt+Space"&&chosen.PromptShortcut=="Ctrl+Alt+Shift+Space","Former default shortcuts move to Ctrl+Space / Ctrl+Alt+Space once; own shortcuts stay");
        var former2=new DictationOptions{StyleExamples=" Liebe Grüße, Tom ",CountdownSeconds=4};former2.Normalize();Check(former2.WritingStyle=="Liebe Grüße, Tom"&&former2.StyleExamples==null&&former2.CountdownSeconds==3&&new DictationOptions().CountdownSeconds==3,"The former style examples are kept as the style description; the countdown is 3 s by default");
        var english=DictationOptions.DefaultPrompts();Check(english.Count==6&&english.All(p=>!p.Text.Any(c=>"äöüßÄÖÜ".Contains(c)))&&english.Where(p=>!p.Text.StartsWith("Translate")).All(p=>p.Text.StartsWith(DictationOptions.SameLanguage))&&english.Count(p=>p.Text.StartsWith("Translate"))==1,"The default prompts are English and answer in the language of the dictation, except the one explicit translation");
        var former=new DictationOptions{Prompts=[new(){Name="Höfliche E-Mail",Text="Formuliere aus dem Diktat eine höfliche, klar gegliederte E-Mail mit passender Anrede und Grußformel. Behalte alle Fakten bei und erfinde nichts dazu; fehlende Angaben (z. B. Namen) als [Platzhalter]."},new(){Name="Mein Prompt",Text="Mach es kürzer."}]};former.Normalize();
        Check(former.Prompts.Count==2&&former.Prompts[0].Name=="Polite e-mail"&&former.Prompts[1].Name=="Mein Prompt","A former German default prompt becomes the English one; a prompt of your own stays as it is");
        var none=new DictationOptions{Prompts=[]};none.Normalize();Check(none.Prompts.Count==6,"Without any prompt the default prompts come back");
        var json=System.Text.Json.JsonSerializer.Serialize(new AppSettings());var loaded=System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;Check(loaded.Dictation.Prompts.Count==6&&loaded.Dictation.Prompts[0].Name==DictationOptions.DefaultPrompts()[0].Name,"The prompts are saved with the settings and not doubled when read");
        // 0.12.4 (from Handy): pasting options, hesitation sounds, silence, unloading and history limits
        Check(!defaults.AppendSpace&&!defaults.SubmitPlain&&defaults.RemoveFillers&&!defaults.MuteOutput&&defaults.HistoryDays==0&&defaults.HistoryMax==0&&defaults.Prompts.All(p=>!p.Submit),"0.12.4 defaults: no space, no Enter, hesitation sounds removed, loudspeakers not muted, the whole history kept");
        var keeps=new[]{-5,0,7,500}.Select(m=>{var o=new DictationOptions{KeepModelMinutes=m,HistoryDays=-3,HistoryMax=-1};o.Normalize();return (o.KeepModelMinutes,o.HistoryDays,o.HistoryMax);}).ToArray();
        Check(keeps[0].KeepModelMinutes==-1&&keeps[1].KeepModelMinutes==0&&keeps[2].KeepModelMinutes==7&&keeps[3].KeepModelMinutes==120&&keeps.All(k=>k.HistoryDays==0&&k.HistoryMax==0)&&DictationOptions.KeepChoices.Contains(0)&&DictationOptions.KeepChoices.Contains(-1),"The summary model can be unloaded right away (0) or kept until the program ends (-1)");
        // 0.12.5 (P5): the memory check before a model is loaded warns, never refuses
        const long G=1073741824L;
        try{
            MemoryCheck.ForTest=((ulong)(32*G),(ulong)(20*G));Check(MemoryCheck.Warning("Qwen",MemoryCheck.Need(6*G,8192))==null&&MemoryCheck.CardNote(MemoryCheck.Need(6*G))==null,"Enough memory: no warning and no note on the model card");
            MemoryCheck.ForTest=((ulong)(16*G),(ulong)(3*G));var tight=MemoryCheck.Warning("Qwen",MemoryCheck.Need(6*G,8192));Check(tight!=null&&tight.StartsWith("Memory is tight")&&tight.Contains("smaller model"),"Too little free memory: a warning that suggests closing programs or a smaller model");
            MemoryCheck.ForTest=((ulong)(8*G),(ulong)(6*G));var large=MemoryCheck.Warning("Qwen 35B",MemoryCheck.Need(18*G,8192));Check(large!=null&&large.Contains("this PC has 8.0 GB")&&MemoryCheck.CardNote(MemoryCheck.Need(18*G))!=null,"A model larger than this PC: a warning in the status line and a note on the model card");
            Check(MemoryCheck.Need(G)>G&&MemoryCheck.Need(G,4096)>MemoryCheck.Need(G),"The estimate adds the runtime and the context to the model file");
        }finally{MemoryCheck.ForTest=null;}
        Check(MemoryCheck.Read() is {Total:>0},"The memory of this PC can be read");
        var submitJson=System.Text.Json.JsonSerializer.Serialize(new DictationOptions{Prompts=[new(){Name="Teams",Text="Short.",Submit=true}]});var submitBack=System.Text.Json.JsonSerializer.Deserialize<DictationOptions>(submitJson)!;submitBack.Normalize();Check(submitBack.Prompts[0].Submit,"The Enter switch of a prompt is saved");
        foreach(var (said,clean) in new[]{("Äh, wir sollten morgen, äh, früher anfangen.","Wir sollten morgen früher anfangen."),("Gut. Ähm wir treffen uns um drei.","Gut. Wir treffen uns um drei."),("uh I think, um, we should go, uhm.","I think, um, we should go."),("Das ist also eh klar, hm.","Das ist also eh klar."),("Er kommt um zehn.","Er kommt um zehn."),("Ähm","")})
            Check(DictationFillers.Remove(said)==clean,$"Hesitation sounds are removed, real words stay: “{said}” → “{DictationFillers.Remove(said)}” (expected “{clean}”)");
        var silent=new float[16000];var voiced=new float[16000];voiced[8000]=.02f;Check(DictationSilence.Only(silent)&&!DictationSilence.Only(voiced)&&!DictationSilence.Only(new float[8000]),"Digital silence of a second or more is recognized; any real sound or a very short take is not");
        string pruneFolder=Path.Combine(Path.GetTempPath(),"tka-dictation-prune-"+Guid.NewGuid().ToString("N"));
        try{
            Directory.CreateDirectory(pruneFolder);var now=new DateTime(2026,12,2,12,0,0);
            foreach(int daysAgo in new[]{0,1,2,10,40}){string stem=now.AddDays(-daysAgo).ToString("yyyy-MM-dd_HH-mm-ss",System.Globalization.CultureInfo.InvariantCulture);foreach(string ext in new[]{".json",".txt",".mp3"})File.WriteAllText(Path.Combine(pruneFolder,stem+ext),"{}");}
            Check(DictationHistory.Prune(pruneFolder,0,0,now)==0&&Directory.GetFiles(pruneFolder).Length==15,"Without limits nothing is deleted");
            Check(DictationHistory.Prune(pruneFolder,30,0,now)==1&&Directory.GetFiles(pruneFolder,"*.json").Length==4&&Directory.GetFiles(pruneFolder,"*.mp3").Length==4,"Dictations older than the limit are deleted with their text and audio");
            Check(DictationHistory.Prune(pruneFolder,0,2,now)==2&&Directory.GetFiles(pruneFolder).Length==6&&File.Exists(Path.Combine(pruneFolder,now.ToString("yyyy-MM-dd_HH-mm-ss",System.Globalization.CultureInfo.InvariantCulture)+".json")),"Beyond the maximum the oldest go and the newest stay");
        }finally{try{Directory.Delete(pruneFolder,true);}catch(IOException){}}
        // the request to the summary model
        string user=DictationPromptText.User(new(){Name="Teams",Text="Kurze Teams-Nachricht."},"  hallo team morgen später  ","Hi zusammen, kurz zur Info.");
        Check(user.Contains("INSTRUCTION:\nKurze Teams-Nachricht.")&&user.Contains("MY OWN WRITING STYLE")&&user.EndsWith("DICTATION:\nhallo team morgen später")&&!DictationPromptText.User(new(){Name="a",Text="b"},"c","").Contains("STYLE"),"The prompt carries the instruction, the style examples (when there are any) and the dictation");
        Check(DictationPromptText.System.Contains("quoted data")&&DictationPromptText.System.Contains("do not invent"),"The dictation is treated as data and nothing is invented");
        Check(SummaryModel.CleanAnswer("<think>hm</think>\n\"Hallo Anna\"")=="Hallo Anna"&&SummaryModel.CleanAnswer("„Text“")=="Text"&&SummaryModel.CleanAnswer("<think>unfinished")=="","Thinking and quotes around the answer are removed");
        Check(SummaryModel.CleanAnswer("Hier ist die E-Mail:\n\nBetreff: Freitag\n\nHallo")=="Betreff: Freitag\n\nHallo"&&SummaryModel.CleanAnswer("Here is the message:\nHi all")=="Hi all"&&SummaryModel.CleanAnswer("Hier ist mein Plan: morgen")=="Hier ist mein Plan: morgen","An introduction line of the model is removed, a sentence of the text is kept");
        // history
        string folder=Path.Combine(Path.GetTempPath(),"tka-dictation-"+Guid.NewGuid().ToString("N"));
        try{
            var time=new DateTimeOffset(2026,11,29,10,15,30,TimeSpan.FromHours(1));
            var a=DictationHistory.Save(folder,new DictationRecord{Time=time,Seconds=3.2,Model="Parakeet",Text="Erstes Diktat"});var b=DictationHistory.Save(folder,new DictationRecord{Time=time,Seconds=1,Model="Parakeet",Text="Zweites"});
            Check(a.Path!=b.Path&&File.Exists(a.Path)&&File.Exists(Path.ChangeExtension(a.Path,".txt")),"Two dictations in the same second get their own files");
            b.PromptName="Mail";b.Result="Sehr geehrte …";b.Pasted=b.Result;DictationHistory.Write(b);
            var list=DictationHistory.Load(folder);Check(list.Count==2&&list.Any(r=>r.Result=="Sehr geehrte …"&&r.PromptName=="Mail"&&r.Shown==r.Result)&&list.Any(r=>r.Text=="Erstes Diktat"&&r.Result==null),"The history keeps text, prompt and result");
            Check(File.ReadAllText(Path.ChangeExtension(b.Path,".txt")).Contains("--- Mail ---\nSehr geehrte …"),"A readable text file sits next to each dictation");
            var samples=new float[16000];for(int i=0;i<samples.Length;i++)samples[i]=(float)Math.Sin(i*.1)*.2f;string? audio=DictationHistory.SaveAudio(a,samples);
            Check(audio!=null&&File.Exists(audio)&&new FileInfo(audio).Length>1000&&DictationHistory.AudioOf(a)==audio&&!File.Exists(Path.ChangeExtension(a.Path,".work.wav")),"The recording of a dictation is saved (MP3) without leftovers");
            File.WriteAllText(Path.Combine(folder,"broken.json"),"{");Check(DictationHistory.Load(folder).Count==2,"An unreadable history file is skipped");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        // a dictation during a recording: the recording takes silence from the microphone meanwhile; the computer audio goes on
        {var sunk=new List<Frame>();var e=new Engine(_=>{},_=>{}){AudioSink=sunk.Add};e.MuteMicrophone=true;e.Enqueue(new Frame(0,0,0,[.5f,.5f]));e.Enqueue(new Frame(1,0,0,[.5f]));e.MuteMicrophone=false;e.Enqueue(new Frame(0,1,0,[.5f]));e.DisposeAsync().AsTask().GetAwaiter().GetResult();
         Check(sunk.Count>=3&&sunk[0].Samples.Length==2&&sunk[0].Samples.All(x=>x==0)&&sunk[1].Samples[0]==.5f&&sunk[2].Samples[0]==.5f,"While a dictation records, the recording gets silence from the microphone (same length) and the computer audio unchanged");
         Check(new Engine(_=>{},_=>{}).ProbeRole=="recognition"&&new Engine(_=>{},_=>{}){ProbeRole="dictation",OwnsDiagnostics=false}.ProbeRole=="dictation","The dictation engine has its own process role next to the recording");}
        // sounds
        var tickWave=DictationSounds.TickWave;double peak=0;for(int i=44;i+1<tickWave.Length;i+=2)peak=Math.Max(peak,Math.Abs(BitConverter.ToInt16(tickWave,i))/32767.0);
        Check(tickWave.Length>44+44100*2*.06&&peak>.4&&peak<.95,$"The countdown tick is long and loud enough to notice ({(tickWave.Length-44)/88.2:0} ms, peak {peak:0.00})");
        var start=DictationSounds.StartWave;var stop=DictationSounds.StopWave;
        Check(start.Length>44&&stop.Length>start.Length/2&&System.Text.Encoding.ASCII.GetString(start,0,4)=="RIFF"&&BitConverter.ToInt32(start,24)==44100&&!start.SequenceEqual(stop),"Start and stop sounds are two different short WAV tones");
        Check(start.Length<44100*2*0.5&&stop.Length<44100*2*0.5,"The sounds are shorter than half a second");
        // speaker notice
        Check(SpeakerNotice.Prepend("")==""&&SpeakerNotice.Prepend("[10:00:00] Speaker 1\nHallo").StartsWith("Hinweis: Die Sprecherzuordnung")&&SpeakerNotice.Text.Contains("Note: The speaker attribution")&&SpeakerNotice.Text.Contains("nicht fehlerfrei erkannt"),"The speaker notice (German and English) stands above every text, an empty part stays empty");
        Check(FileTranscriber.Render("a.mp3","Parakeet",TimeSpan.FromSeconds(5),DateTimeOffset.Now,[(0,0,"Hallo")]).StartsWith(SpeakerNotice.Text+"\n\nSource: a.mp3"),"Transcribed files start with the speaker notice");
        Console.WriteLine("PASS: dictation shortcuts, settings, prompt text, history files and sounds; speaker notice above every transcript");VoiceSegments();
    }
    // --dictation-eval <wav>: a dictation with the real recognition model, the audio taken from a file instead of the microphone (fed in real
    // time, as the microphone would). Prints the text and how long it took from Stop to the text.
    internal static int Eval(string wav,int prompt=-1){
        int code=0;var app=new Application();var window=new Window{Width=1,Height=1,ShowInTaskbar=false,ShowActivated=false,Opacity=0};
        window.Loaded+=async(_,_)=>{
            var pasted=new List<string>();TextPaste.SendPasteKeys=()=>pasted.Add(AppClipboard.GetText());
            var settings=AppSettings.Load();settings.DataFolder=Path.Combine(Path.GetTempPath(),"tka-dictation-eval-"+Guid.NewGuid().ToString("N"));
            var controller=new DictationController(settings,()=>false,s=>Console.Error.WriteLine("status: "+s),window.Dispatcher){NoMicrophoneForTest=true};
            try{
                using var reader=new NAudio.Wave.AudioFileReader(wav);var resampled=new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(reader.WaveFormat.Channels>1?new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(reader):reader,16000);var all=new List<float>();var buffer=new float[16000];int n;while((n=resampled.Read(buffer.AsSpan()))>0)all.AddRange(buffer.Take(n));
                // TKA_EVAL_ROUNDS=2: a second dictation after the first takes the transcription model kept ready (0.12.6).
                int rounds=int.TryParse(Environment.GetEnvironmentVariable("TKA_EVAL_ROUNDS"),out int r)?Math.Clamp(r,1,5):1;
                for(int round=1;round<=rounds;round++){if(round>1){pasted.Clear();for(int i=0;i<200&&!controller.EngineKeptReady;i++)await Task.Delay(50);await Task.Delay(8000);}
                var watch=System.Diagnostics.Stopwatch.StartNew();controller.Begin(prompt>=0);
                for(int i=0;i<all.Count;i+=1600){controller.FeedForTest(all.Skip(i).Take(1600).ToArray());await Task.Delay(100);}
                double spoken=watch.Elapsed.TotalSeconds;var stop=System.Diagnostics.Stopwatch.StartNew();var ending=controller.End();if(prompt>=0){while(!(controller.Overlay?.MenuVisible??false)&&!ending.IsCompleted)await Task.Delay(20);Console.WriteLine($"menu after {stop.Elapsed.TotalSeconds:0.0} s: {controller.Overlay!.ShownText}");stop.Restart();controller.Overlay!.Choose(prompt);}await ending;
                Console.WriteLine($"audio {all.Count/16000.0:0.0} s · speaking {spoken:0.0} s · Stop to text {stop.Elapsed.TotalSeconds:0.0} s · pasted: {(pasted.Count>0?pasted[0]:"(nothing)")}");
                Console.WriteLine($"round {round} · start: {controller.StartSummary()} · loaded model reused {controller.Reused} times");
                if(pasted.Count!=1||pasted[0].Trim().Length<5)code=1;
                // 0.15.2.1: Parakeet and the models that work in chunks stay loaded, so every further dictation has to take the same engine.
                string model=settings.Recognition.SelectedModel;if((Models.IsParakeet(model)||Models.IsChunked(model))&&controller.Reused!=round-1){Console.WriteLine("FAIL: the loaded model was not reused");code=1;}}
            }catch(Exception ex){Console.Error.WriteLine(ex);code=1;}
            finally{await controller.DisposeAsync();try{Directory.Delete(settings.DataFolder,true);}catch{}window.Close();}
        };
        app.Run(window);return code;
    }
    // --ui-preview --dictation [--menu]: the dictation window while recording or with the prompt menu (design review only).
    internal static Window Preview(string theme,AppSettings settings,bool menu,bool countdown=false){
        var overlay=new DictationOverlay(theme){PreviewOnly=true};
        if(countdown){overlay.Recording("");overlay.Text("hallo team ich komme morgen etwas später zum meeting");overlay.State("");overlay.Result("Hallo Team, ich komme morgen etwas später zum Meeting. Bis gleich!");overlay.Countdown(2,"OUTLOOK · Neue E-Mail");}
        else if(menu)overlay.Menu("hallo team ich komme morgen etwas später zum meeting",settings.Dictation.Prompts,_=>{});
        else{overlay.Recording("Starting microphone …");overlay.PromptsButton.Visibility=Visibility.Visible;overlay.Text("hallo team ich komme morgen etwas später zum meeting");overlay.Live();overlay.Meter.Hold=true;overlay.Level([.35f,.7f,.85f,.6f,.75f,.45f,.25f]);}
        overlay.PreviewOnly=false;return overlay;
    }
    // --overlay-frame [keep]: shows the dictation window in front of a white window of this program and photographs that spot of the screen
    // (only the white window and the pill are in the picture). Counts pixels that are not white outside the pill: the Windows border at the
    // corners and the shadow around it. "keep" leaves the Windows frame on for comparison. Writes the picture next to the given path.
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect32 rect);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);[DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [StructLayout(LayoutKind.Sequential)] struct Rect32{public int Left,Top,Right,Bottom;}
    internal static int FrameCheck(string png,bool keep){
        int code=0;DictationOverlay.KeepWindowFrameForTest=keep;var app=new Application();
        var backdrop=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=System.Windows.Media.Brushes.White,ShowInTaskbar=false,ShowActivated=false,Topmost=true,WindowStartupLocation=WindowStartupLocation.Manual,Left=-10000,Top=-10000,Width=10,Height=10};
        backdrop.Loaded+=async(_,_)=>{
            DictationOverlay? overlay=null;
            try{
                // the middle of the screen: the bottom edge often holds windows that stay in front (call bars, notifications)
                overlay=new DictationOverlay("light"){FixedPosition=true};var area=SystemParameters.WorkArea;overlay.Left=area.Left+area.Width/2-220;overlay.Top=area.Top+area.Height/2-40;overlay.Recording("Starting microphone …");overlay.Text("mache dir mal einen Screenshot");overlay.Live();overlay.Level([.3f,.6f,.8f,.5f,.7f,.4f,.2f]);
                await Task.Delay(400);var handle=new WindowInteropHelper(overlay).Handle;GetWindowRect(handle,out var r);var scale=PresentationSource.FromVisual(overlay)!.CompositionTarget!.TransformFromDevice.M11;
                int pad=30;backdrop.Left=(r.Left-pad)*scale;backdrop.Top=(r.Top-pad)*scale;backdrop.Width=(r.Right-r.Left+2*pad)*scale;backdrop.Height=(r.Bottom-r.Top+2*pad)*scale;
                // A process started hidden ignores its first ShowWindow: show the white window explicitly and make sure it is there.
                var back=new WindowInteropHelper(backdrop).Handle;ShowWindow(back,4);ShowWindow(back,4);
                int m=20,w=r.Right-r.Left+2*m,h=r.Bottom-r.Top+2*m;System.Drawing.Bitmap? shot=null;
                // Something else may lie over that spot for a moment (a notification, a flyout): up to four tries, then the check is skipped, not failed.
                for(int attempt=0;attempt<4&&shot==null;attempt++){
                    backdrop.Topmost=false;backdrop.Topmost=true;overlay.Topmost=false;overlay.Topmost=true;await Task.Delay(attempt==0?700:1500);
                    if(!IsWindowVisible(back)||IsIconic(back)||!IsWindowVisible(handle))continue;
                    var candidate=new System.Drawing.Bitmap(w,h);using(var g=System.Drawing.Graphics.FromImage(candidate))g.CopyFromScreen(r.Left-m,r.Top-m,0,0,new System.Drawing.Size(w,h));
                    bool clean=true;for(int x=0;x<w&&clean;x++)for(int y=0;y<h;y++)if((x<3||y<3||x>=w-3||y>=h-3)&&!IsWhite(candidate.GetPixel(x,y))){clean=false;break;}
                    // the outer 3 pixels lie on the white window (beyond any shadow): if they are not white, something else is in the picture and it is not kept
                    if(clean)shot=candidate;else candidate.Dispose();
                }
                if(shot==null){Console.WriteLine("SKIP: the screen area of the dictation window was covered by something else in all four tries; nothing was photographed");return;}
                using(shot){
                    shot.Save(png,System.Drawing.Imaging.ImageFormat.Png);
                    int corner=0,outside=0;
                    foreach(var (cx,cy) in new[]{(m,m),(m+r.Right-r.Left-6,m),(m,m+r.Bottom-r.Top-6),(m+r.Right-r.Left-6,m+r.Bottom-r.Top-6)})for(int x=cx;x<cx+6;x++)for(int y=cy;y<cy+6;y++)if(!IsWhite(shot.GetPixel(x,y)))corner++;
                    for(int x=0;x<w;x++)for(int y=0;y<h;y++)if((x<m-1||y<m-1||x>=w-m+1||y>=h-m+1)&&!IsWhite(shot.GetPixel(x,y)))outside++;
                    Console.WriteLine($"window {r.Right-r.Left}x{r.Bottom-r.Top} px · frame {(keep?"kept":"switched off")} · non-white pixels in the four corners outside the pill: {corner} · around the window (shadow): {outside}");
                    if(!keep&&(corner>0||outside>0))code=1;
                }
            }catch(Exception ex){Console.Error.WriteLine(ex);code=1;}
            // every window closes, also after an error, so the process always ends
            finally{try{overlay?.Close();}catch{}backdrop.Close();app.Shutdown(code);}
        };
        app.Run(backdrop);return code;
    }
    static bool IsWhite(System.Drawing.Color c)=>c.R>=245&&c.G>=245&&c.B>=245;
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
    // --ui-test: the whole dictation in a real window, with the recognizer, the summary model and the Ctrl+V key presses replaced.
    // --ui-test: the whole dictation in a real window, with the recognizer, the summary model, the paste target and the Ctrl+V key presses replaced.
    internal static async Task CheckUi(MainWindow window){
        var settings=new AppSettings{DataFolder=Path.Combine(Path.GetTempPath(),"tka-dictation-ui-"+Guid.NewGuid().ToString("N"))};settings.Dictation.Enabled=false;
        bool recording=false,usable=true,slow=false;var statuses=new List<string>();var pasted=new List<string>();var savedKeys=TextPaste.SendPasteKeys;var active=new List<bool>();
        const string clipboardBefore="former clipboard text";AppClipboard.SetText(clipboardBefore);
        var fake=new IntPtr(0x7FFF0001);
        var controller=new DictationController(settings,()=>recording,statuses.Add,window.Dispatcher){NoMicrophoneForTest=true,TranscribeForTest=samples=>Task.FromResult(samples.Length>0?"hallo team ich komme morgen später":""),TargetForTest=()=>fake,UsableTargetForTest=h=>usable&&h==fake,CountdownStep=TimeSpan.FromMilliseconds(120)};
        controller.RewriteForTest=async(prompt,text,partial,token)=>{partial("Hallo Team,");await Task.Delay(slow?3000:30,token);partial("Hallo Team, ich komme morgen später.");await Task.Delay(30,token);return "Hallo Team, ich komme morgen später.";};
        controller.ActiveChanged+=active.Add;
        // the clipboard can be busy for a moment (another program reads it): a few tries before the test gives up
        // 0.12.3: an empty read (another program briefly owned the clipboard during a release run) is retried as well
        TextPaste.SendPasteKeys=()=>{string? read=null;for(int i=0;i<20&&string.IsNullOrEmpty(read);i++){try{read=AppClipboard.GetText();}catch(COMException){}if(string.IsNullOrEmpty(read))Thread.Sleep(50);}pasted.Add(read??"?");};
        string? Clip(){try{return AppClipboard.ContainsText()?AppClipboard.GetText():null;}catch(COMException){return null;}}
        int Saved()=>DictationHistory.Load(DictationHistory.Folder(settings)).Count;
        async Task Until(Func<bool> ok,string message){for(int i=0;i<150&&!ok();i++)await Task.Delay(20);Check(ok(),message);}
        try{
            // 0.12.8.4 (user request 2026-12-04, no felt delay): the window is shown once off-screen ahead and stays hidden; audio of a microphone kept
            // open is discarded outside a dictation; a capture hands over its waiting audio without closing; a prepared device that does not fit is not taken.
            {var warm=new DictationOverlay("light");warm.WarmUp();Check(warm.WarmUps==1&&!warm.IsVisible&&new WindowInteropHelper(warm).Handle!=IntPtr.Zero,"0.12.8.4: the dictation window is shown once off-screen ahead and hidden again");warm.Close();
             controller.HeardForTest(new float[3200]);Check(controller.HeardSamples==0,"0.12.8.4: audio outside a dictation is discarded at once");
             var probe=new Capture(7,false,_=>{},_=>{},"no-such-device");probe.Start();var flushed=probe.Flush();await Task.WhenAny(flushed,Task.Delay(3000));Check(flushed.IsCompletedSuccessfully,"0.12.8.4: a capture hands over its waiting audio without closing (Flush)");await Task.Run(probe.Dispose);
             Check(!MicrophonePrep.Take("no-such-device",out _,out _,out _),"0.12.8.4: a prepared microphone is only taken for the device it was prepared for");}
            // 0.12.8.7 (user report 2026-12-04, "capture queue overflow" at the start of a dictation): the audio queue is emptied by a thread of its
            // own, so a busy thread pool does not hold it up, and it holds 30 s of 10 ms packets; passing capture notes stay out of the dictation window.
            {var probe=new Capture(8,false,_=>{},_=>{},"no-such-device");probe.Start();using var release=new ManualResetEventSlim();
             var blockers=Enumerable.Range(0,Environment.ProcessorCount*4).Select(_=>Task.Run(()=>release.Wait(4000))).ToList();
             var flushed=probe.Flush();var clock=System.Diagnostics.Stopwatch.StartNew();while(!flushed.IsCompleted&&clock.ElapsedMilliseconds<1500)Thread.Sleep(5);bool unaffected=flushed.IsCompleted;
             release.Set();await Task.WhenAll(blockers);await Task.Run(probe.Dispose);
             Check(unaffected,$"0.12.8.7: the capture queue is emptied while the thread pool is busy ({clock.ElapsedMilliseconds} ms)");
             Check(Capture.QueuePackets*10>=30000,"0.12.8.7: the capture queue holds 30 s of 10 ms packets");
             Check(!DictationController.ShowsInWindow("Source 0: capture queue overflow; an audio gap will be marked.")&&!DictationController.ShowsInWindow("Source 0: audio device reconnected.")&&DictationController.ShowsInWindow("Source 0: audio device unavailable; retrying automatically (0x88890004)."),"0.12.8.7: passing capture notes go to the status line, not into the dictation window");}
            // 0.12.9.11 (user report 2026-12-07, no live transcription, "capture queue overflow" at once): a packet that was queued never marks a
            // gap, a failed attempt marks exactly one gap and one notice, the next queued packet ends it.
            {bool dropped=false;int notices=0,gaps=0;
             foreach(bool queued in new[]{true,true,true,false,false,true,true}){bool marked=dropped;if(queued&&marked)gaps++;dropped=Capture.AfterQueue(queued,dropped,out bool overflow);if(overflow)notices++;}
             Check(notices==1&&gaps==1&&!dropped,$"0.12.9.11: only a failed queue attempt marks an audio gap ({notices} notices, {gaps} gaps)");
             Check(!Capture.AfterQueue(true,false,out bool none)&&!none,"0.12.9.11: a queued packet after the first audio is not counted as dropped");}
            // 0.12.9.17, taken over from Handy: a rejected 500 ms buffer opens the device with its default buffer (#2613); a result of only punctuation is not pasted (#2434).
            Check(Capture.RetryWithDefaultBuffer(unchecked((int)0x88890016))&&Capture.RetryWithDefaultBuffer(unchecked((int)0x80070057))&&!Capture.RetryWithDefaultBuffer(unchecked((int)0x88890004)),"0.12.9.17: only buffer-size errors retry with the default buffer, a missing device does not");
            Check(!DictationSilence.HasWords(".")&&!DictationSilence.HasWords(" … ")&&!DictationSilence.HasWords("")&&DictationSilence.HasWords("Ja.")&&DictationSilence.HasWords("42"),"0.12.9.17: a dictation of only punctuation counts as nothing recognized");
            // 0.15.2.1: the glossary corrects the recognized text of a dictation (Parakeet takes no hints while it recognizes)
            {var former=settings.GlossaryTerms;settings.GlossaryTerms=["PLORIS"];var said=controller.TranscribeForTest;controller.TranscribeForTest=_=>Task.FromResult("Das Pluris läuft");controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();
             Check(pasted.Count==1&&pasted[0]=="Das PLORIS läuft","0.15.2.1: a misheard glossary term is written correctly: "+string.Join("|",pasted));pasted.Clear();bool used=settings.UseGlossary;settings.UseGlossary=false;try{controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();Check(pasted.Count==1&&pasted[0]=="Das Pluris läuft"&&settings.GlossaryTerms.Length==1,"0.15.3.3: with the glossary switched off the text stays as recognized and the terms stay saved: "+string.Join("|",pasted));}finally{settings.UseGlossary=used;}controller.TranscribeForTest=said;settings.GlossaryTerms=former;pasted.Clear();active.Clear();
             await Task.Delay(600);AppClipboard.SetText(clipboardBefore);foreach(string old in Directory.GetFiles(DictationHistory.Folder(settings)))try{File.Delete(old);}catch(IOException){}}
            // 1: dictate and paste (no countdown without a prompt)
            controller.Begin(false);var overlay=controller.Overlay!;Check(controller.Active&&overlay.IsVisible&&!overlay.IsActive&&overlay.ShownText=="Starting microphone …"&&overlay.ShownState==""&&!overlay.RecordingDotShown&&overlay.CancelButton.IsVisible,"0.12.9.20: the dictation window appears at once, says only that the microphone starts (no “Listening …” yet) and offers ✕");
            await Task.Delay(80);var startTimes=controller.StartTimes;Check(startTimes.WindowMs>=0&&startTimes.WindowMs<1000&&startTimes.MicrophoneMs>=0&&!controller.EngineKeptReady&&controller.StartSummary().StartsWith("window "),$"0.12.6: the start is measured (window, microphone) and the start sound waits for the microphone · {controller.StartSummary()}");
            Check(active.SequenceEqual([true]),"Starting a dictation is reported (the program icon turns orange)");
            var handle=new WindowInteropHelper(overlay).Handle;Check((GetWindowLong(handle,-20)&0x08000000)!=0,"The dictation window never takes the focus from the program the text goes to");
            var pill=(Border)overlay.Content;Check(pill.Effect==null&&pill.Margin==new Thickness(0),"No drop shadow: nothing rectangular around the pill");
            var screen=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;var dpi=PresentationSource.FromVisual(overlay)!.CompositionTarget!.TransformToDevice.M11;
            Check(overlay.Top*dpi>screen.Top+screen.Height/2&&Math.Abs((overlay.Left+overlay.ActualWidth/2)*dpi-(screen.Left+screen.Width/2))<4*dpi,"The dictation window sits at the bottom centre of the screen");
            // 0.12.7.3: a red dot instead of the word "Recording"; the visualizer of the main window (seven frequency bands) instead of scrolling bars
            Check(overlay.RecordingDotShown&&overlay.ShownState==""&&overlay.ShownText==DictationOverlay.ListeningText,"0.12.9.20: once the microphone records, the dot and “Listening …” are shown and no other word: "+overlay.ShownState+" / "+overlay.ShownText);
            // 0.12.8.3: the dot is the second contrast colour of the scheme (amber in Petrol/Amber, blue in Orange/Blue), no red of its own
            {var fill=((System.Windows.Media.SolidColorBrush)overlay.RecordingDotFill).Color;var p=AppTheme.Palette(AppTheme.Scheme,AppTheme.Mode(overlay)=="dark");var expected=p["attention"]; // 0.12.9.17: orange in A, amber in B
             Check(fill==expected&&fill!=p["error"],$"0.12.8.3: the recording dot uses the scheme's second contrast colour ({fill}, expected {expected})");}
            // 0.12.9.17 (user request 2026-12-08): ✕, ✎ and ⏎ are equal circles side by side with a gap, without a ring, with 18 px line icons.
            {overlay.PromptsButton.Visibility=Visibility.Visible;overlay.UpdateLayout();var round=new[]{overlay.CancelButton,overlay.PromptsButton,overlay.FinishButton};
             double X(FrameworkElement e)=>e.TranslatePoint(new Point(0,0),overlay).X;
             bool sameSize=round.All(b=>b.ActualWidth==DictationOverlay.ButtonSize&&b.ActualHeight==DictationOverlay.ButtonSize);
             double gap=Spacing.Compact?Spacing.Map(DictationOverlay.ButtonGap):DictationOverlay.ButtonGap;bool gaps=X(round[1])-(X(round[0])+round[0].ActualWidth)>=gap-.5&&X(round[2])-(X(round[1])+round[1].ActualWidth)>=gap-.5; // a new copy starts compact
             bool plain=round.All(b=>{b.ApplyTemplate();return b.Template.FindName("Circle",b) is Border c&&c.BorderThickness==new Thickness(0)&&b.Content is Viewbox{Width:DictationOverlay.ButtonIcon};});
             Check(sameSize&&gaps&&plain,"0.12.9.17: the three dictation buttons are equal circles with a gap, no ring, 18 px icons");overlay.PromptsButton.Visibility=Visibility.Collapsed;}
            // 0.12.9.17 (user report 2026-12-08, half window with old text): the window is measured and placed before it becomes visible.
            {overlay.Hide();overlay.Text("old text of the last time");overlay.Reset(false);overlay.Recording("Starting microphone …");
             Check(overlay.Opacity==0&&overlay.IsVisible&&overlay.Revealing&&overlay.ShownFirstAt.X+overlay.ActualWidth<SystemParameters.VirtualScreenLeft&&overlay.Left+overlay.ActualWidth<SystemParameters.VirtualScreenLeft&&overlay.ShownText=="Starting microphone …",$"0.12.9.20: a dictation window shown again appears first off-screen and invisible (its last picture never flashes on screen), without the text of the last time (opacity {overlay.Opacity}, visible {overlay.IsVisible}, revealing {overlay.Revealing}, first {overlay.ShownFirstAt}, left {overlay.Left}, text {overlay.ShownText})");
             for(int i=0;i<50&&overlay.Opacity<1;i++)await Task.Delay(20);Check(overlay.Opacity==1&&!overlay.Revealing&&Math.Abs((overlay.Left+overlay.ActualWidth/2)*dpi-(screen.Left+screen.Width/2))<4*dpi,"0.12.9.20: after its first frame the dictation window moves to the bottom centre and becomes visible");
             overlay.Text("");Check(overlay.ShownText=="Starting microphone …","0.12.9.20: an empty text while the microphone starts keeps the start label");overlay.Live();Check(overlay.ShownText==DictationOverlay.ListeningText&&!overlay.Starting,"0.12.9.20: “Listening …” follows when the microphone records");}
            // 0.12.9.20 (measured 2026-12-08: window 1.1–2.3 s after the shortcut): the audio output for the sounds is opened off the UI thread.
            {bool muted=DictationSounds.Muted;DictationSounds.Muted=false;int ui=Environment.CurrentManagedThreadId;var t0=System.Diagnostics.Stopwatch.GetTimestamp();DictationSounds.Wake();double wakeMs=System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
             await Until(()=>DictationSounds.OpenedOnThread!=0,"The keep-alive stream is opened");DictationSounds.Sleep(0);await Until(()=>!DictationSounds.Awake,"The keep-alive stream is released");DictationSounds.Muted=muted;
             Check(DictationSounds.OpenedOnThread!=ui&&wakeMs<50,$"0.12.9.20: keeping the output awake does not hold up the dictation window (opened on a worker thread, call {wakeMs:0.0} ms)");}
            // 0.15.2.1 (user request 2026-12-23): the same size in every state, no border around the pill
            {var sizes=new List<string>();void Size(string name){overlay.UpdateLayout();sizes.Add($"{name} {pill.ActualWidth:0.#}x{pill.ActualHeight:0.#}");}
             overlay.Reset(false);overlay.Recording("Starting microphone …");Size("start");overlay.Live();Size("listening");overlay.PromptsButton.Visibility=Visibility.Visible;overlay.Text(string.Join(" ",Enumerable.Repeat("wir sprechen gleich noch über das Thema",9))+" Ende");Size("text");
             await Until(()=>overlay.Words.Settled,"The words come to rest");Check(overlay.ShownText.EndsWith(" Ende")&&overlay.Words.IsVisible&&overlay.Words.ActualWidth>150&&overlay.Words.Shown.EndsWith(" Ende")&&overlay.Words.LastWordInside,"0.15.2.1: a long text shows its newest words completely: "+overlay.Words.Shown);
             // 0.15.2.2: only new and changed words fade in, the others stay as they are
             if(LevelMeter.Animated){overlay.Text("wir sprechen gleich");await Until(()=>overlay.Words.Settled,"The words come to rest");overlay.Text("wir sprechen gleich darüber und");Check(overlay.Words.Fresh==2,$"Two new words fade in, the three before stay ({overlay.Words.Fresh})");await Until(()=>overlay.Words.Settled,"The words come to rest");overlay.Text("wir sprechen gleich darüber noch");Check(overlay.Words.Fresh==1,$"A corrected word fades in alone ({overlay.Words.Fresh})");}
             overlay.Working("Transcribing …");Size("transcribing in the line");Check(overlay.ShownState=="Transcribing …"&&overlay.Words.Shown=="Transcribing …"&&overlay.Meter.Calm&&!overlay.RecordingDotShown,"0.15.2.2: after Stop the state stands in the line, the voice line runs evenly and the dot is pale");
             await Until(()=>Math.Abs(overlay.Meter.Amplitude-LevelMeter.CalmLevel)<.03,"The even line reaches its height");overlay.Working("Pasted",false);Size("pasted in the line");await Until(()=>!overlay.Meter.Running&&overlay.Meter.Amplitude==0,"When the text is pasted the line comes to rest and nothing is drawn any more");overlay.Live();
             overlay.State("Transcribing …");Size("transcribing");overlay.State("Pasted");Size("pasted");overlay.State(DictationSilence.Notice);Size("silence while recording");
             foreach(string message in new[]{"No speech recognized","Dictation cancelled · nothing was pasted",DictationSilence.Notice,"Dictation is not available right now · a recording is being finished or files are transcribed"}){overlay.Message(message);Size("message");Check(Find(overlay,"DictationText") is {} note&&!Trimmed(note),"0.15.2.1: a notice is readable in full: "+message);}
             Check(sizes.All(s=>s.EndsWith($" {DictationOverlay.PillWidth:0.#}x{DictationOverlay.PillHeight:0.#}"))&&pill.BorderThickness==new Thickness(0),"0.15.2.1: the dictation window has one size in every state and no border: "+string.Join(", ",sizes));
             overlay.Menu("hallo team",settings.Dictation.Prompts,_=>{});overlay.UpdateLayout();double edge=overlay.MenuButtons.Max(b=>b.TranslatePoint(new Point(b.ActualWidth,0),pill).X),limit=DictationOverlay.PillWidth-(Spacing.Compact?Spacing.Map(DictationOverlay.PillRight):DictationOverlay.PillRight);double entries=overlay.MenuButtons.Sum(b=>b.ActualHeight);Check(pill.ActualWidth==DictationOverlay.PillWidth&&overlay.MenuButtons.Count==settings.Dictation.Prompts.Count+1&&pill.ActualHeight>entries+DictationOverlay.PillHeight/2&&edge<=limit+.5,$"0.15.2.1: the prompt menu keeps the width and its entries fit ({pill.ActualWidth:0.#}×{pill.ActualHeight:0.#}, {overlay.MenuButtons.Count} entries {entries:0.#} high, right edge {edge:0.#} of {limit:0.#})");
             overlay.Reset(false);overlay.Recording("Starting microphone …");overlay.Live();for(int i=0;i<50&&overlay.Opacity<1;i++)await Task.Delay(20);}
            Check(overlay.Meter.GetType()==typeof(LevelMeter)&&window.SourceMeters.Count==2&&window.SourceMeters.All(m=>m.GetType()==typeof(LevelMeter)&&m.ActualWidth==overlay.Meter.ActualWidth),"The dictation window uses the same visualizer as microphone and computer audio in the main window");
            float[] bands=[.2f,.9f,.5f,.1f,.7f,.3f,.6f];double quiet=overlay.Meter.Amplitude;for(int i=0;i<8;i++){overlay.Level(bands);await Task.Delay(50);}double loud=overlay.Meter.Amplitude;Check(loud>quiet+.3,$"0.15.2.2: the voice line rises with the level ({quiet:0.00} to {loud:0.00})");
             {var heights=Enumerable.Range(0,LevelMeter.Bands).Select(LevelMeter.Bell).ToArray();Check(heights[3]>.99&&heights[0]<.3&&heights[6]<.3&&Enumerable.Range(0,3).All(i=>heights[i]<heights[i+1]&&heights[6-i]<heights[5-i]),"0.15.3.0: the bars form a bell, only the middle one can reach the full height");}
             // 0.15.2.3 (user report 2026-12-23: the line reacts sluggishly): loudness of synthetic speech every 20 ms; before, the line stayed between 0.26 and 0.47
             {int[] speech=[46,26,0,18,29,38,50,37,27,11,38,45,45,36,16,10,15,20,26,25,24,41,52,56,52,53,49,49,40,18,21,35,51,54,52,52,50,48,29,24,28,51,53,39,28,13,41,47,41,30,22,25,18,11,26,44,47,52,47,46];
             var line=new LevelMeter();double low=1,high=0,bar=0;foreach(int value in speech){line.Set(Enumerable.Repeat(value/100f,LevelMeter.Bands).ToArray());line.Advance(.01);line.Advance(.01);low=Math.Min(low,line.Amplitude);high=Math.Max(high,line.Amplitude);bar=Math.Max(bar,line.Bar(3));}
             Check(high>.75&&high-low>.55&&bar>.7,$"0.15.2.3: line and bars follow every syllable over most of the height ({low:0.00} to {high:0.00}, bar {bar:0.00})");
             line=new LevelMeter();for(int i=0;i<100;i++){line.Set(Enumerable.Repeat(.08f,LevelMeter.Bands).ToArray());line.Advance(.02);}double room=line.Amplitude;line.Set(Enumerable.Repeat(.5f,LevelMeter.Bands).ToArray());for(int i=0;i<5;i++)line.Advance(.02);double soon=line.Amplitude;line.Set(new float[LevelMeter.Bands]);for(int i=0;i<15;i++)line.Advance(.02);
             Check(room<.05&&soon>.7&&line.Amplitude<.1,$"0.15.2.3: flat with the noise of a quiet room, up within 0.1 s, down within 0.3 s ({room:0.00}, {soon:0.00}, {line.Amplitude:0.00})");}
             {double Middle(FrameworkElement part){return part.TranslatePoint(new Point(0,part.ActualHeight/2),overlay).Y;}double dot=Middle(overlay.RecordingDot),voice=Middle(overlay.Meter);
Check(Math.Abs(dot-voice)<.1,$"0.15.2.3: the voice line lies exactly at the height of the recording dot ({dot:0.00}, {voice:0.00})");}
            await Task.Delay(1500);Check(overlay.Meter.Amplitude<loud*.5,$"Without new levels the line sinks ({overlay.Meter.Amplitude:0.00})");
             {await Until(()=>!overlay.Meter.Running,"The line rests in silence");double place=overlay.GlowPlace,light=overlay.GlowOpacity;await Task.Delay(600);double on=overlay.GlowPlace,after=overlay.GlowOpacity;
             Check(light>=DictationOverlay.GlowStrength*.79&&light<=DictationOverlay.GlowStrength+.0001&&after>=DictationOverlay.GlowStrength*.79&&after<=DictationOverlay.GlowStrength+.0001&&(!LevelMeter.Animated||on!=place),$"0.15.3.0: the light travels on in silence, 8 to 10 % strong ({place:0} to {on:0}, {light:0.000}, {after:0.000})");}
            overlay.State("Loading model …");Check(!overlay.RecordingDotShown&&overlay.ShownState=="Loading model …","Other states are still words, without the dot");overlay.Live();
            Check(!overlay.ScreenChanged(),"The dictation window knows the screen it was placed on, so it moves only when the pointer goes to another screen");
            controller.FeedForTest(new float[16000]);await controller.End();await controller.Finished;
            Check(pasted.Count==1&&pasted[0]=="hallo team ich komme morgen später"&&!controller.Active&&active.SequenceEqual([true,false]),$"Stopping transcribes and pastes the text; the end is reported (pasted: [{string.Join(" | ",pasted)}], active now: {controller.Active}, reported: [{string.Join(",",active)}], window: \"{overlay.ShownText}\" / \"{overlay.ShownState}\", status: {string.Join(" | ",statuses.TakeLast(3))})");
            var record=controller.LastRecord!;Check(record.Text=="hallo team ich komme morgen später"&&record.Pasted==record.Text&&File.Exists(record.Path),"The dictation is saved in the history");
            await Task.Delay(700);Check(Clip()==clipboardBefore,"The clipboard gets its former text back");
            // 2: prompt, countdown with ticks, then pasted into the window in front
            controller.Begin(true);controller.FeedForTest(new float[16000]);var ending=controller.End();
            await Until(()=>overlay.MenuVisible,"The prompt menu appears");
            Check(overlay.MenuButtons.Count==settings.Dictation.Prompts.Count+1&&overlay.ShownState=="Choose a prompt","After the prompt shortcut the menu of prompts appears in the dictation window (six prompts and “without prompt”)");
            overlay.MenuButtons[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Until(()=>overlay.ShownCountdown.StartsWith("Pastes in"),"A countdown appears before the result is pasted");
            int ticks=controller.TicksPlayed;Check(overlay.ShownCountdownNumber=="3"&&pasted.Count==1&&overlay.ShownCountdown.Contains(" s → ")&&overlay.ShownTarget.Contains("Enter pastes now"),"The countdown says where the text goes and how to paste at once or cancel; nothing is pasted yet");
            await ending;Check(controller.TicksPlayed-ticks==2,"The countdown counts 3, 2, 1 with one tick each");Check(pasted.Count==2&&pasted[1]=="Hallo Team, ich komme morgen später."&&overlay.ShownResult=="Hallo Team, ich komme morgen später.","After the countdown the result is pasted");
            var second=controller.LastRecord!;Check(second.PromptName==settings.Dictation.Prompts[1].Name&&second.Result==pasted[1]&&Saved()==2,"The history keeps the prompt and its result");
            Check(controller.LastProgress.Count>=2&&controller.LastProgress.All(p=>p>0&&p<=.95)&&controller.LastProgress[^1]>=controller.LastProgress[0],"0.12.3: while the summary model writes, a progress bar shows how far it is ("+string.Join(" → ",controller.LastProgress.Select(p=>p.ToString("P0")))+")");
            // 2b (0.12.3): a plain dictation offers ✎, which stops and opens the prompt menu instead of pasting
            controller.Begin(false);Check(overlay.PromptsButton.IsVisible&&overlay.FinishButton.IsVisible&&overlay.CancelButton.IsVisible,"A plain dictation shows three buttons: ✕, ✎ (prompts) and ⏎");
            controller.FeedForTest(new float[16000]);overlay.PromptsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Until(()=>overlay.MenuVisible,"✎ opens the prompt menu");Check(overlay.MenuVisible&&!overlay.PromptsButton.IsVisible&&pasted.Count==2,"✎ stops the recording and shows the prompts; nothing is pasted yet");
            overlay.Choose(-3);await controller.Finished;await Task.Delay(50);
            controller.Begin(true);Check(!overlay.PromptsButton.IsVisible,"The prompt shortcut does not need ✎ (the menu follows anyway)");controller.Cancel();await controller.Finished;await Task.Delay(50);
            var meter=new RewriteProgress(100,1);Check(meter.Update("").Share==0&&meter.Update(new string('x',50)).Share==.5&&meter.Update(new string('x',300)).Share==.95&&RewriteProgress.LengthFactor(settings.Dictation.Prompts[3])<1&&RewriteProgress.Left(12.2)==" about 13 s left"&&RewriteProgress.Left(1)=="","The progress follows the expected length of the answer and never reaches 100 % before it is complete");
            // 3: Enter (or the shortcut) during the countdown pastes at once
            settings.Dictation.CountdownSeconds=5;controller.CountdownStep=TimeSpan.FromSeconds(1);var watch=System.Diagnostics.Stopwatch.StartNew();
            controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(0);
            await Until(()=>overlay.ShownCountdown.StartsWith("Pastes in"),"Countdown");controller.Pressed(false,Key.None);await ending;
            Check(pasted.Count==3&&watch.Elapsed<TimeSpan.FromSeconds(4),"Enter or the shortcut during the countdown pastes at once");settings.Dictation.CountdownSeconds=3;controller.CountdownStep=TimeSpan.FromMilliseconds(120);
            // 4: ✕ during the countdown: nothing pasted, the result stays in the clipboard and in the history
            controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(0);
            await Until(()=>overlay.ShownCountdown.StartsWith("Pastes in"),"Countdown");overlay.CancelButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await ending;
            Check(pasted.Count==3&&Clip()=="Hallo Team, ich komme morgen später."&&overlay.ShownText.Contains("clipboard")&&Saved()==4,"✕ during the countdown pastes nothing; the result is in the clipboard and the history");
            // 5: no usable window in front when the countdown ends (desktop, taskbar, this app): nothing pasted, the text is in the clipboard
            usable=false;controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(0);await ending;
            Check(pasted.Count==3&&overlay.ShownText.Contains("No window to paste into")&&Clip()=="Hallo Team, ich komme morgen später.","Without a window to paste into nothing disappears: the text is in the clipboard");usable=true;
            Check(!TargetWindow.Usable(IntPtr.Zero)&&!TargetWindow.Usable(handle)&&TargetWindow.Describe(IntPtr.Zero).StartsWith("no window"),"The desktop, no window and the program's own windows are not paste targets");
            // 6: ✕ while recording, in the menu and while the prompt runs: nothing pasted, nothing saved
            int before=Saved();
            controller.Begin(false);controller.FeedForTest(new float[16000]);overlay.CancelButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await controller.Finished;
            Check(!controller.Active&&pasted.Count==3&&Saved()==before&&overlay.ShownText.Contains("cancelled"),"✕ while recording cancels: nothing pasted or saved");
            controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");controller.Cancel();await ending;
            Check(pasted.Count==3&&Saved()==before&&!controller.Active,"Esc in the prompt menu cancels: nothing pasted or saved");
            slow=true;controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(0);await Task.Delay(150);controller.Cancel();await ending;slow=false;
            Check(pasted.Count==3&&Saved()==before&&overlay.ShownText.Contains("cancelled"),"✕ while the prompt runs cancels it: nothing pasted or saved");
            // ⏎ finishes: while recording it stops and pastes; in the prompt menu it pastes the text without a prompt (2026-12-02)
            int before7=pasted.Count;controller.Begin(false);controller.FeedForTest(new float[16000]);Check(overlay.FinishButton.IsVisible&&overlay.CancelButton.IsVisible,"The dictation window offers ⏎ (finish) next to ✕ (cancel)");
            overlay.FinishButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Until(()=>!controller.Active,"Finish ends the dictation");Check(pasted.Count==before7+1&&pasted[^1]=="hallo team ich komme morgen später",$"⏎ ends the recording and pastes the text ({pasted.Count-before7} pasted: {string.Join(" | ",pasted.Skip(before7))})");
            controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");controller.Finish();await ending;Check(pasted.Count==before7+2&&pasted[^1]=="hallo team ich komme morgen später",$"⏎ in the prompt menu pastes the text without a prompt ({pasted.Count-before7} pasted: {string.Join(" | ",pasted.Skip(before7))})");
            // correction of spelling and misheard words, with the glossary (option, default off)
            Check(!new DictationOptions().CorrectText,"Correcting the dictation is off by default");
            settings.Dictation.CorrectText=true;string? correctedFrom=null;controller.CorrectForTest=(t,_)=>{correctedFrom=t;return Task.FromResult("Hallo Team, ich komme morgen später.");};
            controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();
            Check(correctedFrom=="hallo team ich komme morgen später"&&pasted[^1]=="Hallo Team, ich komme morgen später."&&controller.LastRecord!.Corrected==pasted[^1]&&controller.LastRecord.Text=="hallo team ich komme morgen später"&&controller.LastRecord.Shown==pasted[^1],"With the option on, the corrected text is pasted and the history keeps both");
            controller.CorrectForTest=(_,_)=>throw new IOException("model missing");controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();Check(pasted[^1]=="hallo team ich komme morgen später","A failed correction pastes the recognized text");
            settings.Dictation.CorrectText=false;controller.CorrectForTest=null;
            string withCorrection=DictationPromptText.User(new(){Name="Mail",Text="Write a mail."},"wir treffen uns mit at last","",true,["Atlas"]);
            Check(withCorrection.Contains("silently correct spelling")&&withCorrection.Contains("GLOSSARY")&&withCorrection.Contains("Atlas")&&!DictationPromptText.User(new(){Name="Mail",Text="Write a mail."},"x","").Contains("GLOSSARY")&&DictationPromptText.Correct("x",["Atlas"]).StartsWith("GLOSSARY")&&DictationPromptText.CorrectSystem.Contains("Do not rephrase"),"With a prompt the correction and the glossary go into the same request; the correction alone never rewords");
            // 0.12.4: Enter after pasting, a space after the text, muted loudspeakers, the silence notice
            int enters=0;var savedSubmit=TextPaste.SendSubmitKeys;TextPaste.SendSubmitKeys=()=>enters++;var mutes=new List<bool>();OutputMute.ForTest=mutes.Add;
            try{
                settings.Dictation.AppendSpace=true;controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();
                Check(pasted[^1]=="hallo team ich komme morgen später "&&controller.LastRecord!.Pasted=="hallo team ich komme morgen später"&&enters==0,"With the option on a space follows the pasted text (the history keeps the text without it)");
                settings.Dictation.SubmitPlain=true;controller.Begin(false);controller.FeedForTest(new float[16000]);await controller.End();
                Check(pasted[^1]=="hallo team ich komme morgen später"&&enters==1,"Enter after a plain dictation is pressed once, and no space is added before sending");
                settings.Dictation.SubmitPlain=false;settings.Dictation.AppendSpace=false;settings.Dictation.Prompts[1].Submit=true;
                controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(1);await ending;
                Check(pasted[^1]=="Hallo Team, ich komme morgen später."&&enters==2,"A prompt with its Enter switch sends the result after pasting");
                settings.Dictation.Prompts[1].Submit=false;controller.Begin(true);controller.FeedForTest(new float[16000]);ending=controller.End();await Until(()=>overlay.MenuVisible,"Menu");overlay.Choose(1);await ending;Check(enters==2,"Without the switch no Enter follows");
                settings.Dictation.MuteOutput=true;controller.Begin(false);await Until(()=>mutes.Count==1,"The loudspeakers are muted while dictating");controller.Cancel();await controller.Finished;
                Check(mutes.SequenceEqual([true,false])&&!OutputMute.Active,"The loudspeakers are muted after the start sound and restored when the dictation ends");
                controller.MeetingRunning=()=>true;controller.Begin(false);await Task.Delay(400);controller.Cancel();await controller.Finished;controller.MeetingRunning=null;
                Check(mutes.Count==2,"During a meeting recording the loudspeakers are never muted (their sound is being recorded)");settings.Dictation.MuteOutput=false;
                var transcribe=controller.TranscribeForTest;controller.TranscribeForTest=_=>Task.FromResult("");int beforeSilence=pasted.Count;
                controller.Begin(false);controller.FeedForTest(new float[32000]);await controller.End();controller.TranscribeForTest=transcribe;
                Check(pasted.Count==beforeSilence&&overlay.ShownText==DictationSilence.Notice,"A microphone that delivers only silence is named as the reason, instead of “No speech recognized”");
                // 0.12.9.15 (user report 2026-12-07): a noise-suppressing microphone is silent for over two seconds before the first word; no notice
                // then, and a notice that was shown gives way to the recording as soon as sound comes.
                bool savedStart=settings.Dictation.StartSound,savedStop=settings.Dictation.StopSound;settings.Dictation.StartSound=true;
                controller.Begin(false);controller.HeardForTest(new float[40000]);await Task.Delay(150);
                Check(overlay.ShownState!=DictationSilence.Notice,"0.12.9.15: 2.5 s of silence before the first word raise no microphone notice");
                controller.HeardForTest(new float[DictationSilence.NoticeAfter]);await Until(()=>overlay.ShownState==DictationSilence.Notice,"Silence notice after a long silent stretch");
                var spoken=new float[3200];spoken[100]=.05f;controller.HeardForTest(spoken);await Until(()=>overlay.ShownState!=DictationSilence.Notice,"0.12.9.15: the silence notice disappears at the first sound");
                Check(DictationSounds.Awake,"0.12.9.15: while a dictation with sounds runs, the audio output is kept awake (wireless headsets swallow short sounds otherwise)");
                controller.Cancel();await controller.Finished;Check(DictationSounds.Awake,"0.12.9.15: the output stays awake a moment after the stop sound");
                await Until(()=>!DictationSounds.Awake,"0.12.9.15: the output is released after the dictation");
                settings.Dictation.StartSound=settings.Dictation.StopSound=false;controller.Begin(false);Check(!DictationSounds.Awake,"0.12.9.15: without sounds the output is not kept awake");controller.Cancel();await controller.Finished;settings.Dictation.StartSound=savedStart;settings.Dictation.StopSound=savedStop;
            }finally{TextPaste.SendSubmitKeys=savedSubmit;OutputMute.ForTest=null;settings.Dictation.MuteOutput=false;settings.Dictation.AppendSpace=false;settings.Dictation.SubmitPlain=false;}
            // 7: nothing said, and a running recording
            int pastedBefore=pasted.Count;controller.Begin(false);await controller.End();Check(pasted.Count==pastedBefore&&overlay.ShownText=="No speech recognized","Without speech nothing is pasted");
            recording=true;controller.Begin(false);Check(!controller.Active&&overlay.ShownText.Contains("not available right now"),"While a recording is being finished (or files are transcribed) a dictation does not start and says why");recording=false;
            // program icon in the focus colour while a dictation runs
            window.ShowDictationIcon(true);var orange=window.Icon as System.Windows.Media.Imaging.BitmapSource;Check(window.DictationIconShown&&orange!=null&&Pixel(orange,orange.PixelWidth/10,orange.PixelHeight/2) is var c&&c.R>c.B+60,"While a dictation runs the program icon is shown in the focus colour");
            window.ShowDictationIcon(false);Check(!window.DictationIconShown&&!ReferenceEquals(window.Icon,orange),"Afterwards the normal icon comes back");
            // history (window and settings page)
            var history=new DictationHistoryWindow(settings,"light",(p,t,partial)=>controller.RewriteText(p,t,partial)){ShowActivated=false,Opacity=0};history.Show();Check(history.Count==Saved(),"The history window lists every dictation");history.Close();
            var page=new DictationHistoryPanel(settings,null,false);Check(page.Count==Saved()&&page.PlayButton.IsEnabled==(DictationHistory.Load(DictationHistory.Folder(settings)).FirstOrDefault() is {} newest&&DictationHistory.AudioOf(newest)!=null),"The history page lists every dictation and offers the recording");
            // settings: shortcut check, countdown, writing style
            ShortcutCheck.TakenForTest=s=>s.ToString()=="Ctrl+Alt+F11";
            var panel=new DictationSettingsPanel(settings.Dictation,(t,s)=>new TextBlock{Text=t});panel.CheckKeys();Check(panel.PasteKeyState.Text.Contains("free")&&panel.PromptKeyState.Text.Contains("free"),"Free shortcuts are marked as free");
            panel.PasteKey.Press(ModifierKeys.Control|ModifierKeys.Alt,Key.F11);Check(panel.PasteKeyState.Text.Contains("another program"),"A shortcut taken by another program is marked");bool refused=false;try{panel.Store(settings);}catch(InvalidDataException){refused=true;}Check(refused,"A taken shortcut is not saved");
            panel.PasteKey.Press(ModifierKeys.Windows,Key.H);Check(panel.PasteKeyState.Text.Contains("Windows shortcut"),"A Windows shortcut is marked");
            panel.PasteKey.Press(ModifierKeys.Control|ModifierKeys.Alt,Key.Space);Check(panel.PasteKeyState.Text.Contains("same as the other")&&panel.PromptKeyState.Text.Contains("same as the other"),"Two equal shortcuts are marked on both");
            panel.PasteKey.Press(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Shift,Key.F9);panel.PromptRows[0].Name.Text="Mail";panel.PromptRows[0].Text.Text="Write it as a mail.";
            for(int i=1;i<panel.PromptRows.Count;i++){panel.PromptRows[i].Name.Text="";panel.PromptRows[i].Text.Text="";}
            ((TextBox)LogicalTreeHelper.FindLogicalNode(panel.PromptsPage,"DictationStyle")).Text="Du-Form, kurz, ohne Emojis.";((ComboBox)LogicalTreeHelper.FindLogicalNode(panel,"DictationCountdown")).SelectedIndex=Array.IndexOf(DictationOptions.Countdowns,5);panel.StopSound.IsChecked=false;panel.Store(settings);Check(settings.Dictation.StartSound&&!settings.Dictation.StopSound&&settings.Dictation.CountdownTicks,"The three sounds are switched on and off one by one");
            Check(settings.Dictation.PasteShortcut=="Ctrl+Alt+Shift+F9"&&settings.Dictation.Prompts.Count==1&&settings.Dictation.WritingStyle=="Du-Form, kurz, ohne Emojis."&&settings.Dictation.CountdownSeconds==5,"Settings › Dictation stores shortcuts, prompts, the style description and the countdown");
            panel.AppendSpace.IsChecked=true;panel.SubmitPlain.IsChecked=true;panel.RemoveFillers.IsChecked=false;panel.MuteOutput.IsChecked=true;panel.PromptSubmits[0].IsChecked=true;
            ((ComboBox)LogicalTreeHelper.FindLogicalNode(panel,"DictationHistoryDays")).SelectedIndex=Array.IndexOf(DictationOptions.HistoryDayChoices,30);((ComboBox)LogicalTreeHelper.FindLogicalNode(panel,"DictationHistoryMax")).SelectedIndex=Array.IndexOf(DictationOptions.HistoryCountChoices,200);
            var keepBox=(ComboBox)LogicalTreeHelper.FindLogicalNode(panel.PromptsPage,"DictationKeepModel");Check(keepBox.Items.Count==DictationOptions.KeepChoices.Length&&keepBox.Items.Cast<string>().Any(s=>s.StartsWith("Right away"))&&keepBox.Items.Cast<string>().Any(s=>s.StartsWith("Never")),"The unload choice offers right away, minutes and never");keepBox.SelectedIndex=0;panel.Store(settings);
            var dd=settings.Dictation;Check(dd.AppendSpace&&dd.SubmitPlain&&!dd.RemoveFillers&&dd.MuteOutput&&dd.Prompts[0].Submit&&dd.HistoryDays==30&&dd.HistoryMax==200&&dd.KeepModelMinutes==0,"Settings › Dictation stores space, Enter, hesitation sounds, muting, the prompt's Enter switch, history limits and unloading");
            // 0.12.8.4: the open microphone is a choice of its own, off by default
            Check(panel.KeepMicrophoneOpen.IsChecked==false&&!new DictationOptions().KeepMicrophoneOpen,"0.12.8.4: keeping the microphone open is off by default");
            Check(new DictationOptions().MicrophoneMinutes==5&&panel.MicrophoneMinutes.Items.Count==DictationOptions.MicrophoneChoices.Length,"0.15.2.1: after a dictation the microphone stays open for five minutes by default");
            {var o=new DictationOptions{MicrophoneMinutes=-4};o.Normalize();Check(o.MicrophoneMinutes==0,"0.15.2.1: an invalid microphone time is repaired");}
            panel.MicrophoneMinutes.SelectedIndex=0;panel.Store(settings);Check(settings.Dictation.MicrophoneMinutes==0,"0.15.2.1: Settings › Dictation stores that the microphone closes at once");
            panel.KeepMicrophoneOpen.IsChecked=true;panel.Store(settings);Check(settings.Dictation.KeepMicrophoneOpen,"0.12.8.4: Settings › Dictation stores the open microphone");settings.Dictation.KeepMicrophoneOpen=false;
            Console.WriteLine("PASS: dictation: window at the bottom without focus or frame, the main window's visualizer, recording dot in the scheme's second colour, ✕ in every phase, countdown before a prompt result, paste target check, orange icon, history page, shortcut check and settings");
        }finally{
            ShortcutCheck.TakenForTest=null;TextPaste.SendPasteKeys=savedKeys;await controller.DisposeAsync();
            try{Directory.Delete(settings.DataFolder,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    static TextBlock? Find(DependencyObject root,string name){for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++){var c=System.Windows.Media.VisualTreeHelper.GetChild(root,i);if(c is TextBlock t&&t.Name==name)return t;if(Find(c,name) is {} inner)return inner;}return null;}
    // True when the text needs more room than it has (it would end with an ellipsis).
    static bool Trimmed(TextBlock t){var copy=new TextBlock{Text=t.Text,FontSize=t.FontSize,FontFamily=t.FontFamily,TextWrapping=t.TextWrapping};copy.Measure(new Size(t.TextWrapping==TextWrapping.Wrap?t.ActualWidth+.5:double.PositiveInfinity,double.PositiveInfinity));return copy.DesiredSize.Width>t.ActualWidth+1||copy.DesiredSize.Height>t.ActualHeight+1;}
    static System.Windows.Media.Color Pixel(System.Windows.Media.Imaging.BitmapSource image,int x,int y){var converted=new System.Windows.Media.Imaging.FormatConvertedBitmap(image,System.Windows.Media.PixelFormats.Bgra32,null,0);var b=new byte[4];converted.CopyPixels(new Int32Rect(x,y,1,1),b,4,0);return System.Windows.Media.Color.FromArgb(b[3],b[2],b[1],b[0]);}
    // Learned voice segments (2026-12-01): every learned stretch is kept, can be deleted, and the voice print is computed again without it; old files keep their print as combined segments.
    internal static void VoiceSegments(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-voice-seg-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string path=Path.Combine(folder,"voice-profiles.json");
        try{
            var rng=new Random(7);float[] Voice(float[]? near=null,double spread=.05){var v=new float[256];for(int i=0;i<256;i++)v[i]=(near?[i]??0)+(float)((rng.NextDouble()*2-1)*(near==null?1:spread));return SpeakerEmbedder.Normalize(v);}
            var anna=Voice();var other=Voice();var store=new VoiceProfiles(path);
            Check(store.Learn("Anna",Voice(anna),"Microphone","Headset",30,new float[16000*3])&&store.Learn("Anna",other,"Microphone","Headset",20),"Two stretches are learned");
            var profile=store.Profiles.Single();Check(profile.Segments.Count==2&&profile.Segments[0].File.Length>0&&File.Exists(store.SegmentPath(profile.Segments[0])!)&&profile.Segments[1].File.Length==0,"Each learned stretch is kept, with a clip when there was one");
            double before=SpeakerEmbedder.Cosine(profile.Variants.OrderByDescending(v=>v.Seconds).First().Embedding,anna);
            string clip=store.SegmentPath(profile.Segments[0])!;Check(store.DeleteSegment(profile,profile.Segments[1].Id)&&profile.Segments.Count==1&&profile.Variants.Count==1&&SpeakerEmbedder.Cosine(profile.Variants[0].Embedding,anna)>=before-1e-6&&Math.Abs(profile.Variants[0].Seconds-30)<.01,"Deleting the wrong stretch computes the voice print again from the rest");
            Check(store.DeleteSegment(profile,profile.Segments[0].Id)&&profile.Variants.Count==0&&!File.Exists(clip)&&store.Match(anna)==null,"Without any stretch the person is no longer suggested; the clip is deleted");
            store.Save();
            // a version 1 file (only averaged variants) keeps its print as one combined segment per variant
            File.WriteAllText(path,"{\"Format\":\"tka-voice-profiles\",\"Version\":1,\"Model\":\""+SpeakerEmbedder.ModelFile+"\",\"Dimensions\":256,\"Profiles\":[{\"Name\":\"Ben\",\"Variants\":[{\"Source\":\"Computer audio\",\"Device\":\"Speakers\",\"Embedding\":["+string.Join(",",Voice().Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)))+"],\"Seconds\":600,\"Updates\":9}]}]}");
            var old=VoiceProfiles.Load(path);var ben=old.Profiles.Single();Check(old.Problem==null&&ben.Segments.Count==1&&ben.Segments[0].Combined&&ben.Segments[0].Seconds==600&&ben.Variants.Count==1,"An older profile file keeps its voice print as one combined, deletable segment");
            old.Learn("Ben",Voice(ben.Variants[0].Embedding,.01),"Computer audio","Speakers",10);Check(ben.Segments.Count==2,"New stretches are added next to the combined one");
            old.Learn("Cleo",Voice(),"Microphone","",12,new float[16000*3]);string cleoClip=old.SegmentPath(old.Profiles.Single(p=>p.Name=="Cleo").Segments[0])!;
            Check(old.Rename("Cleo","Ben")&&ben.Segments.Count==3&&File.Exists(cleoClip),"Merging two people keeps all learned stretches and their clips");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
        Console.WriteLine("PASS: voice profiles keep every learned stretch; a wrong one can be deleted and the voice print is computed again");
    }
}
