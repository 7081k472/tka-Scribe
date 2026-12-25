using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace TkaScribe;

// Where the folder of a transcribed file goes: the transcript folder (default), the folder of the original file, or a chosen folder.
internal enum FileDestination{Transcripts,BesideOriginal,Chosen}
internal sealed record FileTranscriptionOptions(bool Speakers,bool Summary,FileDestination Destination=FileDestination.Transcripts,string? ChosenFolder=null)
{
    internal string RootFor(string file,AppSettings settings)=>Destination switch{
        FileDestination.BesideOriginal=>Path.GetDirectoryName(Path.GetFullPath(file))!,
        FileDestination.Chosen when !string.IsNullOrWhiteSpace(ChosenFolder)=>ChosenFolder!,
        _=>settings.ArchiveFolder};
}
internal sealed record FileTranscriptionResult(string Folder,string TranscriptPath,string? SummaryPath,TimeSpan Duration,int Speakers);

// Transcribes audio and video files with the recognition model chosen in the app. The audio is decoded by the bundled FFmpeg,
// fed to the same recognition engine as a live recording (only as fast as the recognizer takes it), optionally labelled by speaker
// and summarized. Results go into a folder of their own in the transcript folder, named like a recording.
internal sealed class FileTranscriber(AppSettings settings,Action<string> status)
{
    internal static readonly string[] Extensions=[".mp3",".wav",".m4a",".flac",".ogg",".opus",".aac",".wma",".mp4",".m4v",".mkv",".mov",".webm",".avi"];
    internal static string DialogFilter=>Localization.T("Audio and video files")+"|"+string.Join(";",Extensions.Select(e=>"*"+e))+"|"+Localization.T("All files")+"|*.*";
    // Chunk of audio per frame (320 ms) and the amount that may wait for the recognizer.
    const int ChunkSamples=5120,MaximumPending=48000;
    static readonly Regex DurationLine=new(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)",RegexOptions.Compiled);

    internal static string FolderName(string file,DateTimeOffset now){
        string stem=SessionFiles.CleanTopic(Path.GetFileNameWithoutExtension(file));if(stem.Length==0)stem="file";
        return now.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss")+"_"+stem;
    }
    internal static string Stamp(double milliseconds){var t=TimeSpan.FromMilliseconds(Math.Max(0,milliseconds));return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";}
    // Text of the transcript file: header, then paragraphs "[hh:mm:ss] Speaker n" / text.
    internal static string Render(string fileName,string model,TimeSpan duration,DateTimeOffset when,IEnumerable<(double StartMs,int? Speaker,string Text)> paragraphs){
        var text=new StringBuilder(SpeakerNotice.Text).Append("\n\n");
        text.Append("Source: ").Append(fileName).Append('\n').Append("Transcribed: ").Append(when.ToLocalTime().ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)).Append(" · ").Append(model).Append(" · duration ").Append(Stamp(duration.TotalMilliseconds)).Append("\n\n");
        text.Append(string.Join("\n\n",paragraphs.Select(p=>$"[{Stamp(p.StartMs)}]"+(p.Speaker is {} s?$" Speaker {s+1}":"")+"\n"+p.Text)));
        return text.ToString();
    }

