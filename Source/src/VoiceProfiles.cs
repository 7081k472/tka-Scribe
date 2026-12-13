using System.Text.Json;
namespace TkaScribe;

// Permanent voice prints ("fingerprints") of known speakers, stored as open JSON in Portable/voice-profiles.json.
// One person has several variants: the same voice sounds different through a laptop microphone, a headset or the computer-audio channel, so every
// variant remembers where it was heard (source and device) and a new situation adds a variant instead of bending an existing one.
// Matching takes the best variant of each person. A match is only a suggestion (shown with "?"); a voice print is only learned from
// speakers whose name the user typed or confirmed.
internal sealed class VoiceVariant
{
    public string Source{get;set;}="";public string Device{get;set;}="";public float[] Embedding{get;set;}=[];
    public double Seconds{get;set;}public int Updates{get;set;}public DateTimeOffset Updated{get;set;}=DateTimeOffset.Now;
}
internal sealed class VoiceProfile
{
    public Guid Id{get;set;}=Guid.NewGuid();public string Name{get;set;}="";public DateTimeOffset Created{get;set;}=DateTimeOffset.Now;public List<VoiceVariant> Variants{get;set;}=new();
    // Up to three short speech samples (MP3 files in voice-samples next to this file) to recognise the person by ear, and measured voice characteristics.
    public List<VoiceSample> Samples{get;set;}=new();public VoiceTraits Traits{get;set;}=new();
    // Every stretch of speech the voice print was learned from (since file version 2, 2026-12-01). The variants are worked out from these
    // segments, so a wrong segment (another person, several voices) can be deleted and the print is computed again without it.
    public List<VoiceSegment> Segments{get;set;}=new();
}
internal sealed class VoiceSegment
{
    public Guid Id{get;set;}=Guid.NewGuid();public DateTimeOffset Added{get;set;}=DateTimeOffset.Now;
    public string Source{get;set;}="";public string Device{get;set;}="";public float[] Embedding{get;set;}=[];public double Seconds{get;set;}
    // A short clip of this stretch (MP3 in voice-samples) to check by ear what was learned; empty when none was kept.
    public string File{get;set;}="";
    // Prints learned before segments were kept: one combined segment per former variant ("earlier meetings, combined").
    public bool Combined{get;set;}
}
internal sealed class VoiceSample
{
    public string File{get;set;}="";public double Seconds{get;set;}public DateTimeOffset Added{get;set;}=DateTimeOffset.Now;
}
internal sealed class VoiceFile
{
    public string Format{get;set;}=VoiceProfiles.FormatName;public int Version{get;set;}=VoiceProfiles.CurrentVersion;
    // The voice prints belong to this model; prints of another model cannot be compared and are never used or overwritten.
    public string Model{get;set;}=SpeakerEmbedder.ModelFile;public int Dimensions{get;set;}=256;public List<VoiceProfile> Profiles{get;set;}=new();
}
internal sealed class VoiceProfiles
{
    internal const string FormatName="tka-voice-profiles";
    // SuggestAt: lower than the clustering threshold, because a known voice heard through a new device is less similar than within one meeting; the "?" and the
    // required margin to the second best person keep wrong suggestions harmless. SameConditionAt: a print this close belongs to the same variant (same device),
    // anything further away is a new variant of that person.
    internal const double SuggestAt=.45,Margin=.04,SameConditionAt=.70,MinSuggestSeconds=4,MinLearnSeconds=8,SeedLimit=1200;
    internal const int MaxVariants=6,MaxSamples=3,CurrentVersion=2;
    internal static string DefaultPath=>Path.Combine(PortablePaths.Root,"voice-profiles.json");
    readonly string path;VoiceFile data=new();
    // Set when the file exists but cannot be used (damaged, other model); the file is then left untouched.
    internal string? Problem{get;private set;}
    internal VoiceProfiles(string? path=null){this.path=path??DefaultPath;}
    // One store for the running program (meeting suggestions and the settings list); tests and Reset replace it.
    static VoiceProfiles? shared;
    internal static VoiceProfiles Shared{get=>shared??=Load();set=>shared=value;}
    internal static void Reset()=>shared=null;
    internal string FilePath=>path;
    internal IReadOnlyList<VoiceProfile> Profiles=>data.Profiles;
    internal bool ReadOnly=>Problem!=null;
    static readonly JsonSerializerOptions Options=new(){WriteIndented=true};
    internal static VoiceProfiles Load(string? path=null){
        var result=new VoiceProfiles(path);if(!File.Exists(result.path))return result;
        try{
            var file=JsonSerializer.Deserialize<VoiceFile>(File.ReadAllText(result.path),Options);
            if(file==null||file.Format!=FormatName)result.Problem="voice-profiles.json is not a voice profile file";
            else if(file.Model!=SpeakerEmbedder.ModelFile||file.Dimensions!=256||file.Profiles.Any(p=>p.Variants.Any(v=>v.Embedding.Length!=file.Dimensions)))result.Problem="the voice profiles were made with another speaker model";
            else{result.data=file;result.Upgrade();}
        }catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException){result.Problem="voice-profiles.json could not be read: "+ex.Message;}
        return result;
    }
    // Version 1 kept only the averaged variants: each becomes one combined segment, so the voice print stays as it was and can still be deleted.
    void Upgrade(){
        if(data.Version>=CurrentVersion)return;
        foreach(var p in data.Profiles)if(p.Segments.Count==0)p.Segments.AddRange(p.Variants.Select(v=>new VoiceSegment{Added=v.Updated,Source=v.Source,Device=v.Device,Embedding=v.Embedding,Seconds=v.Seconds,Combined=true}));
        data.Version=CurrentVersion;
    }
    // Best known person for a voice print, or null when nobody is clearly closer than the others.
    internal (string Name,double Similarity)? Match(float[] voice){
        if(ReadOnly)return null;double best=-1,second=-1;string? name=null;
        foreach(var profile in data.Profiles){
            double s=profile.Variants.Count==0?-1:profile.Variants.Max(v=>SpeakerEmbedder.Cosine(v.Embedding,voice));
            if(s>best){second=best;best=s;name=profile.Name;}else if(s>second)second=s;
        }
        return name!=null&&best>=SuggestAt&&best-second>=Margin?(name,best):null;
    }
    // Adds the voice of a named speaker: the closest variant of that person is refined when it is the same situation, otherwise a new variant is added
    // (the closest one is refined when the person already has the maximum). Returns false when there was too little speech.
    internal bool Learn(string name,float[] voice,string source,string device,double seconds,float[]? clip=null){
        name=name.Trim();if(ReadOnly||name.Length==0||seconds<MinLearnSeconds||voice.Length!=256)return false;
        var profile=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
        if(profile==null){profile=new VoiceProfile{Name=name};data.Profiles.Add(profile);}
        var segment=new VoiceSegment{Source=source,Device=device,Embedding=Rounded(voice),Seconds=seconds};
        if(clip!=null&&clip.Length>=VoiceSnippet.MinSeconds*VoiceSnippet.Rate)try{Directory.CreateDirectory(SampleFolder);string file=profile.Id.ToString("N")+"-segment-"+segment.Id.ToString("N")[..8]+".mp3";VoiceSnippet.EncodeMp3(clip,Path.Combine(SampleFolder,file));segment.File=file;}catch(Exception ex) when(ex is IOException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException){Faults.Note("saving a voice sample",ex);}
        profile.Segments.Add(segment);Apply(profile,voice,source,device,seconds,segment.Added);return true;
    }
    // Deletes one learned segment (and its clip) and computes the voice print again from the remaining segments.
    internal bool DeleteSegment(VoiceProfile profile,Guid id){
        if(ReadOnly)return false;var segment=profile.Segments.FirstOrDefault(s=>s.Id==id);if(segment==null)return false;
        if(SegmentPath(segment) is {} file)try{if(File.Exists(file))File.Delete(file);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("deleting a voice sample",ex);}
        profile.Segments.Remove(segment);Rebuild(profile);return true;
    }
    internal string? SegmentPath(VoiceSegment s)=>s.File.Length==0?null:Path.Combine(SampleFolder,Path.GetFileName(s.File));
    void Rebuild(VoiceProfile profile){profile.Variants.Clear();foreach(var s in profile.Segments.OrderBy(s=>s.Added))Apply(profile,s.Embedding,s.Source,s.Device,s.Seconds,s.Added);}
    // The variant update itself (same rule as always): the closest variant of the same situation is refined, a new situation adds a variant.
    static void Apply(VoiceProfile profile,float[] voice,string source,string device,double seconds,DateTimeOffset when){
        VoiceVariant? near=null;double top=-1;foreach(var v in profile.Variants){double s=SpeakerEmbedder.Cosine(v.Embedding,voice);if(s>top){top=s;near=v;}}
        if(near==null||top<SameConditionAt&&profile.Variants.Count<MaxVariants){profile.Variants.Add(new VoiceVariant{Source=source,Device=device,Embedding=Rounded(voice),Seconds=seconds,Updates=1,Updated=when});return;}
        // Running average that never freezes: the old print counts at most as much as SeedLimit seconds of speech.
        double weight=Math.Min(near.Seconds,SeedLimit);var sum=new float[256];
        for(int i=0;i<256;i++)sum[i]=(float)(near.Embedding[i]*weight+voice[i]*seconds);
        near.Embedding=Rounded(SpeakerEmbedder.Normalize(sum));near.Seconds+=seconds;near.Updates++;near.Updated=when;
        if(top>=SameConditionAt){if(source.Length>0)near.Source=source;if(device.Length>0)near.Device=device;}
    }
    static float[] Rounded(float[] v)=>v.Select(x=>(float)Math.Round(x,5)).ToArray();
    // Renaming onto an existing name merges the two people (their variants are kept, the least heard ones dropped above the limit).
    internal bool Rename(string from,string to){
        to=to.Trim();if(ReadOnly||to.Length==0||to.Length>30)return false;
        var profile=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,from.Trim(),StringComparison.OrdinalIgnoreCase));if(profile==null)return false;
        var other=data.Profiles.FirstOrDefault(p=>p!=profile&&string.Equals(p.Name,to,StringComparison.OrdinalIgnoreCase));
        if(other==null){profile.Name=to;return true;}
        // the samples of both people are kept up to the limit; the traits of the person with more measured speech are kept
        foreach(var sample in profile.Samples.ToArray()){if(other.Samples.Count<MaxSamples){other.Samples.Add(sample);profile.Samples.Remove(sample);}}
        other.Segments.AddRange(profile.Segments);profile.Segments.Clear(); // the learned segments (and their clips) go to the other person
        DeleteSamples(profile);if(profile.Traits.MeasuredSeconds>other.Traits.MeasuredSeconds)other.Traits=profile.Traits;
        data.Profiles.Remove(profile);Rebuild(other);return true;
    }
    // 0.12.7 (user request 2026-12-03): the same person was saved twice, because the voice sounded different (far from the microphone, close,
    // through a headset or the computer audio). Merging moves every learned stretch, variant and sample of "from" to "into" and removes "from";
    // the voice print of "into" is computed again, so both sounds are recognised as this one person from then on.
    internal bool Merge(string from,string into){
        var source=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,from.Trim(),StringComparison.OrdinalIgnoreCase));var target=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,into.Trim(),StringComparison.OrdinalIgnoreCase));
        return source!=null&&target!=null&&!ReferenceEquals(source,target)&&Rename(source.Name,target.Name);
    }
    internal void Clear(){if(ReadOnly)return;foreach(var p in data.Profiles)DeleteSamples(p);data.Profiles.Clear();}
    // ---- speech samples ----
    // ---- profile quality (0.12.2): how much speech, how consistent the learned stretches are, how close the nearest other person is.
    internal const double SimilarAt=.45,ConfusableAt=.60,ConsistentAt=.80;
    // Similarity of two people: their closest pair of variants, the same rule as a match in a meeting.
    internal static double Similarity(VoiceProfile a,VoiceProfile b)=>a.Variants.Count==0||b.Variants.Count==0?0:a.Variants.Max(x=>b.Variants.Max(y=>SpeakerEmbedder.Cosine(x.Embedding,y.Embedding)));
    internal (VoiceProfile Other,double Similarity)? Nearest(VoiceProfile p){
        VoiceProfile? best=null;double top=-1;foreach(var o in data.Profiles){if(ReferenceEquals(o,p))continue;double s=Similarity(p,o);if(s>top){top=s;best=o;}}
        return best==null?null:(best,top);
    }
    // Consistency: how close each learned stretch is to the closest variant of the person (1 = identical); the mean over all stretches
    // and the stretch that fits worst (a likely wrong stretch when it is clearly below the others).
    internal static (double Mean,VoiceSegment? Outlier) Consistency(VoiceProfile p){
        var real=p.Segments.Where(s=>s.Embedding.Length==256).ToArray();if(real.Length<2||p.Variants.Count==0)return (1,null);
        var scores=real.Select(s=>(s,score:p.Variants.Max(v=>SpeakerEmbedder.Cosine(v.Embedding,s.Embedding)))).ToArray();double mean=scores.Average(x=>x.score);
        var worst=scores.MinBy(x=>x.score);return (mean,worst.score<mean-.15&&worst.score<ConsistentAt?worst.s:null);
    }
    internal static double SpeechMinutes(VoiceProfile p)=>p.Segments.Count>0?p.Segments.Sum(s=>s.Seconds)/60:p.Variants.Sum(v=>v.Seconds)/60;
    // Pauses and clarity for profiles from before 0.12.2: measured once from the clips that are kept (learned stretches and samples).
    static readonly HashSet<Guid> triedExtras=[];
    internal int FillMissingTraits(){
        if(ReadOnly)return 0;int changed=0;
        foreach(var p in data.Profiles){
            if(p.Traits.HasExtras||!triedExtras.Add(p.Id))continue;
            var files=p.Segments.Select(SegmentPath).Concat(p.Samples.Select(SamplePath)).Where(f=>f!=null&&File.Exists(f)).Select(f=>f!).Distinct().Take(8).ToArray();if(files.Length==0)continue;
            var clips=new List<float[]>();foreach(var f in files)if(Decode(f) is {} clip)clips.Add(clip);
            if(VoiceTraits.Measure(clips) is not {} m||m.PauseShare<0)continue;
            if(!p.Traits.HasVoice)p.Traits.Add(m);else p.Traits.AddExtras(m);changed++;
        }
        return changed;
    }
    // 0.12.4: decoded with Media Foundation on a worker thread. The former ACM MP3 decoder (Mp3FileReader) crashed with an access violation
    // in acmStreamPrepareHeader (seen in the release check of the extracted package), which no catch can stop and which ended the program.
    internal static float[]? Decode(string mp3)=>Task.Run(()=>{
        try{
            NAudio.MediaFoundation.MediaFoundationApi.Startup();
            using var reader=new NAudio.Wave.MediaFoundationReader(mp3);NAudio.Wave.ISampleProvider samples=new NAudio.Wave.SampleProviders.Pcm16BitToSampleProvider(reader);if(samples.WaveFormat.Channels>1)samples=new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(samples);
            var resampled=new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(samples,16000);var all=new List<float>();var buffer=new float[16000];int n;while((n=resampled.Read(buffer.AsSpan()))>0)all.AddRange(buffer.AsSpan(0,n).ToArray());
            return all.Count>=16000?all.ToArray():null;
        }catch(Exception fault){Faults.Note("reading a voice sample",fault);return null;}
    }).GetAwaiter().GetResult();
    internal string SampleFolder=>Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,"voice-samples");
    internal string? SamplePath(VoiceSample s)=>s.File.Length==0?null:Path.Combine(SampleFolder,Path.GetFileName(s.File));
    internal bool HasSample(VoiceSample s)=>SamplePath(s) is {} file&&File.Exists(file);
    internal IReadOnlyList<VoiceSample> SamplesOf(VoiceProfile p)=>p.Samples.Where(HasSample).ToList();
    // Adds clips as MP3 samples to a known person until the person has three (clips of later meetings are not added when the person is complete).
    // Returns the number of files written.
    internal int AddSamples(string name,IEnumerable<float[]> clips){
        if(ReadOnly)return 0;var profile=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,name.Trim(),StringComparison.OrdinalIgnoreCase));if(profile==null)return 0;
        profile.Samples.RemoveAll(s=>!HasSample(s));int added=0;
        foreach(var clip in clips){
            if(profile.Samples.Count>=MaxSamples)break;if(clip.Length<VoiceSnippet.MinSeconds*VoiceSnippet.Rate)continue;
            Directory.CreateDirectory(SampleFolder);string file=profile.Id.ToString("N")+"-"+Guid.NewGuid().ToString("N")[..6]+".mp3";
            try{VoiceSnippet.EncodeMp3(clip,Path.Combine(SampleFolder,file));}catch(Exception ex) when(ex is IOException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException){try{File.Delete(Path.Combine(SampleFolder,file));}catch{}continue;}
            profile.Samples.Add(new VoiceSample{File=file,Seconds=Math.Round(clip.Length/(double)VoiceSnippet.Rate,1)});added++;
        }
        return added;
    }
    // Voice characteristics of a person: audio measurement of the samples and pace/language of the transcript.
    internal void AddTraits(string name,VoiceTraits.Measurement? audio,double words,double minutes,string? language){
        if(ReadOnly)return;var profile=data.Profiles.FirstOrDefault(p=>string.Equals(p.Name,name.Trim(),StringComparison.OrdinalIgnoreCase));if(profile==null)return;
        if(audio!=null)profile.Traits.Add(audio);profile.Traits.AddSpeech(words,minutes,language);
    }
    void DeleteSamples(VoiceProfile p){
        foreach(var file in p.Samples.Select(SamplePath).Concat(p.Segments.Select(SegmentPath)))try{if(file!=null&&File.Exists(file))File.Delete(file);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("deleting a voice sample",ex);}
        p.Samples.Clear();
    }
    // Deletes one speech sample (the clips used to listen to a person and to measure pitch and timbre).
    internal bool DeleteSample(VoiceProfile p,VoiceSample s){if(ReadOnly||!p.Samples.Remove(s))return false;try{if(SamplePath(s) is {} file&&File.Exists(file))File.Delete(file);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Faults.Note("deleting a voice sample",ex);}return true;}    internal bool Remove(string name){
        if(ReadOnly)return false;foreach(var p in data.Profiles.Where(p=>string.Equals(p.Name,name.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray()){DeleteSamples(p);data.Profiles.Remove(p);}
        return true;
    }
    // Writes the file in one step (temporary file, then replace), so an interrupted save never leaves a half file.
    internal void Save(){
        if(ReadOnly)throw new IOException("Voice profiles are not saved: "+Problem+".");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);string temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(data,Options),new System.Text.UTF8Encoding(false));
        File.Move(temp,path,true);
    }
}
