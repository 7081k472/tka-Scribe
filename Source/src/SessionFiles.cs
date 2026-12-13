using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.Wave;
namespace TkaScribe;

// Added: an entry of the additional information; its text is the finished block (AdditionalInfo.Entry), placed at its time.
internal sealed record RecordedText(DateTimeOffset Start,string Source,string Text,bool Added=false)
{
    internal string Block=>Added?Text:$"[{Start.ToLocalTime():HH:mm:ss}] {Source}\n{Text}";
}

// Capture and encoding use separate queues. File boundaries never restart ASR.
// Keep valid WAVs until normal completion: late source frames can still update
// an already exported part without losing samples or re-decoding lossy MP3.
internal sealed class SessionFiles
{
    sealed class Part(int index,string name,DateTimeOffset utc){
        internal readonly object Gate=new();internal readonly int Index=index;internal string Name=name;internal readonly DateTimeOffset Utc=utc;
        // 0.12.7: length of the part once the recording is saved (seconds; -1 before).
        internal double Seconds=-1;
        internal FileStream? Wave;internal long Samples,Revision,EncodedRevision=-1,FlushedRevision=-1;internal bool Sealed,Queued;internal string CachedText="";
        // Audio: the part received at least one frame. Offset: position in the part (samples) where its audio file begins; 0 unless the
        // audio of the part began only after a gap (sleep mode, see GapSamples), so the file does not start with minutes of silence.
        internal bool Audio;internal long Offset;
    }
    // A silent phase of at least this length (no frame of either source: sleep mode, a lost device) is not written as silence: a part
    // without any audio is not kept, a part ends with its last audio before such a gap and starts with its first audio after one.
    // Shorter pauses keep the exact part boundaries as before. Headroom: a part that starts after a gap begins this much before its first
    // frame, so a frame of the other source that arrives slightly out of order still fits.
    internal const long GapSamples=60*16000,OffsetHeadroom=2*16000;
    sealed record Input(Frame? Frame=null,long? Position=null,TaskCompletionSource? Barrier=null);
    sealed record Export(Part? Part=null,TaskCompletionSource? Barrier=null);
    readonly AppSettings settings;readonly Action<string> status;readonly Func<string,string,Task> encode;
    readonly object partsGate=new();readonly SortedDictionary<int,Part> parts=new();
    readonly Channel<Input> input=Channel.CreateBounded<Input>(1024);
    readonly Channel<Export> exports=Channel.CreateUnbounded<Export>();
    Task? writerTask,encoderTask,endTask,audioTask;FileStream? sessionLock;long origin,segmentSamples,latest;int segmentSeconds;bool ending;
    string meetingBase="";
    public string Folder {get;private set;}="";
    // 0.12.7.2 (user request 2026-12-03): one folder per meeting. Every file of the meeting lies in it (transcripts, MP3s, metadata,
    // translations, summary, screen images, screen video, screen text); a new part every N minutes only adds files that end with its number:
    //   <date>_<time>_<id>[_<topic>][ (<length> min)]\<date>_<time>_<id>[_<topic>]_part1.txt / .mp3 / .json …, …_part2.txt, …
    //   <date>_<time>_<id>[_<topic>].summary.txt, .screen-ocr.txt (the whole meeting), S_<time>_display<n>.jpg (screen images)
    // The length of the whole meeting is added to the folder name after Stop. Until 0.12.7 every part had a folder of its own.
    public string BaseName {get;private set;}="";
    string Base=>meetingBase+(topic.Length>0?"_"+topic:"");
    string meetingFolder="",onDisk="";bool timed;
    // Folder of the meeting (empty before anything is saved).
    internal string MeetingFolder=>Folder.Length==0||meetingFolder.Length==0?"":Path.Combine(Folder,meetingFolder);
    public string TextPath=>Path.Combine(Folder,meetingFolder,BaseName+TextExt);
    public string AudioPath=>Path.Combine(Folder,meetingFolder,BaseName+".mp3");
    public string SummaryPath=>Path.Combine(Folder,meetingFolder,onDisk+".summary.txt");
    public string WorkPath=>Path.Combine(Folder,meetingFolder,BaseName+".work.wav");
    public string? LastError {get;private set;}
    public DateTimeOffset StartUtc {get;private set;}
    // Folder of the current recording (empty before anything is recorded); the name is kept for the folder button of the transcript tools.
    internal string CurrentPartFolder {get{lock(partsGate)return parts.Count==0?"":MeetingFolder;}}
    internal string[] AudioPaths {get{lock(partsGate)return parts.Values.Select(p=>PathFor(p,".mp3")).ToArray();}}
    internal string[] TextPaths {get{lock(partsGate)return parts.Values.Select(p=>PathFor(p,TextExt)).ToArray();}}
    string topic;
    internal string Topic=>topic;
    // After Stop, a recording that was saved without a topic suffix can get one: the meeting folder and every file in it named like the
    // meeting ("<meeting>_part1.txt", ".mp3", ".json", ".summary.txt", ".translation-…", ".mp4", ".screen-ocr.txt") get "_<topic>" after the
    // meeting name (before "_part1" and the length), the metadata name the topic, and later writes use the new names. Only once the files are
    // complete (End finished) and only for a recording without suffix. A file that cannot be renamed (open in another program) keeps its
    // name; the message says which. Returns the cleaned topic and what could not be renamed.
    internal (string Topic,List<string> Failed) Retitle(string value){
        string clean=CleanTopic(value);var failed=new List<string>();
        if(clean.Length==0||Folder.Length==0)return ("",failed);
        if(topic.Length>0)throw new InvalidOperationException("This recording already has a topic suffix.");
        if(endTask==null||!endTask.IsCompleted)throw new InvalidOperationException("The recording is still being saved.");
        topic=clean;lock(textGate)Rename(failed);return (clean,failed);
    }
    // 0.12.7 (user request 2026-12-03): once a recording is saved, the meeting folder gets the length of the recording in brackets at the
    // end ("…_Atlas (75 min)"), so the folder list shows how long each meeting was; the lengths of the parts are in their metadata. It runs
    // once, after the screen video; a topic suffix added later goes before the length.
    internal List<string> AddDuration(){
        var failed=new List<string>();if(Folder.Length==0||meetingFolder.Length==0)return failed;
        if(endTask==null||!endTask.IsCompleted)throw new InvalidOperationException("The recording is still being saved.");
        lock(textGate){
            NumberParts(failed);
            if(timed||Snapshot().All(p=>p.Seconds<0))return failed;
            timed=true;Rename(failed);return failed;
        }
    }
    // "(12 min)": rounded to whole minutes, at least one.
    internal static string DurationLabel(double seconds)=>$"({Math.Max(1,(int)Math.Round(seconds/60,MidpointRounding.AwayFromZero))} min)";
    internal double Seconds=>Snapshot().Where(p=>p.Seconds>0).Sum(p=>p.Seconds);
    string FolderName=>Base+(timed?" "+DurationLabel(Seconds):"");
    // 0.14.0.0 (user request 2026-12-09): once the recording is saved, a recording of one part has no part number at all, and a recording of
    // several parts names each part "_part<n>-<count>" (part 1 of 4: "_part1-4"). While recording the parts are "_part<n>".
    int finalCount;readonly Dictionary<int,int> ordinal=new();
    string PartName(string meeting,int index){
        var c=System.Globalization.CultureInfo.InvariantCulture;
        if(finalCount==0)return meeting+"_part"+(index+1).ToString(c);
        return finalCount==1?meeting:meeting+"_part"+ordinal.GetValueOrDefault(index,index+1).ToString(c)+"-"+finalCount.ToString(c);
    }
    // 0.14.0.0: the transcript and translation files name the model that made them, shortened (ModelCodes): "…_part1-2_ParakeetU.txt",
    // "…_part1-2.translation-German_TGemma4B.txt".
    string textModel="";
    string TextExt=>(textModel.Length>0?"_"+textModel:"")+".txt";
    string TranslationExt(string language)=>".translation-"+language+(ModelCodes.Of(ModelStore.TranslationOf(settings.Translation?.Model).Id) is {Length:>0} code?"_"+code:"")+".txt";
    // Renames the files of every part to the final part names (one part: no number; several: "_part<n>-<count>").
    void NumberParts(List<string> failed){
        var list=Snapshot().OrderBy(p=>p.Index).ToArray();if(list.Length==0||finalCount!=0)return;
        string dir=Path.Combine(Folder,meetingFolder);var renames=new List<(Part Part,string Old)>();
        lock(partsGate){finalCount=list.Length;for(int i=0;i<list.Length;i++)ordinal[list[i].Index]=i+1;}
        foreach(var p in list)lock(p.Gate){string old=p.Name;p.Name=PartName(onDisk,p.Index);if(old!=p.Name)renames.Add((p,old));}
        if(Directory.Exists(dir))foreach(var (p,old) in renames)foreach(string entry in Directory.EnumerateFiles(dir).ToArray()){
            string name=Path.GetFileName(entry);if(!name.StartsWith(old,StringComparison.Ordinal)||name.Length==old.Length||name[old.Length] is not ('_' or '.'))continue;
            try{File.Move(entry,Path.Combine(dir,p.Name+name[old.Length..]));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){failed.Add(name+" ("+ex.Message+")");}
        }
        foreach(var p in list)lock(p.Gate)Metadata(p);
        lock(partsGate){var first=parts.Values.OrderBy(p=>p.Index).FirstOrDefault();if(first!=null)BaseName=first.Name;}
        translationCache.Clear();
    }
    internal (string Name,double Seconds)[] PartLengths(){lock(partsGate)return parts.Values.OrderBy(p=>p.Index).Select(p=>(p.Name,p.Seconds)).ToArray();}
    // Renames the meeting folder and every file in it whose name begins with the former meeting name to the current names (topic, length).
    void Rename(List<string> failed){
        string oldDir=Path.Combine(Folder,meetingFolder),newFolder=FolderName,newDir=Path.Combine(Folder,newFolder),oldBase=onDisk,newBase=Base;
        try{
            if(newFolder!=meetingFolder){
                if(Directory.Exists(newDir))throw new IOException("a folder named "+newFolder+" already exists");
                if(Directory.Exists(oldDir))Directory.Move(oldDir,newDir);else Directory.CreateDirectory(newDir);
                meetingFolder=newFolder;
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){failed.Add(meetingFolder+" ("+ex.Message+")");newDir=oldDir;}
        if(newBase!=oldBase&&Directory.Exists(newDir))foreach(string entry in Directory.EnumerateFiles(newDir).ToArray()){
            string name=Path.GetFileName(entry);if(!name.StartsWith(oldBase,StringComparison.Ordinal)||name.Length>oldBase.Length&&name[oldBase.Length] is not ('_' or '.'))continue;
            try{File.Move(entry,Path.Combine(newDir,newBase+name[oldBase.Length..]));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){failed.Add(name+" ("+ex.Message+")");}
        }
        onDisk=newBase;foreach(var p in Snapshot())lock(p.Gate){p.Name=PartName(newBase,p.Index);Metadata(p);}
        lock(partsGate){var first=parts.Values.OrderBy(p=>p.Index).FirstOrDefault();if(first!=null)BaseName=first.Name;}
        translationCache.Clear();
    }    // Used when the configured folder cannot be written or does not exist (for example a drive that is not on this PC). Tests may redirect it.
    // A fallback folder written under the former app name (tka-Live2) keeps being used, so earlier fallback transcripts stay together.
    internal static string FallbackFolder=>FallbackFolderOverride??FallbackFor(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Directory.Exists);
    internal static string FallbackFor(string localAppData,Func<string,bool> exists){string former=Path.Combine(localAppData,AppSettings.FormerName,"Transcripts");return exists(former)?former:Path.Combine(localAppData,"tka-Scribe","Transcripts");}
    internal static string? FallbackFolderOverride;
    public SessionFiles(AppSettings settings,Action<string> status,Func<string,string,Task>? encoder=null,string? topic=null){this.settings=settings;this.status=status;encode=encoder??EncodeMp3;this.topic=CleanTopic(topic);}
    // Optional meeting topic appended to every part name. Only characters that are valid in
    // Windows file names remain; the ASCII meeting id used by locks and recovery is unchanged.
    internal static string CleanTopic(string? value){
        if(string.IsNullOrWhiteSpace(value))return "";var invalid=Path.GetInvalidFileNameChars();var text=new StringBuilder();
        foreach(char c in value.Trim()){bool keep=!char.IsControl(c)&&!char.IsWhiteSpace(c)&&c is not ('_' or '.')&&Array.IndexOf(invalid,c)<0;if(keep)text.Append(c);else if(text.Length>0&&text[^1]!='-')text.Append('-');}
        string cleaned=text.ToString().Trim('-');return cleaned.Length>60?cleaned[..60].TrimEnd('-'):cleaned;
    }
    // Screenshots live in the meeting folder; creating the part of their time keeps the parts in step with the recording.
    internal string? ScreenshotFolder(DateTimeOffset utc){
        if(Folder.Length==0||ending||writerTask==null)return null;
        try{int index=Math.Max(0,checked((int)((utc-StartUtc).TotalSeconds/segmentSeconds)));GetPart(index);return MeetingFolder;}catch(Exception ex){Error("Could not prepare screen image folder: "+ex.Message);return null;}
    }
    public void Begin(long origin,DateTimeOffset utc){
        if(writerTask!=null)throw new InvalidOperationException("Recording files are already open.");
        endTask=audioTask=null;ending=false;this.origin=origin;StartUtc=utc;segmentSeconds=RecordingOptions.Normalize(settings.RecordingSegmentSeconds);segmentSamples=(long)segmentSeconds*16000;
        if(!settings.SaveText&&!settings.SaveAudio&&!settings.Summary.Enabled&&!settings.Screenshots.Enabled)return;
        meetingBase=utc.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss-fff")+"_"+Guid.NewGuid().ToString("N")[..8];onDisk=Base;meetingFolder=Base;timed=false;finalCount=0;ordinal.Clear();textModel=ModelCodes.Of(settings.Recognition.SelectedModel);
        try{Folder=settings.ArchiveFolder;Directory.CreateDirectory(Folder);using var probe=new FileStream(Path.Combine(Folder,meetingBase+".probe"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);}
        catch{Folder=FallbackFolder;Directory.CreateDirectory(Folder);status("Application folder is not writable: files saved in the user profile.");}
        sessionLock=new FileStream(Path.Combine(Folder,meetingBase+".recording.lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
        var first=GetPart(0);BaseName=first.Name;encoderTask=Task.Run(EncodeLoop);writerTask=Task.Run(WriteLoop);
    }
    string PathFor(Part p,string extension)=>Path.Combine(Folder,meetingFolder,p.Name+extension);
    Part GetPart(int index){lock(partsGate){
        if(parts.TryGetValue(index,out var found))return found;
        var utc=StartUtc.AddSeconds((long)index*segmentSeconds);var part=new Part(index,PartName(onDisk,index),utc);
        Directory.CreateDirectory(MeetingFolder);if(settings.SaveAudio){part.Wave=new FileStream(PathFor(part,".work.wav"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read);WriteHeader(part.Wave);}
        parts.Add(index,part);Metadata(part);if(settings.SaveText)AtomicText(PathFor(part,TextExt),"");return part;
    }}    Part[] Snapshot(){lock(partsGate)return parts.Values.ToArray();}
    // Name and start of every part in order; the screen video of a part is named like the part.
    internal (string Name,DateTimeOffset Start)[] PartStarts(){lock(partsGate)return parts.Values.OrderBy(p=>p.Index).Select(p=>(p.Name,p.Utc)).ToArray();}
    void Error(string text){LastError=text;status(text);}
    void Metadata(Part p)=>AtomicText(PathFor(p,".json"),JsonSerializer.Serialize(new{recordingFormat=2,meetingBase,meetingFolder,topic,durationSeconds=p.Seconds>=0?Math.Round(p.Seconds,1):(double?)null,screenshots=settings.Screenshots,meetingStartUtc=StartUtc,startUtc=p.Utc,partIndex=p.Index+1,segmentSeconds,endUtc=p.Utc.AddSeconds((p.Sealed&&p.Audio?p.Samples:Math.Max(p.Samples,Math.Clamp(latest-(long)p.Index*segmentSamples,0,segmentSamples)))/16000.0),audioStartUtc=p.Utc.AddSeconds(p.Offset/16000.0),audioExported=p.EncodedRevision==p.Revision&&p.Samples>0,timezone=TimeZoneInfo.Local.Id,language=settings.Language,recognition=settings.Recognition,summary=settings.Summary,outputLanguage=Models.Translates(settings.Recognition.SelectedModel)?"en":"original",task=Models.Translates(settings.Recognition.SelectedModel)?"translation":"transcription",saveText=settings.SaveText,saveAudio=settings.SaveAudio,microphoneFilter=settings.MicrophoneFilter,audioChannels="left: microphone, right: computer audio"}));
    static void AtomicText(string path,string text){using(var stream=new FileStream(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.Read)){using(var writer=new StreamWriter(stream,new UTF8Encoding(false),4096,true)){writer.Write(text);writer.Flush();}stream.Flush(true);}File.Move(path+".tmp",path,true);}
    static void WriteHeader(FileStream wave){
        long position=wave.Position;long length=Math.Max(0,wave.Length-44);wave.Position=0;
        using(var header=new BinaryWriter(wave,Encoding.ASCII,true)){header.Write(Encoding.ASCII.GetBytes("RIFF"));header.Write(checked((uint)(length+36)));header.Write(Encoding.ASCII.GetBytes("WAVEfmt "));header.Write(16);header.Write((short)1);header.Write((short)2);header.Write(16000);header.Write(64000);header.Write((short)4);header.Write((short)16);header.Write(Encoding.ASCII.GetBytes("data"));header.Write(checked((uint)length));}
        wave.Position=Math.Max(44,position);wave.Flush(true);
    }
    long Position(long ns)=>Math.Max(0,(long)Math.Round((ns-origin)/1e9*16000));
    public void Audio(Frame frame){if(writerTask==null||ending||!settings.SaveAudio||frame.Samples.Length==0)return;if(!input.Writer.TryWrite(new(Frame:frame)))Error("Audio recording buffer is full; a recording gap may have occurred.");}
    public void Pulse(long now){if(writerTask==null||ending)return;if(!input.Writer.TryWrite(new(Position:Position(now))))Error("Recording checkpoint is delayed: disk writer is busy.");}
    public void Resume(long newOrigin){/* Retain the original timeline and timed pause. */}
    void QueueExport(Part p,bool force=false){if(!settings.SaveAudio||p.Samples==0)return;if(p.Queued&&!force)return;p.Queued=true;exports.Writer.TryWrite(new(p));}
    void Advance(long position){
        latest=Math.Max(latest,position);int index=checked((int)(latest/segmentSamples));GetPart(index);
        // Only parts that exist are sealed: the time of a sleep phase gets no parts of its own.
        foreach(var p in Snapshot().Where(p=>p.Index<index))lock(p.Gate){if(!p.Sealed){p.Sealed=true;if(p.Wave!=null)Close(p,segmentSamples);Metadata(p);QueueExport(p);DropIfEmpty(p);}}
    }
    // End of the audio of a part: up to "end" (its full length, or where the recording stopped), unless a long gap follows its last audio.
    void Close(Part p,long end){
        if(!p.Audio)return; // nothing recorded: no audio file (DropIfEmpty)
        long until=end-p.Samples<GapSamples?Math.Max(end,p.Samples):p.Samples;
        if(until!=p.Samples||p.Wave!.Length!=44+(until-p.Offset)*4){p.Wave!.SetLength(44+(until-p.Offset)*4);p.Samples=until;p.Revision++;}WriteHeader(p.Wave!);
    }
    // A part that got neither audio nor text (its whole time was a sleep phase) leaves no folder behind.
    void DropIfEmpty(Part p){
        if(p.Audio||p.CachedText.Length>0||p.Index==0)return;

        try{
            p.Wave?.Dispose();p.Wave=null;foreach(string extension in new[]{".work.wav",".json",TextExt}){string path=PathFor(p,extension);if(File.Exists(path))File.Delete(path);}

            lock(partsGate)parts.Remove(p.Index);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("empty recording part",ex);}
    }
    async Task WriteLoop(){
        await foreach(var command in input.Reader.ReadAllAsync())try{
            if(command.Frame is {} f){
                if(f.Stream is <0 or >1)throw new InvalidDataException("Invalid recording channel.");
                long start=Position(f.StartNs);int offset=0;
                while(offset<f.Samples.Length){long absolute=start+offset;int index=checked((int)(absolute/segmentSamples));long local=absolute%segmentSamples;int count=(int)Math.Min(f.Samples.Length-offset,segmentSamples-local);var p=GetPart(index);
                    lock(p.Gate){
                        // The first audio of a part decides where its file begins: after a long silent start (sleep mode) just before this frame.
                        if(!p.Audio){p.Audio=true;if(local>=GapSamples&&p.Samples==0){p.Offset=Math.Max(0,local-OffsetHeadroom);Metadata(p);}}
                        if(local<p.Offset){int skip=(int)Math.Min(count,p.Offset-local);offset+=skip;if(skip==count)continue;local+=skip;count-=skip;}
                        var wave=p.Wave??throw new IOException("Recording WAV is unavailable.");long at=44+(local-p.Offset)*4;var bytes=new byte[count*4];wave.Position=at;int read=0,n;while(read<bytes.Length&&(n=wave.Read(bytes,read,bytes.Length-read))>0)read+=n;
                        for(int i=0;i<count;i++){short sample=(short)Math.Clamp(Math.Round(f.Samples[offset+i]*32767),short.MinValue,short.MaxValue);int b=i*4+f.Stream*2;bytes[b]=(byte)sample;bytes[b+1]=(byte)(sample>>8);}wave.Position=at;wave.Write(bytes);p.Samples=Math.Max(p.Samples,local+count);p.Revision++;if(p.Sealed)QueueExport(p);
                    }offset+=count;
                }Advance(start+f.Samples.Length);
            }
            if(command.Position is {} now){Advance(now);foreach(var p in Snapshot())lock(p.Gate)if(p.Wave!=null&&p.FlushedRevision!=p.Revision){WriteHeader(p.Wave);p.FlushedRevision=p.Revision;Metadata(p);}}
            command.Barrier?.TrySetResult();
        }catch(Exception ex){Error("Could not save recording: "+ex.Message);command.Barrier?.TrySetException(ex);}
    }
    async Task EncodeLoop(){
        await foreach(var request in exports.Reader.ReadAllAsync()){
            if(request.Barrier!=null){request.Barrier.TrySetResult();continue;}
            var p=request.Part!;string snapshot=PathFor(p,".snapshot.wav"),partial=PathFor(p,".partial.mp3"),work;long revision,length;
            try{
                lock(p.Gate){p.Queued=false;if(p.EncodedRevision==p.Revision||p.Wave==null||p.Samples==0)continue;WriteHeader(p.Wave);revision=p.Revision;work=p.Wave.Name;length=p.Wave.Length;}
                // Copied without holding the part: on a slow drive this takes seconds, in which recording and texts must go on. Audio that arrives
                // meanwhile raises the revision, and the part is encoded again.
                CopyingForTest?.Invoke();CopyStart(work,snapshot,length);
                await encode(snapshot,partial);CommitAudio(partial,PathFor(p,".mp3"));lock(p.Gate){p.EncodedRevision=revision;Metadata(p);}
            }catch(Exception ex){Error("MP3 conversion failed; recoverable WAV retained: "+ex.Message);}
            finally{if(File.Exists(snapshot))File.Delete(snapshot);if(File.Exists(partial))File.Delete(partial);}
        }
    }
    internal Action? CopyingForTest;
    static void CopyStart(string from,string to,long length){
        using var source=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);using var target=new FileStream(to,FileMode.Create,FileAccess.Write,FileShare.None);
        var buffer=new byte[1<<20];while(length>0){int read=source.Read(buffer,0,(int)Math.Min(buffer.Length,length));if(read==0)break;target.Write(buffer,0,read);length-=read;}
    }
    static void CommitAudio(string partial,string destination){if(new FileInfo(partial).Length==0)throw new IOException("Empty MP3 file");using(var stream=new FileStream(partial,FileMode.Open,FileAccess.ReadWrite,FileShare.Read))stream.Flush(true);File.Move(partial,destination,true);}
    internal static Task EncodeMp3(string wave,string target)=>Task.Run(()=>{NAudio.MediaFoundation.MediaFoundationApi.Startup();using var input=new WaveFileReader(wave);using var resample=new MediaFoundationResampler(input,new WaveFormat(48000,16,2));MediaFoundationEncoder.EncodeToMp3(resample,target,128000);});
    // Short legacy CLI tests supply un-timed text; live UI supplies paragraphs.
    public void Text(string text){if(!settings.SaveText||Folder.Length==0)return;/* legacy CLI path: TextPath of part 1 */try{var p=GetPart(0);lock(p.Gate){if(p.CachedText==text)return;AtomicText(TextPath,text);p.CachedText=text;}}catch(Exception ex){Error("Could not save text: "+ex.Message);}}
    // 0.14.0.7: the window hands its texts over and never waits for the drive (a network folder, OneDrive, a part being copied); they are
    // written one after another in the background. Of several texts that wait only the newest is written, and an older one never replaces a newer.
    readonly object textGate=new(),textQueue=new();readonly Dictionary<string,(long Order,Action Write)> textsWaiting=new();readonly Dictionary<string,long> textsWritten=new();
    long textOrder;bool textsRunning;Task textTask=Task.CompletedTask;internal Action? WritingTextForTest;
    void WriteText(string key,Action write,bool later){
        long order;
        lock(textQueue){
            order=++textOrder;if(!later)textsWaiting.Remove(key);
            else{textsWaiting[key]=(order,write);if(!textsRunning){textsRunning=true;textTask=Task.Run(WriteTexts);}return;}
        }
        CommitText(key,order,write);
    }
    void CommitText(string key,long order,Action write){lock(textGate){if(textsWritten.GetValueOrDefault(key)>order)return;textsWritten[key]=order;WritingTextForTest?.Invoke();write();}}
    void WriteTexts(){
        while(true){
            string key;(long Order,Action Write) next;
            lock(textQueue){if(textsWaiting.Count==0){textsRunning=false;return;}(key,next)=textsWaiting.First();textsWaiting.Remove(key);}
            try{CommitText(key,next.Order,next.Write);}catch(Exception ex){Faults.Note("saving the transcript",ex);}
        }
    }
    // Completes when every text handed over so far is written.
    internal Task TextsWritten(){lock(textQueue)return textTask;}
    public void Transcript(IReadOnlyList<RecordedText> entries)=>WriteText("transcript",()=>SaveTranscript(entries),false);
    internal void TranscriptLater(IReadOnlyList<RecordedText> entries)=>WriteText("transcript",()=>SaveTranscript(entries),true);
    public void Translation(string language,IReadOnlyList<RecordedText> entries)=>WriteText("translation "+language,()=>SaveTranslation(language,entries),false);
    internal void TranslationLater(string language,IReadOnlyList<RecordedText> entries)=>WriteText("translation "+language,()=>SaveTranslation(language,entries),true);
    void SaveTranscript(IReadOnlyList<RecordedText> entries){
        if(!settings.SaveText||Folder.Length==0)return;
        try{
            int PartOf(RecordedText e)=>Math.Max(0,checked((int)((e.Start-StartUtc).TotalSeconds/segmentSeconds)));
            foreach(int index in entries.Where(e=>!e.Added).Select(PartOf).Distinct())GetPart(index);
            // 0.14.0.3: additional information never opens a part of its own (it may be added before Start, after Stop or in a sleep phase):
            // it goes to the part of its time or the last one before it.
            var existing=Snapshot().Select(p=>p.Index).Order().ToArray();
            int Place(RecordedText e){int wanted=PartOf(e);return !e.Added?wanted:existing.LastOrDefault(i=>i<=wanted,existing[0]);}
            var grouped=entries.GroupBy(Place).ToDictionary(g=>g.Key,g=>string.Join(Environment.NewLine+Environment.NewLine,g.OrderBy(e=>e.Start).Select(e=>e.Block)));
            foreach(var p in Snapshot()){string text=grouped.GetValueOrDefault(p.Index,"");lock(p.Gate){if(p.CachedText==text)continue;AtomicText(PathFor(p,TextExt),SpeakerNotice.Prepend(text));p.CachedText=text;}}
        }catch(Exception ex){Error("Could not save transcript: "+ex.Message);}
    }
    // Translation of the transcript, one file per transcript part and language: <part name>.translation-<language>.txt (same layout as the transcript).
    readonly Dictionary<string,string> translationCache=new();
    void SaveTranslation(string language,IReadOnlyList<RecordedText> entries){
        if(!settings.SaveText||Folder.Length==0||entries.Count==0||string.IsNullOrWhiteSpace(language))return;
        try{
            int PartOf(RecordedText e)=>Math.Max(0,checked((int)((e.Start-StartUtc).TotalSeconds/segmentSeconds)));
            // 0.14.0.9: additional information stands here too, untranslated, in the translated part of its time or the last one before it;
            // it never makes a translation file of its own.
            var translated=entries.Where(e=>!e.Added).Select(PartOf).Distinct().Order().ToArray();if(translated.Length==0)return;
            int Place(RecordedText e){int wanted=PartOf(e);return !e.Added?wanted:translated.LastOrDefault(i=>i<=wanted,translated[0]);}
            var grouped=entries.GroupBy(Place).ToDictionary(g=>g.Key,g=>string.Join(Environment.NewLine+Environment.NewLine,g.OrderBy(e=>e.Start).Select(e=>e.Block)));
            foreach(var (index,text) in grouped){var p=GetPart(index);string path=PathFor(p,TranslationExt(language));lock(p.Gate){if(translationCache.GetValueOrDefault(path)==text)continue;AtomicText(path,SpeakerNotice.Prepend(text));translationCache[path]=text;}}
        }catch(Exception ex){Error("Could not save translation: "+ex.Message);}
    }
    public void Summary(string text){if(string.IsNullOrWhiteSpace(text))return;try{if(Folder.Length==0&&settings.Summary.Enabled)Begin(origin,StartUtc);if(Folder.Length>0)AtomicText(SummaryPath,SpeakerNotice.Prepend(text));}catch(Exception ex){Error("Could not save summary: "+ex.Message);}}
    internal async Task CheckpointAsync(long now){Pulse(now);var write=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);await input.Writer.WriteAsync(new(Barrier:write));await write.Task;var export=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);await exports.Writer.WriteAsync(new(Barrier:export));await export.Task;}
    public void EmergencyFlush(){foreach(var p in Snapshot())lock(p.Gate)if(p.Wave!=null)WriteHeader(p.Wave);TextsWritten().Wait(2000);}
    // Closing a recording has two stages. EndAudio: no more audio comes, every MP3 is finished and its work file deleted; transcript and
    // translation can still be written. End: the lengths, the metadata and the lock, once the texts are complete.
    public Task EndAudio()=>audioTask??=FinishAudio();
    public Task End()=>endTask??=Finish();
    async Task FinishAudio(){
        ending=true;if(writerTask==null)return;input.Writer.TryComplete();await writerTask;
        foreach(var p in Snapshot())lock(p.Gate){p.Sealed=true;if(p.Wave!=null){long duration=Math.Clamp(latest-(long)p.Index*segmentSamples,0,segmentSamples);Close(p,duration);QueueExport(p,true);}}
        exports.Writer.TryComplete();if(encoderTask!=null)await encoderTask;
        CloseWork();
    }
    void CloseWork(){foreach(var p in Snapshot())lock(p.Gate){if(p.Wave==null)continue;string path=p.Wave.Name;p.Wave.Dispose();p.Wave=null;if(p.Samples==0||p.EncodedRevision==p.Revision)File.Delete(path);}}
    async Task Finish(){
        await EndAudio();await TextsWritten();if(writerTask==null){foreach(var part in Snapshot())part.Wave?.Dispose();sessionLock?.Dispose();return;}
        CloseWork(); // a part opened only by late text
        foreach(var p in Snapshot())lock(p.Gate){p.Seconds=(p.Audio&&p.Samples>p.Offset?p.Samples-p.Offset:Math.Clamp(latest-(long)p.Index*segmentSamples,0,segmentSamples))/16000.0;Metadata(p);DropIfEmpty(p);}
        sessionLock?.Dispose();sessionLock=null;
    }
    static FileStream? RecoveryLock(string path){try{return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);}catch(IOException){return null;}}
    // Recover only this versioned format; exclusive locks protect active copies.
    internal static async Task<int> Recover(string folder,Action<string> status){
        if(!Directory.Exists(folder))return 0;int count=0;
        // Recordings of this version keep their work files in the sub-folder of the part; the folder itself holds the session lock.
        var workFiles=Directory.EnumerateFiles(folder,"*.work.wav").Concat(Directory.EnumerateDirectories(folder).SelectMany(d=>Directory.EnumerateFiles(d,"*.work.wav"))).ToArray();
        foreach(string work in workFiles)try{
            string stem=work[..^9],metadata=stem+".json";if(!File.Exists(metadata))continue;
            using var document=JsonDocument.Parse(File.ReadAllText(metadata));var root=document.RootElement;if(!root.TryGetProperty("recordingFormat",out var format)||format.GetInt32()!=2)continue;
            string meeting=root.GetProperty("meetingBase").GetString()??"";if(meeting.Length==0||meeting.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not ('_' or '-')))continue;
            using var guard=RecoveryLock(Path.Combine(folder,meeting+".recording.lock"));if(guard==null)continue;
            using(var wave=new FileStream(work,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){if(wave.Length<=44)continue;byte[] header=new byte[44];wave.ReadExactly(header);if(Encoding.ASCII.GetString(header,0,4)!="RIFF"||BitConverter.ToInt32(header,24)!=16000||BitConverter.ToInt16(header,22)!=2)continue;wave.SetLength(44+(wave.Length-44)/4*4);WriteHeader(wave);}
            string partial=stem+".recovery.partial.mp3";await EncodeMp3(work,partial);CommitAudio(partial,stem+".mp3");var recovered=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(metadata))!;recovered["audioExported"]=true;recovered["recoveredUtc"]=DateTimeOffset.UtcNow;AtomicText(metadata,recovered.ToJsonString());File.Delete(work);foreach(string suffix in new[]{".snapshot.wav",".partial.mp3"})if(File.Exists(stem+suffix))File.Delete(stem+suffix);count++;status("Recovered unfinished audio: "+Path.GetFileName(stem+".mp3"));
        }catch(Exception ex){status("Could not recover unfinished audio; WAV retained: "+ex.Message);}
        return count;
    }
}

internal static class RecordingOptions
{
    internal static readonly int[] Durations=[30,60,300,600,900,1800,3600,7200];
    internal static int Normalize(int seconds)=>Durations.Contains(seconds)?seconds:1800;
    internal static string Label(int seconds)=>seconds<60?$"{seconds} seconds":seconds==60?"1 minute":$"{seconds/60} minutes";
}