    internal async Task<FileTranscriptionResult> Run(string file,FileTranscriptionOptions options,Action<double> progress,CancellationToken token){
        string id=settings.Recognition.SelectedModel;
        if(!ModelStore.Installed(id))throw new FileNotFoundException(Models.Name(id)+" is not installed. Download it from the Transcription chip in the status bar, or choose another model.");
        string? ffmpeg=ScreenVideo.FindEncoder();if(ffmpeg==null)throw new FileNotFoundException("The audio decoder was not found (Program/Video).");
        if(!File.Exists(file))throw new FileNotFoundException("File not found: "+file);
        using var awake=KeepAwake.While("files",settings.KeepAwake);
        var started=DateTimeOffset.Now;string name=FolderName(file,started);
        string folder=CreateFolder(options.RootFor(file,settings),name,out bool moved);
        if(moved)status("The chosen folder cannot be written · saved in "+Path.GetDirectoryName(folder));
        name=Path.GetFileName(folder);
        var segments=new Segments();var speakers=new Dictionary<(Guid,long),int>();var gate=new object();
        SpeakerTracker? tracker=options.Speakers&&SpeakerEmbedder.Available?new SpeakerTracker():null;
        if(options.Speakers&&tracker==null)status("Speaker model not found · transcribing without speaker labels");
        if(tracker!=null)tracker.Labeled+=(session,stream,segment,speaker)=>{lock(gate)speakers[(session,segment)]=speaker;}; // files are fed on one channel only
        void Show(TranscriptEvent e){lock(gate)segments.Apply(e);tracker?.Submit(e);}
        void Result(TranscriptEvent e){if(tracker!=null&&tracker.TrySplit(e,Show))return;Show(e);}
        // Backlog messages are expected while a file is read faster than real time.
        void Quiet(string message){if(!message.Contains("backlog",StringComparison.OrdinalIgnoreCase))status(message);}
        var engine=new Engine(Result,Quiet){FinalizationTimeout=TimeSpan.FromMinutes(15)};
        Process? decoder=null;TimeSpan duration=TimeSpan.Zero;long totalSamples=0;
        try{
            status("Starting recognition …");
            await engine.Start(Models.PathFor(id),false,false,true,language:"auto",drafts:true,levelAdjustment:settings.LevelAdjustment,glossary:settings.ActiveGlossary,configuration:settings.Recognition);
            tracker?.Register(engine.SessionId,engine.OriginNs);
            var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string a in new[]{"-hide_banner","-nostdin","-i",file,"-vn","-ac","1","-ar","16000","-f","f32le","pipe:1"})info.ArgumentList.Add(a);
            decoder=Process.Start(info)??throw new InvalidOperationException("The audio decoder could not be started.");
            using var decoderJob=TryBind(decoder);var errors=new StringBuilder();double seconds=0;
            decoder.ErrorDataReceived+=(_,e)=>{if(e.Data==null)return;if(errors.Length<4000)errors.AppendLine(e.Data);var m=DurationLine.Match(e.Data);if(m.Success&&seconds==0)seconds=int.Parse(m.Groups[1].Value)*3600+int.Parse(m.Groups[2].Value)*60+double.Parse(m.Groups[3].Value,CultureInfo.InvariantCulture);};
            decoder.BeginErrorReadLine();
            using var output=decoder.StandardOutput.BaseStream;var buffer=new byte[ChunkSamples*4];long sequence=0;int filled=0;status("Transcribing "+Path.GetFileName(file)+" …");
            while(true){
                token.ThrowIfCancellationRequested();
                int read=await output.ReadAsync(buffer.AsMemory(filled,buffer.Length-filled),token);bool end=read==0;filled+=read;
                if(filled==buffer.Length||end&&filled>=4){
                    int count=filled/4;var chunk=new float[count];Buffer.BlockCopy(buffer,0,chunk,0,count*4);
                    int rest=filled-count*4;if(rest>0)Buffer.BlockCopy(buffer,count*4,buffer,0,rest);filled=rest;
                    while(engine.PendingSamples>MaximumPending){token.ThrowIfCancellationRequested();if(engine.Failed)throw new IOException("The transcription stopped unexpectedly.");await Task.Delay(15,token);}
                    var frame=new Frame(1,sequence++,engine.OriginNs+(long)(totalSamples/16000.0*1e9),chunk);engine.Enqueue(frame);tracker?.Feed(engine.SessionId,frame);
                    totalSamples+=count;if(seconds>0)progress(Math.Min(.97,totalSamples/16000.0/seconds));
                }
                if(end)break;
            }
            await decoder.WaitForExitAsync(token);
            if(totalSamples==0)throw new InvalidDataException("No audio could be read from this file"+(errors.Length>0?": "+errors.ToString().Trim().Split('\n')[^1].Trim():"."));
            duration=TimeSpan.FromSeconds(totalSamples/16000.0);
            status("Finishing the transcript …");progress(.97);
            await engine.DisposeAsync();
            if(engine.Failed)throw new IOException("Recognition failed; the transcript may be incomplete.");
            int speakerCount=0;
            if(tracker!=null){
                status("Assigning speakers …");
                foreach(var change in await tracker.RefineAsync())lock(gate)speakers[(change.Session,change.Segment)]=change.Speaker;
                lock(gate)speakerCount=speakers.Count==0?0:speakers.Values.Max()+1;
            }
            List<(double StartMs,int? Speaker,string Text)> paragraphs;
            lock(gate)paragraphs=segments.Ordered.Where(e=>e.kind is "final" or "partial"&&!string.IsNullOrWhiteSpace(e.text)).Select(e=>(e.startMs,speakers.TryGetValue((e.sessionId,e.segmentId),out int s)?s:(int?)null,e.text.Trim())).ToList();
            if(paragraphs.Count==0)throw new InvalidDataException("No speech was recognized in this file.");
            string transcript=Path.Combine(folder,name+(ModelCodes.Of(id) is {Length:>0} code?"_"+code:"")+".txt"); // 0.14.0.0: the model in the file name
            File.WriteAllText(transcript,Render(Path.GetFileName(file),Models.Name(id),duration,started,paragraphs),new UTF8Encoding(false));
            string? summary=null;
            if(options.Summary){
                try{summary=await Summarize(folder,name,paragraphs,duration,token);}
                catch(OperationCanceledException){throw;}
                catch(Exception ex){status("Summary skipped · "+ex.Message);}
            }
            progress(1);return new(folder,transcript,summary,duration,speakerCount);
        }
        catch{engine.FinalizationTimeout=TimeSpan.FromSeconds(1);try{await engine.DisposeAsync();}catch{}try{if(decoder is {HasExited:false})decoder.Kill(true);}catch{}RemoveIfEmpty(folder);throw;}
        finally{tracker?.Dispose();decoder?.Dispose();}
    }
    // The folder of one file under root (a free name); when root cannot be written (a read-only source folder, a missing drive) the
    // transcript folder is used, and then the fallback folder in the user profile.
    internal string CreateFolder(string root,string name,out bool moved){
        moved=false;
        foreach(string candidate in new[]{root,settings.ArchiveFolder,SessionFiles.FallbackFolder}.Distinct(StringComparer.OrdinalIgnoreCase)){
            string? folder=null;
            try{
                Directory.CreateDirectory(candidate);folder=Path.Combine(candidate,name);int suffix=1;while(Directory.Exists(folder))folder=Path.Combine(candidate,name+"_"+(++suffix));
                Directory.CreateDirectory(folder);
                using(new FileStream(Path.Combine(folder,".write-probe"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
                return folder;
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException){moved=true;if(folder!=null)RemoveIfEmpty(folder);}
        }
        throw new IOException("No folder could be written for the transcript.");
    }
    static ProcessJob? TryBind(Process process){try{return new ProcessJob(process);}catch{return null;}}
    // A job that failed or was cancelled before it wrote anything leaves no empty folder in the transcript folder. Never throws.
    internal static void RemoveIfEmpty(string folder){try{if(Directory.Exists(folder)&&!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}}

    async Task<string?> Summarize(string folder,string name,IReadOnlyList<(double StartMs,int? Speaker,string Text)> paragraphs,TimeSpan duration,CancellationToken token){
        var package=ModelStore.SummaryFor(settings.Summary.Model);if(package==null||!ModelStore.Installed(package.Id))throw new FileNotFoundException("No summary model selected.");
        status("Writing the summary …");string path=Path.Combine(folder,name+".summary.txt");
        var origin=new DateTimeOffset(DateTime.Today); // local midnight, so the headings show offsets from the start of the file
        var evidence=paragraphs.Select((p,i)=>new SummaryEvidence($"file:{(p.Speaker is {} s?"Speaker "+(s+1):"Speech")}:{i}",origin.AddMilliseconds(p.StartMs),origin.AddMilliseconds(i+1<paragraphs.Count?paragraphs[i+1].StartMs:duration.TotalMilliseconds),p.Text)).ToList();
        string language=LanguageDetector.Resolve(settings.Summary.Language,paragraphs.Select(p=>p.Text));
        string? failure=null;await using var meeting=new MeetingSummary(new SummaryModel(settings.Summary,status),_=>{},text=>{if(text.StartsWith("Summary failed:"))failure=text;status(text);},text=>File.WriteAllText(path,SpeakerNotice.Prepend(text),new UTF8Encoding(false)));
        using(token.Register(meeting.Cancel))await meeting.Update(evidence,origin.Add(duration),language,overall:true,replace:true);
        token.ThrowIfCancellationRequested();if(failure!=null)throw new InvalidOperationException(failure);
        return File.Exists(path)?path:null;
    }
}
