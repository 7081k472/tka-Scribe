using System.Text.Json;
using NAudio.Wave;
namespace TkaScribe;

// Speaker recognition and file transcription. Unit() needs no audio; Voices() and Files() use the two synthetic Windows voices in
// benchmarks/fixtures (a German and an English voice) and the real bundled models. Synthetic voices prove the pipeline, they are not a
// measurement of accuracy on real meetings.
internal static class SpeakerTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static float[] Read(string path){using var reader=new AudioFileReader(path);Check(reader.WaveFormat.SampleRate==16000&&reader.WaveFormat.Channels==1,"Fixture must be 16 kHz mono: "+path);var samples=new List<float>();var buffer=new float[16000];int n;while((n=reader.Read(buffer.AsSpan()))>0)samples.AddRange(buffer.AsSpan(0,n).ToArray());return samples.ToArray();}
    // Splits at pauses of at least 0.6 s; keeps pieces of at least one second.
    static List<(int Start,int End)> Utterances(float[] audio){
        const int frame=320;var result=new List<(int,int)>();int start=-1,quiet=0;
        for(int i=0;i+frame<=audio.Length;i+=frame){double sum=0;for(int k=0;k<frame;k++)sum+=audio[i+k]*audio[i+k];bool loud=Math.Sqrt(sum/frame)>.004;
            if(loud){if(start<0)start=i;quiet=0;}else if(start>=0&&++quiet>=30){int end=i-(quiet-1)*frame;if(end-start>=16000)result.Add((start,end));start=-1;quiet=0;}}
        if(start>=0&&audio.Length-start>=16000)result.Add((start,audio.Length));return result;
    }

    internal static void Unit(){
        var tone=Enumerable.Range(0,16000).Select(i=>(float)(.3*Math.Sin(2*Math.PI*440*i/16000))).ToArray();var features=Fbank.Compute(tone);
        Check(features.GetLength(0)==98&&features.GetLength(1)==80,"One second gives 98 frames of 80 mel bins");
        bool finite=true;foreach(float v in features)if(!float.IsFinite(v))finite=false;Check(finite,"Filter bank values are finite");
        int low=0,high=0;for(int bin=0;bin<80;bin++){if(features[50,bin]>features[50,low])low=bin;}high=79;Check(low<20&&features[50,low]>features[50,high]+5,"A 440 Hz tone peaks in a low mel bin, far above the highest bin");
        Check(Fbank.Compute(new float[300]).GetLength(0)==0,"Too little audio gives no frames");
        // clustering of synthetic voice prints
        var random=new Random(7);float[] Centre(){var v=new float[256];for(int i=0;i<256;i++)v[i]=(float)(random.NextDouble()-.5);return SpeakerEmbedder.Normalize(v);}
        float[] Around(float[] c,double noise){var v=new float[256];for(int i=0;i<256;i++)v[i]=c[i]+(float)((random.NextDouble()-.5)*noise);return SpeakerEmbedder.Normalize(v);}
        var a=Centre();var b=Centre();var c3=Centre();var items=new List<(float[],double)>();var truth=new List<int>();
        for(int i=0;i<30;i++){int who=i%3==2&&i>12?2:i%2;var centre=who==0?a:who==1?b:c3;items.Add((Around(centre,.06),3+i%4));truth.Add(who);}
        var labels=SpeakerClusterer.Refine(items);Check(labels.Max()==2,"Three synthetic voices give three speakers");
        for(int i=0;i<items.Count;i++)for(int j=0;j<items.Count;j++)Check((labels[i]==labels[j])==(truth[i]==truth[j]),"Synthetic voices are grouped correctly");
        Check(labels[0]==0,"Speakers are numbered by first appearance");
        var online=new SpeakerClusterer();Check(online.Assign(items[0].Item1,3)==0&&online.Assign(items[1].Item1,3)==1&&online.Assign(items[2].Item1,3)==0,"Incremental assignment recognizes a returning voice");
        // file transcription helpers
        Check(FileTranscriber.Stamp(3723000)=="01:02:03"&&FileTranscriber.Stamp(-5)=="00:00:00","Time stamps are hh:mm:ss");
        string folder=FileTranscriber.FolderName(@"C:\x\Quarterly planning: Q4?.mp4",new DateTimeOffset(2026,11,12,14,3,11,TimeSpan.Zero));
        Check(folder.EndsWith("_Quarterly-planning-Q4")&&folder.Length>20&&char.IsDigit(folder[0]),"The folder is named like a recording: date, time and a clean file name: "+folder);
        {string empty=Path.Combine(Path.GetTempPath(),"tka-file-job-"+Guid.NewGuid().ToString("N")),used=empty+"-used";Directory.CreateDirectory(empty);Directory.CreateDirectory(used);File.WriteAllText(Path.Combine(used,"a.txt"),"x");
            try{FileTranscriber.RemoveIfEmpty(empty);FileTranscriber.RemoveIfEmpty(used);FileTranscriber.RemoveIfEmpty(empty+"-missing");Check(!Directory.Exists(empty)&&File.Exists(Path.Combine(used,"a.txt")),"A failed file job leaves no empty folder behind; a folder with results is kept");}
            finally{if(Directory.Exists(empty))Directory.Delete(empty,true);if(Directory.Exists(used))Directory.Delete(used,true);}}
        string text=FileTranscriber.Render("a.mp3","Parakeet Ultra",TimeSpan.FromSeconds(75),new DateTimeOffset(2026,11,12,14,3,0,TimeSpan.Zero),[(0,0,"Hello."),(5000,1,"Hi."),(9000,null,"Plain.")]);
        Check(text.StartsWith(SpeakerNotice.Text+"\n\nSource: a.mp3\n")&&text.Contains("duration 00:01:15")&&text.Contains("[00:00:00] Speaker 1\nHello.")&&text.Contains("[00:00:05] Speaker 2\nHi.")&&text.Contains("[00:00:09]\nPlain."),"The transcript file shows time and speaker per paragraph");
        Check(new AppSettings().Speakers&&FileTranscriber.Extensions.Contains(".mp3")&&FileTranscriber.Extensions.Contains(".mp4")&&FileTranscriber.DialogFilter.Contains("*.wav"),"Speaker recognition is on by default; common audio and video types are offered");
        // speaker changes inside a paragraph, from synthetic voice prints and word times
        var voiceA=Centre();var voiceB=Centre();var windows8=new List<float[]>();for(int i=0;i<4;i++)windows8.Add(Around(voiceA,.1));for(int i=0;i<4;i++)windows8.Add(Around(voiceB,.1));
        var local=SpeakerSplit.LocalLabels(windows8);Check(local!=null&&local.Take(4).All(x=>x==local[0])&&local.Skip(4).All(x=>x==local[4])&&local[0]!=local[4],"Two voices in a paragraph give two regions");
        Check(SpeakerSplit.LocalLabels(Enumerable.Range(0,8).Select(_=>Around(voiceA,.1)).ToList())==null&&SpeakerSplit.LocalLabels(windows8.Take(3).ToList())==null,"One voice, or too little speech, gives no split");
        var abaWindows=new List<float[]>();foreach(var v in new[]{voiceA,voiceA,voiceA,voiceB,voiceB,voiceB,voiceA,voiceA,voiceA})abaWindows.Add(Around(v,.1));var aba=SpeakerSplit.LocalLabels(abaWindows);
        Check(aba!=null&&aba[0]==aba[8]&&aba[0]!=aba[4],"A voice that returns after another one keeps its label");
        var timed=new List<WordTime>();for(int i=0;i<14;i++){double s=i<=8?i*650:6300+(i-9)*500;timed.Add(new("w"+i,s,s+(i<=8?500:400)));}
        var centres=Enumerable.Range(0,8).Select(i=>750.0+1500*i).ToArray();var blocks=SpeakerSplit.Blocks(timed.ToArray(),0,centres,[0,0,0,0,1,1,1,1]);
        Check(blocks!=null&&blocks.Count==2&&blocks[0].Words.Length==9&&blocks[1].Words.Length==5,"The change is moved to the longest pause between two words near it");
        Check(SpeakerSplit.Blocks(timed.ToArray(),0,centres,[0,0,0,0,0,0,0,0])==null,"No change, no blocks");
        // speaker names follow the voice when the final clustering renumbers the speakers
        var remapped=SpeakerNames.Remap([(0,1),(0,1),(0,1),(0,1),(0,1),(1,0),(1,0),(1,0),(2,0)],new Dictionary<int,string>{[0]="Anna",[1]=" Ben ",[2]="Cleo"});
        Check(remapped.Count==2&&remapped[1]=="Anna"&&remapped[0]=="Ben","A name goes to the new speaker that mostly consists of the old speaker's segments");
        Check(SpeakerNames.Remap([(0,0)],new Dictionary<int,string>()).Count==0&&SpeakerNames.Label(2,new Dictionary<int,string>())=="Speaker 3"&&SpeakerNames.Label(0,new Dictionary<int,string>{[0]="  Anna "})=="Anna"&&SpeakerNames.Label(1,new Dictionary<int,string>{[1]=" "})=="Speaker 2","Unnamed speakers are shown as Speaker n, names are trimmed");
        // permanent voice prints: learned from named voices, matched as suggestions, several variants per person (laptop microphone, headset), safe file handling
        {
            string vf=Path.Combine(Path.GetTempPath(),"tka-voices-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(vf);string vp=Path.Combine(vf,"voice-profiles.json");
            try{
                var store=new VoiceProfiles(vp);var anna=Centre();var ben=Centre();var cleo=Centre();var annaHeadset=Around(anna,.32);
                Check(store.Match(anna)==null&&!store.Learn("Anna",anna,"Microphone","Laptop",3)&&!store.Learn(" ",anna,"Microphone","Laptop",30),"Nothing is matched without profiles; too little speech or no name teaches nothing");
                Check(store.Learn("Anna",Around(anna,.02),"Microphone","Laptop microphone",30)&&store.Learn("Ben",ben,"Microphone","Laptop microphone",30),"Named voices are learned");
                Check(store.Match(Around(anna,.04)) is {Name:"Anna"}&&store.Match(Around(ben,.04)) is {Name:"Ben"}&&store.Match(cleo)==null,"A known voice is matched, an unknown voice is not");
                double headsetToLaptop=SpeakerEmbedder.Cosine(annaHeadset,anna);Check(headsetToLaptop<VoiceProfiles.SameConditionAt&&headsetToLaptop>VoiceProfiles.SuggestAt-.05,"The synthetic headset print is a clearly different sound of the same person ("+headsetToLaptop.ToString("0.00")+")");
                Check(store.Learn("anna",annaHeadset,"Microphone","Headset",30)&&store.Profiles.Count==2&&store.Profiles.First(p=>p.Name=="Anna").Variants.Count==2,"The same person through another device is a second variant (names are not case sensitive)");
                Check(store.Match(Around(annaHeadset,.02)) is {Name:"Anna"},"The headset sound is recognized through its own variant");
                // 0.12.7: the same person saved twice (headset in one meeting, laptop in another) is merged into one person with both variants
                var merged=new VoiceProfiles(Path.Combine(Path.GetDirectoryName(vp)!,"merge-test.json"));merged.Learn("Eva",Around(anna,.02),"Microphone","Laptop microphone",30);merged.Learn("Eva headset",annaHeadset,"Microphone","Headset",30);merged.Learn("Ben",ben,"Microphone","Laptop microphone",30);
                Check(!merged.Merge("Eva","Eva")&&!merged.Merge("Nobody","Eva")&&merged.Merge("eva headset","Eva")&&merged.Profiles.Count==2&&merged.Profiles.Single(p=>p.Name=="Eva") is {} eva&&eva.Variants.Count==2&&eva.Segments.Count==2&&merged.Match(Around(annaHeadset,.02)) is {Name:"Eva"}&&merged.Match(Around(anna,.03)) is {Name:"Eva"},"Merging two profiles of one person keeps both sounds as variants; both are then recognised as that person");
                store.Learn("Anna",Around(anna,.02),"Microphone","Laptop microphone",20);var laptop=store.Profiles.First(p=>p.Name=="Anna").Variants.First(v=>v.Device=="Laptop microphone");
                Check(store.Profiles.First(p=>p.Name=="Anna").Variants.Count==2&&laptop.Updates==2&&laptop.Seconds>=50&&Math.Abs(SpeakerEmbedder.Cosine(laptop.Embedding,laptop.Embedding)-1)<1e-3,"A voice heard again in the same situation refines its variant and keeps unit length");
                for(int i=0;i<10;i++)store.Learn("Dora",Centre(),"Computer audio","Speakers",20);Check(store.Profiles.First(p=>p.Name=="Dora").Variants.Count<=VoiceProfiles.MaxVariants,"The number of variants per person is limited");
                store.Remove("Dora");store.Save();Check(File.Exists(vp)&&!File.Exists(vp+".tmp")&&File.ReadAllText(vp).Contains(VoiceProfiles.FormatName),"The profiles are saved as open JSON in one step");
                var again=VoiceProfiles.Load(vp);Check(again.Problem==null&&again.Profiles.Count==2&&again.Profiles.First(p=>p.Name=="Anna").Variants.Count==2&&again.Match(Around(anna,.04)) is {Name:"Anna"},"Saved profiles are read back and still match");
                Check(SpeakerNames.Label(0,new Dictionary<int,string>{[0]="Anna"},new HashSet<int>{0})=="Speaker 1"&&SpeakerNames.Label(0,new Dictionary<int,string>{[0]="Anna"},new HashSet<int>())=="Anna","A suggested name is not used in the transcript until it is confirmed");
                // a file that cannot be used is never overwritten
                string foreign="{\"Format\":\"tka-voice-profiles\",\"Version\":1,\"Model\":\"other-model\",\"Dimensions\":192,\"Profiles\":[]}";File.WriteAllText(vp,foreign);var wrong=VoiceProfiles.Load(vp);bool refused=false;try{wrong.Save();}catch(IOException){refused=true;}
                Check(wrong.Problem!=null&&wrong.Match(anna)==null&&!wrong.Learn("Anna",anna,"Microphone","x",30)&&refused&&File.ReadAllText(vp)==foreign,"Profiles of another model are not used and the file stays untouched");
                File.WriteAllText(vp,"{ broken");Check(VoiceProfiles.Load(vp).Problem!=null&&File.ReadAllText(vp)=="{ broken","A damaged file is reported and not overwritten");
            }finally{try{Directory.Delete(vf,true);}catch{}}
        }
        // speech samples (up to three MP3 clips per person) and measured voice characteristics
        {
            float[] Speech(double seconds,double level,double hz=150)=>Enumerable.Range(0,(int)(seconds*16000)).Select(i=>{double ph=2*Math.PI*hz*i/16000;return (float)(level*(Math.Sin(ph)+.5*Math.Sin(2*ph)+.25*Math.Sin(3*ph))*(.7+.3*Math.Sin(i*.0007)));}).ToArray();
            Check(VoiceSnippet.Choose(Speech(1.5,.2))==null&&VoiceSnippet.Choose(Speech(6,.0005))==null,"Segments that are too short or too quiet give no sample");
            var longClip=Speech(4,.001).Concat(Speech(10,.25)).Concat(Speech(4,.001)).ToArray();var chosen=VoiceSnippet.Choose(longClip);
            Check(chosen is {} c&&c.Clip.Length==8*16000&&c.Clip.Select(Math.Abs).Average()>.05,"A long segment gives the loud eight seconds, not the quiet edges");
            var shortClip=VoiceSnippet.Choose(Speech(3,.2));Check(shortClip is {} s&&s.Clip.Length>2.2*16000&&s.Clip.Length<3*16000&&shortClip.Value.Score<chosen!.Value.Score,"A short sample is used whole (without its edges) and scores lower than a long one");
            var wav=VoiceSnippet.Wav(shortClip!.Value.Clip);Check(wav.Length>=44+2*shortClip.Value.Clip.Length&&wav.Length<=64+2*shortClip.Value.Clip.Length&&System.Text.Encoding.ASCII.GetString(wav,0,4)=="RIFF","A clip can be turned into a small 16 kHz mono WAV");
            // voice characteristics: pitch of a synthetic voice, brightness, and nothing for noise
            var lowVoice=VoiceTraits.Measure([Speech(6,.2,110)]);var highVoice=VoiceTraits.Measure([Speech(6,.2,220)]);
            Check(lowVoice!=null&&highVoice!=null&&Math.Abs(lowVoice.PitchHz-110)<8&&Math.Abs(highVoice.PitchHz-220)<14&&lowVoice.PitchHz<highVoice.PitchHz&&lowVoice.LowHz<=lowVoice.PitchHz&&lowVoice.HighHz>=lowVoice.PitchHz&&lowVoice.BrightnessHz>150&&lowVoice.BrightnessHz<5000,$"The pitch of synthetic voices is measured ({lowVoice?.PitchHz} and {highVoice?.PitchHz} Hz)");
            var noiseRandom=new Random(9);Check(VoiceTraits.Measure([Enumerable.Range(0,96000).Select(_=>(float)((noiseRandom.NextDouble()-.5)*.2)).ToArray()])==null&&VoiceTraits.Measure([new float[64000]])==null,"Noise and silence have no pitch");
            Check(VoiceTraits.PitchLabel(100)=="low"&&VoiceTraits.PitchLabel(150)=="medium"&&VoiceTraits.PitchLabel(210)=="high"&&VoiceTraits.PaceLabel(90)=="slow"&&VoiceTraits.PaceLabel(140)=="average"&&VoiceTraits.PaceLabel(190)=="fast"&&VoiceTraits.BrightnessLabel(1200)=="warm"&&VoiceTraits.BrightnessLabel(3000)=="bright","Characteristics get plain labels");
            // 0.12.2: pauses, clarity and melody
            var paused=VoiceTraits.Measure([Enumerable.Range(0,6).SelectMany(k=>Speech(.8,.2,130).Concat(new float[8000])).Concat(Speech(.8,.2,130)).ToArray()]);
            var noiseSource=new Random(5);var noisy=VoiceTraits.Measure([Speech(6,.2,130).Select(x=>x+(float)((noiseSource.NextDouble()-.5)*.25)).ToArray()]);
            Check(lowVoice!.PauseShare>=0&&lowVoice.PauseShare<.05&&paused!=null&&paused.PauseShare>.2&&paused.PauseShare<.5,$"Pauses inside speech are measured (continuous {lowVoice.PauseShare:P0}, with half-second pauses {paused?.PauseShare:P0})");
            Check(noisy!=null&&lowVoice.ClarityDb>noisy.ClarityDb+3,$"A clean voice is clearer than the same voice with noise ({lowVoice.ClarityDb:0.0} dB / {noisy?.ClarityDb:0.0} dB)");
            var shaped=new VoiceTraits{PitchHz=118,PitchLowHz=95,PitchHighHz=150,BrightnessHz=1300};Check(Math.Abs(shaped.MelodySemitones-7.9)<.1&&shaped.Description()=="low · moderate · warm"&&shaped.Values().Count(v=>v!=null)==3&&VoiceTraits.Scales.Length==6&&VoiceTraits.Scales[0].Position(75)==0&&VoiceTraits.Scales[0].Position(300)==1&&Math.Abs(VoiceTraits.Scales[0].Position(150)-.5)<.001,"Melody in semitones, a short description and fixed scales (pitch logarithmic)");
            var oldTraits=System.Text.Json.JsonSerializer.Deserialize<VoiceTraits>("{\"PitchHz\":120,\"PitchLowHz\":100,\"PitchHighHz\":140,\"BrightnessHz\":1700,\"MeasuredSeconds\":30}")!;Check(oldTraits.HasVoice&&!oldTraits.HasExtras&&oldTraits.Values()[4]==null&&oldTraits.Texts()[5]==null,"Traits saved before 0.12.2 load without pauses and clarity (not measured yet)");
            oldTraits.AddExtras(lowVoice);Check(oldTraits.HasExtras&&Math.Abs(oldTraits.ClarityDb-lowVoice.ClarityDb)<.01&&oldTraits.PitchHz==120,"Pauses and clarity can be added later without changing the other traits");
            var traits=new VoiceTraits();traits.Add(lowVoice!);traits.Add(highVoice!);traits.AddSpeech(300,2,"German");traits.AddSpeech(100,1,"English");
            Check(traits.PitchHz>150&&traits.PitchHz<180&&traits.HasPace&&Math.Abs(traits.WordsPerMinute-133.3)<.5&&traits.Language=="German","Measurements are averaged over meetings (pitch, pace) and the main language is the most spoken one");
            string sf=Path.Combine(Path.GetTempPath(),"tka-samples-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(sf);var rnd=new Random(5);
            try{
                var store=new VoiceProfiles(Path.Combine(sf,"voice-profiles.json"));var clip=chosen!.Value.Clip;float[] Voice(){var v=new float[256];for(int i=0;i<256;i++)v[i]=(float)(rnd.NextDouble()-.5);return SpeakerEmbedder.Normalize(v);}
                store.Learn("Anna",Voice(),"Microphone","Headset",30);store.Learn("Ben",Voice(),"Microphone","Headset",30);var anna=store.Profiles.First(p=>p.Name=="Anna");
                Check(store.AddSamples("Nobody",[clip])==0&&store.AddSamples("Anna",[clip[..8000]])==0,"Samples are stored for a known person only, and only when they are long enough");
                Check(store.AddSamples("Anna",[clip,clip[..64000],clip[..48000],clip])==3&&store.SamplesOf(anna).Count==3&&Directory.GetFiles(store.SampleFolder,"*.mp3").Length==3,"At most three samples are kept per person, as MP3 files");
                long size=store.SamplesOf(anna).Sum(s=>new FileInfo(store.SamplePath(s)!).Length);Check(size>0&&size<3*8*16000*2/4,$"MP3 samples are small ({size/1024} KB for three)");
                Check(store.AddSamples("Anna",[clip])==0,"A person with three samples gets no more");
                using(var reader=new NAudio.Wave.Mp3FileReader(store.SamplePath(store.SamplesOf(anna)[0])!))Check(reader.TotalTime.TotalSeconds>7.5&&reader.TotalTime.TotalSeconds<8.6,"A stored sample plays back with its length ("+reader.TotalTime.TotalSeconds.ToString("0.0")+" s)");
                var decoded=VoiceProfiles.Decode(store.SamplePath(store.SamplesOf(anna)[0])!);Check(decoded is {Length:>110000 and <145000},"0.12.4: a stored sample is decoded with Media Foundation (not the ACM decoder that crashed the program) at 16 kHz ("+(decoded?.Length??0)+" samples)");
                store.AddTraits("Anna",lowVoice,300,2,"German");store.Save();var reloaded=VoiceProfiles.Load(store.FilePath);var annaAgain=reloaded.Profiles.First(p=>p.Name=="Anna");
                Check(annaAgain.Traits.HasExtras&&Math.Abs(annaAgain.Traits.ClarityDb-lowVoice.ClarityDb)<.01,"Pauses and clarity are saved with the person");
                Check(reloaded.SamplesOf(annaAgain).Count==3&&reloaded.SamplesOf(reloaded.Profiles.First(p=>p.Name=="Ben")).Count==0&&Math.Abs(annaAgain.Traits.PitchHz-lowVoice.PitchHz)<.01&&annaAgain.Traits.Language=="German"&&annaAgain.Traits.HasPace,"Samples and characteristics belong to the person after saving and loading");
                store.AddSamples("Ben",[clip]);store.Rename("Ben","anna");Check(store.Profiles.Count==1&&store.SamplesOf(store.Profiles[0]).Count==3&&Directory.GetFiles(store.SampleFolder).Length==3,"Merging two people keeps at most three samples and removes the files of the rest");
                store.Remove("Anna");Check(Directory.GetFiles(store.SampleFolder).Length==0,"Deleting a person deletes the sample files");
                store.Learn("Cleo",Voice(),"Microphone","x",30);store.AddSamples("Cleo",[clip]);store.Clear();Check(Directory.GetFiles(store.SampleFolder).Length==0&&store.Profiles.Count==0,"Deleting everyone deletes all samples");
            }finally{try{Directory.Delete(sf,true);}catch{}}
        }
        // models chosen for one file job do not touch the settings of the main window
        var original=new AppSettings();string before=JsonSerializer.Serialize(original);var job=FileTranscriptionWindow.Effective(original,"nemotron","Qwen3.5-9B-Q4_K_M.gguf");
        Check(job.Recognition.SelectedModel=="nemotron"&&job.Summary.Model=="Qwen3.5-9B-Q4_K_M.gguf"&&JsonSerializer.Serialize(original)==before&&original.Recognition.SelectedModel=="parakeet-ultra"&&original.Summary.Model==ModelStore.DefaultSummary,"The models of a file job are separate from the main window");
        Console.WriteLine("PASS: speaker filter bank, voice-print clustering, file transcription naming and transcript format");
    }

    // --speaker-test <voice-a.wav> <voice-b.wav>
    internal static async Task<int> Voices(string pathA,string pathB){
        if(!SpeakerEmbedder.Available){Console.Error.WriteLine("Speaker model missing: "+SpeakerEmbedder.ModelPath);return 3;}
        var audioA=Read(pathA);var audioB=Read(pathB);var partsA=Utterances(audioA);var partsB=Utterances(audioB);
        Check(partsA.Count>=3&&partsB.Count>=3,$"Each synthetic voice has at least three utterances ({partsA.Count}/{partsB.Count})");
        using var embedder=new SpeakerEmbedder();
        float[] E(float[] audio,(int Start,int End) p)=>embedder.Embed(audio.AsSpan(p.Start,p.End-p.Start))??throw new Exception("No voice print");
        var ea=partsA.Take(3).Select(p=>E(audioA,p)).ToArray();var eb=partsB.Take(3).Select(p=>E(audioB,p)).ToArray();
        Check(ea.All(x=>x.Length==256&&Math.Abs(SpeakerEmbedder.Cosine(x,x)-1)<1e-3),"Voice prints have 256 numbers and unit length");
        var within=new List<double>();var across=new List<double>();
        for(int i=0;i<3;i++)for(int j=0;j<3;j++){if(i<j){within.Add(SpeakerEmbedder.Cosine(ea[i],ea[j]));within.Add(SpeakerEmbedder.Cosine(eb[i],eb[j]));}across.Add(SpeakerEmbedder.Cosine(ea[i],eb[j]));}
        Check(within.Min()>across.Max()+.15,$"Same voice is clearly closer than different voices (same {within.Min():0.00}–{within.Max():0.00}, different {across.Min():0.00}–{across.Max():0.00})");
        Check(within.Min()>=SpeakerClusterer.Threshold&&across.Max()<SpeakerClusterer.Threshold,$"The threshold {SpeakerClusterer.Threshold} separates these voices");
        var order=ea.Zip(eb,(x,y)=>new[]{x,y}).SelectMany(x=>x).Select(x=>(x,4.0)).ToArray();
        var labels=SpeakerClusterer.Refine(order);Check(labels.Max()==1&&labels[0]==labels[2]&&labels[2]==labels[4]&&labels[1]==labels[3]&&labels[3]==labels[5]&&labels[0]!=labels[1],"Alternating voices are grouped into two speakers");
        // tracker end to end: audio frames on the computer-audio channel, finished segments announced afterwards
        using var tracker=new SpeakerTracker();var session=Guid.NewGuid();tracker.Register(session,0);var live=new Dictionary<long,int>();tracker.Labeled+=(s,stream,seg,spk)=>{lock(live)live[seg]=spk;};
        var timeline=new List<float>();var spans=new List<(double Start,double End,int Voice)>();
        for(int i=0;i<3;i++){foreach(var (audio,part,voice) in new[]{(audioA,partsA[i],0),(audioB,partsB[i],1)}){spans.Add((timeline.Count/16.0,(timeline.Count+part.End-part.Start)/16.0,voice));timeline.AddRange(audio.AsSpan(part.Start,part.End-part.Start).ToArray());timeline.AddRange(new float[8000]);}}
        var all2=timeline.ToArray();long seq=0;for(int i=0;i<all2.Length;i+=5120){var chunk=all2[i..Math.Min(i+5120,all2.Length)];tracker.Feed(session,new Frame(1,seq++,(long)(i/16000.0*1e9),chunk));}
        for(int i=0;i<spans.Count;i++)tracker.Submit(new TranscriptEvent(1,session,1,i,1,"final",spans[i].Start,spans[i].End,"segment "+i));
        var changes=await tracker.RefineAsync();var finalLabels=new Dictionary<long,int>(live);foreach(var change in changes)finalLabels[change.Segment]=change.Speaker;
        {var clips=tracker.Clips();Check(clips.Count==2&&clips.Values.All(l=>l.Count>=1&&l.Count<=3&&l.All(c=>c.Length>=2*16000&&c.Length<=8*16000))&&tracker.Snippets(0).Count>=1&&tracker.Snippets(0).Count<=3&&tracker.Snippets(5).Count==0,"Every speaker gets a clear speech sample of two to eight seconds ("+string.Join("/",clips.Select(p=>p.Key+":"+p.Value.Count))+")");}
        Check(finalLabels.Count==spans.Count&&tracker.SpeakerCount==2,$"The tracker labels every segment with two speakers ({finalLabels.Count}/{spans.Count}, {tracker.SpeakerCount})");
        for(int i=0;i<spans.Count;i++)for(int j=0;j<spans.Count;j++)Check((finalLabels[i]==finalLabels[j])==(spans[i].Voice==spans[j].Voice),"Segments of the same voice share a speaker, different voices do not");
        // both channels: voice A on the microphone, voice B and then A again on the computer audio -> A is the same speaker on both channels
        using var both=new SpeakerTracker();var session2=Guid.NewGuid();both.Register(session2,0);var channelOf=new Dictionary<(int,long),int>();both.Labeled+=(s,stream,seg,spk)=>{lock(channelOf)channelOf[(stream,seg)]=spk;};
        var micTimeline=new List<float>();var micSpans=new List<(double Start,double End)>();var speakerTimeline=new List<float>();var speakerSpans=new List<(double Start,double End)>();
        for(int i=0;i<3;i++){var a=partsA[i];var seg=audioA.AsSpan(a.Start,a.End-a.Start).ToArray();micSpans.Add((micTimeline.Count/16.0,(micTimeline.Count+seg.Length)/16.0));micTimeline.AddRange(seg);micTimeline.AddRange(new float[8000]);}
        for(int i=0;i<3;i++){var b=partsB[i];var seg=audioB.AsSpan(b.Start,b.End-b.Start).ToArray();speakerSpans.Add((speakerTimeline.Count/16.0,(speakerTimeline.Count+seg.Length)/16.0));speakerTimeline.AddRange(seg);speakerTimeline.AddRange(new float[8000]);}
        var back=partsA[0];var backSeg=audioA.AsSpan(back.Start,back.End-back.Start).ToArray();speakerSpans.Add((speakerTimeline.Count/16.0,(speakerTimeline.Count+backSeg.Length)/16.0));speakerTimeline.AddRange(backSeg);speakerTimeline.AddRange(new float[8000]);
        void FeedAll(int stream,float[] samples){long n=0;for(int i=0;i<samples.Length;i+=5120){var chunk=samples[i..Math.Min(i+5120,samples.Length)];both.Feed(session2,new Frame(stream,n++,(long)(i/16000.0*1e9),chunk));}}
        FeedAll(0,micTimeline.ToArray());FeedAll(1,speakerTimeline.ToArray());
        for(int i=0;i<micSpans.Count;i++)both.Submit(new TranscriptEvent(1,session2,0,i,1,"final",micSpans[i].Start,micSpans[i].End,"mic "+i));
        for(int i=0;i<speakerSpans.Count;i++)both.Submit(new TranscriptEvent(1,session2,1,i,1,"final",speakerSpans[i].Start,speakerSpans[i].End,"speaker "+i));
        var bothChanges=await both.RefineAsync();var bothLabels=new Dictionary<(int,long),int>(channelOf);foreach(var change in bothChanges)bothLabels[(change.Stream,change.Segment)]=change.Speaker;
        Check(bothLabels.Count==micSpans.Count+speakerSpans.Count&&both.SpeakerCount==2,$"Both channels are labelled with two speakers ({bothLabels.Count}, {both.SpeakerCount})");
        Check(bothLabels[(0,0)]==bothLabels[(0,2)]&&bothLabels[(0,0)]==bothLabels[(1,3)]&&bothLabels[(1,0)]!=bothLabels[(0,0)]&&bothLabels[(1,0)]==bothLabels[(1,2)],"The same voice is the same speaker on the microphone and on the computer audio");
        // paragraphs with several speakers are cut into blocks; paragraphs with one voice stay whole
        async Task<List<TranscriptEvent>> Paragraph(params (float[] Audio,(int Start,int End) Part,char Voice)[] pieces){
            using var splitter=new SpeakerTracker();var id=Guid.NewGuid();splitter.Register(id,0);var timeline=new List<float>();var words=new List<WordTime>();
            foreach(var (pieceAudio,part,voice) in pieces){double begin=timeline.Count/16.0;var seg=pieceAudio.AsSpan(part.Start,part.End-part.Start).ToArray();timeline.AddRange(seg);double length=seg.Length/16.0;for(int w=0;w<12;w++)words.Add(new(voice+""+w,begin+w*length/12,begin+(w+1)*length/12));timeline.AddRange(new float[4000]);}
            var all3=timeline.ToArray();long n=0;for(int i=0;i<all3.Length;i+=5120)splitter.Feed(id,new Frame(1,n++,(long)(i/16000.0*1e9),all3[i..Math.Min(i+5120,all3.Length)]));
            var emitted=new List<TranscriptEvent>();var paragraph=new TranscriptEvent(1,id,1,5,3,"final",words[0].startMs,words[^1].endMs,string.Join(" ",words.Select(w=>w.text)),timestampQuality:"model",words:words.ToArray());
            Check(splitter.TrySplit(paragraph,e=>{lock(emitted)emitted.Add(e);}),"A long paragraph with word times is taken over for speaker analysis");await splitter.RefineAsync();return emitted;
        }
        // sentences: each voice has two stretches of several seconds
        var a1=(partsA[0].Start,partsA[1].End);var a2=(partsA[2].Start,partsA[^1].End);var b1=(partsB[0].Start,partsB[1].End);var b2=(partsB[2].Start,partsB[^1].End);
        var watch=System.Diagnostics.Stopwatch.StartNew();var mixed=await Paragraph((audioA,a1,'A'),(audioB,b1,'B'));watch.Stop();double splitMs=watch.Elapsed.TotalMilliseconds;
        Check(mixed.Count==2&&mixed[0].words!.Count(w=>w.text[0]=='A')>=10&&mixed[1].words!.Count(w=>w.text[0]=='B')>=10&&mixed[0].segmentId==5&&mixed[1].segmentId>5,$"Two voices in one paragraph become two blocks at the change ({mixed.Count} blocks)");
        Check(mixed[0].text.StartsWith("A0")&&mixed[1].text.EndsWith("B11")&&mixed[0].endMs<=mixed[1].startMs&&mixed.All(e=>e.kind=="final"),"The blocks keep the words in order, with their own times");
        var oneA=await Paragraph((audioA,a1,'A'),(audioA,a2,'A'));var oneB=await Paragraph((audioB,b1,'B'),(audioB,b2,'B'));
        Check(oneA.Count==1&&oneA[0].words!.Length==24&&oneB.Count==1&&oneB[0].words!.Length==24,"A paragraph in one voice is not split (no false split on two sentences of the same voice)");
        var three=await Paragraph((audioA,a1,'A'),(audioB,b1,'B'),(audioA,a2,'A'));
        Check(three.Count==3,$"Voice A, then B, then A again gives three blocks ({three.Count})");
        double embedMs,fbankMs;{var windowAudio=audioA.AsSpan(partsA[0].Start,24000).ToArray();embedder.Embed(windowAudio);var timer=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<20;i++)embedder.Embed(windowAudio);embedMs=timer.Elapsed.TotalMilliseconds/20;timer.Restart();for(int i=0;i<20;i++)Fbank.Compute(windowAudio);fbankMs=timer.Elapsed.TotalMilliseconds/20;}
        Console.WriteLine(JsonSerializer.Serialize(new{test="speaker_voice_prints_synthetic_voices_not_real_meetings",embeddingMsPer1500msWindow=Math.Round(embedMs,1),filterBankMsPer1500msWindow=Math.Round(fbankMs,1),logicalProcessors=Environment.ProcessorCount,twoVoiceParagraphSecondsAudio=Math.Round((a1.End-a1.Start+b1.End-b1.Start)/16000.0,1),analysisMsWithModelLoad=Math.Round(splitMs),model=SpeakerEmbedder.ModelFile,threshold=SpeakerClusterer.Threshold,sameVoice=new{min=Math.Round(within.Min(),3),max=Math.Round(within.Max(),3)},differentVoices=new{min=Math.Round(across.Min(),3),max=Math.Round(across.Max(),3)},segments=spans.Count,liveLabelsAgreeWithFinal=live.Count(p=>finalLabels[p.Key]==p.Value)}));
        return 0;
    }

    // --file-test <voice-a.wav> <voice-b.wav>: real recognition of a file with two voices (WAV) and of an MP3, labels on and off.
    internal static async Task<int> Files(string pathA,string pathB){
        string folder=Path.Combine(Path.GetTempPath(),"tka-file-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            var settings=new AppSettings{DataFolder=folder};var messages=new List<string>();
            string mixed=Path.Combine(folder,"two voices.wav");var audio=Read(pathB).Concat(new float[24000]).Concat(Read(pathA)).ToArray();
            using(var writer=new WaveFileWriter(mixed,new WaveFormat(16000,16,1)))writer.WriteSamples(audio,0,audio.Length);
            var transcriber=new FileTranscriber(settings,m=>{messages.Add(m);Console.Error.WriteLine(m);});var progress=new List<double>();
            var result=await transcriber.Run(mixed,new(true,false),progress.Add,CancellationToken.None);
            string text=File.ReadAllText(result.TranscriptPath);
            Check(File.Exists(result.TranscriptPath)&&Path.GetDirectoryName(result.TranscriptPath)==result.Folder&&Path.GetFileName(result.Folder).Contains("two-voices"),"The transcript lies in a folder of its own named like a recording");
            Check(text.StartsWith(SpeakerNotice.Text+"\n\nSource: two voices.wav")&&text.Contains("[00:00:0")&&text.Contains("budget",StringComparison.OrdinalIgnoreCase),"The English voice is transcribed with a time stamp");
            Check(text.Contains(" Speaker 1")&&text.Contains(" Speaker 2")&&result.Speakers==2,$"Two voices become two speakers (speakers={result.Speakers})");
            Check(progress.Count>0&&progress.Max()>=.99&&result.Duration.TotalSeconds>40,"Progress reaches 100 % and the duration is known");
            // an MP3 (video/audio containers go through the same decoder) without speaker labels
            string mp3=Path.Combine(folder,"english only.mp3");string english=Path.Combine(folder,"english.wav");var englishAudio=Read(pathB);using(var writer=new WaveFileWriter(english,new WaveFormat(16000,16,1)))writer.WriteSamples(englishAudio,0,englishAudio.Length);
            await SessionFiles.EncodeMp3(english,mp3);
            var second=await new FileTranscriber(settings,m=>Console.Error.WriteLine(m)).Run(mp3,new(false,false),_=>{},CancellationToken.None);
            string plain=File.ReadAllText(second.TranscriptPath);Check(plain.Contains("budget",StringComparison.OrdinalIgnoreCase)&&!plain.Contains("Speaker"),"An MP3 is transcribed without speaker labels when they are off");
            Check(second.Folder!=result.Folder&&Directory.GetDirectories(folder).Length==2,"Every file has its own folder");
            // cancelling stops quickly and leaves no unfinished transcript behind
            using var cancel=new CancellationTokenSource();cancel.CancelAfter(TimeSpan.FromMilliseconds(800));var started=DateTime.UtcNow;bool cancelled=false;
            try{await new FileTranscriber(settings,_=>{}).Run(mixed,new(true,false),_=>{},cancel.Token);}catch(OperationCanceledException){cancelled=true;}
            Check(cancelled&&(DateTime.UtcNow-started).TotalSeconds<40,"Cancelling ends the transcription");
            Console.WriteLine(JsonSerializer.Serialize(new{test="file_transcription_synthetic_voices",model=Models.Name(settings.Recognition.SelectedModel),durationSeconds=Math.Round(result.Duration.TotalSeconds,1),speakers=result.Speakers,transcriptChars=text.Length}));
            return 0;
        }finally{try{Directory.Delete(folder,true);}catch{}}
    }
}
