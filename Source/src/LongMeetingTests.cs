using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;
namespace TkaScribe;

// 0.15.6.1: long meetings (transcript in sections, sentence ends of the computer audio, numbers about a busy window) and PCs that lack something
// (MP3 encoder of Windows, AVX2).
internal static class LongMeetingTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
    internal static void Unit(){Pause();Windows();Stalls();Encoder();Processor();}

    // Computer audio stops without a further packet: the waiting audio goes on, once, and the timeline stays exactly as it was.
    static void Pause(){
        var frames=new System.Collections.Concurrent.ConcurrentQueue<Frame>();var microphone=new System.Collections.Concurrent.ConcurrentQueue<Frame>();
        using var loopback=new Capture(1,true,frames.Enqueue,_=>{},"no-such-device");using var other=new Capture(0,false,microphone.Enqueue,_=>{},"no-such-device");loopback.Start();other.Start();
        long qpc=10_000_000,position=0;void Play(int packets){for(int i=0;i<packets;i++){var samples=Enumerable.Repeat(.1f,160).ToArray();loopback.PacketForTest(samples,position,qpc);other.PacketForTest(samples,position,qpc);position+=160;qpc+=100_000;}}
        bool Wait(Func<bool> done){var w=Stopwatch.StartNew();while(!done()&&w.ElapsedMilliseconds<6000)Thread.Sleep(20);return done();}
        int Pauses()=>frames.Count(f=>f.Pause);int Samples()=>frames.Sum(f=>f.Samples.Length);
        Play(100);Check(Wait(()=>Pauses()==1),"Computer audio that stops is finished without waiting for the next sound");
        var pause=frames.Last(f=>f.Pause);int first=Samples();long begin=frames.First().StartNs;
        Check(first>=16000-64&&first<=16000&&pause.Samples.Length==0&&!pause.Reset&&Math.Abs(pause.StartNs-begin-first/16000.0*1e9)<2,$"Everything that was heard goes on before the pause ({first} of 16000 samples)");
        Thread.Sleep(Capture.SilenceMs+300);Check(Pauses()==1&&microphone.All(f=>!f.Pause),"One silence is one pause; the microphone, which always delivers, has none");
        // half a second of silence in the device counter: filled up, no new timeline
        position+=8000;qpc+=5_000_000;Play(100);Check(Wait(()=>Pauses()==2),"The next sentence is finished as well");
        var next=frames.Skip(frames.TakeWhile(f=>!f.Pause).Count()+1).First();
        Check(next.StartNs==pause.StartNs&&!next.Reset&&Samples() is >=40000-64 and <=40000,$"The audio after the pause continues the timeline without a gap or an overlap ({Samples()} of 40000 samples)");
        // more than a second: a new timeline as before
        position+=48000;qpc+=30_000_000;Play(20);Check(Wait(()=>frames.Any(f=>f.Reset)),"A long silence starts the timeline at the right time as before");
        double at=(frames.First(f=>f.Reset).StartNs-begin)/1e9;Check(Math.Abs(at-5.5)<.02,$"Audio after the silence has its own time ({at:F2} s)");
    }
    static void Windows(){
        int calls=0;var events=new List<TranscriptEvent>();var window=new ParakeetWindow(Guid.NewGuid(),1,0,new ParakeetOptions(),a=>{calls++;return [(100,400,"end.")];},events.Add);
        window.Push(new float[16000]);Check(calls==0&&!window.Finished,"A short sentence waits for more audio");window.Finish();Check(events.Count==1&&window.Finished,"A pause finishes it");
        using var spool=new RecognitionSpool();spool.Enqueue(new(1,1,5,[],Pause:true));spool.Enqueue(new(1,2,6,[.5f]));
        Check(spool.TryDequeue(out var a)&&a!.Pause&&!a.Finish&&spool.TryDequeue(out var b)&&!b!.Pause&&b.Samples[0]==.5f,"The disk queue keeps the pause");
        using var memory=new MemoryStream();using(var writer=new BinaryWriter(memory,System.Text.Encoding.UTF8,true))Engine.Write(writer,new(1,1,5,[],Pause:true));Check(BitConverter.ToInt32(memory.ToArray(),20)==4,"The recognizer gets the pause as a flag of its own");
    }
    static void Stalls(){
        var stalls=new UiStalls();UiStalls.Minute? minute=null;double now=100;int ticks=0;
        while(minute==null&&ticks++<2000){now+=ticks==50?1.6:ticks==80?.4:.1;minute=stalls.Feed(now,321);}
        Check(minute is {stalls:2,paragraphs:321,kind:"window"}&&Math.Abs(minute.longestMs-1500)<2&&Math.Abs(minute.lateMs-1800)<5,"A minute of the session log says how often and how long the window was busy");
        stalls.Reset();Check(stalls.Feed(now+500,1)==null&&stalls.Feed(now+500.1,1)==null,"The time between two recordings does not count");
        var line=System.Text.Json.JsonSerializer.SerializeToElement(minute);Check(line.EnumerateObject().Count(p=>p.Value.ValueKind==System.Text.Json.JsonValueKind.String)==2,"Apart from the kind and the time the line has only numbers");
    }
    static void Encoder(){
        if(ScreenVideo.FindEncoder()==null){Console.WriteLine("SKIP: FFmpeg is not here; MP3 without the encoder of Windows is checked in the built app");return;}
        string folder=Path.Combine(Path.GetTempPath(),"tka-mp3-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);bool before=Mp3.WithoutWindows.Value;
        try{
            string wave=Path.Combine(folder,"a.work.wav"),target=Path.Combine(folder,"a.partial.mp3");
            using(var writer=new NAudio.Wave.WaveFileWriter(wave,new NAudio.Wave.WaveFormat(16000,16,2)))for(int i=0;i<48000;i++){writer.WriteSample((float)(.3*Math.Sin(i*2*Math.PI*440/16000)));writer.WriteSample(0);}
            Mp3.WithoutWindows.Value=true;SessionFiles.EncodeMp3(wave,target).GetAwaiter().GetResult();Mp3.WithoutWindows.Value=before;
            using(var reader=new NAudio.Wave.MediaFoundationReader(target))Check(reader.WaveFormat.SampleRate==48000&&reader.WaveFormat.Channels==2&&Math.Abs(reader.TotalTime.TotalSeconds-3)<.12,$"Without the MP3 encoder of Windows the recording still becomes an MP3 of the same format ({reader.TotalTime.TotalSeconds:F2} s)");
            string sample=Path.Combine(folder,"voice.mp3");var clip=Enumerable.Range(0,32000).Select(i=>(float)(.3*Math.Sin(i*2*Math.PI*300/16000))).ToArray();
            Mp3.WithoutWindows.Value=true;VoiceSnippet.EncodeMp3(clip,sample);using(var stream=Mp3.Open(sample)){var bytes=new byte[200_000];int count=0,n;while((n=stream.Read(bytes,count,bytes.Length-count))>0)count+=n;Check(stream.WaveFormat.SampleRate==16000&&Math.Abs(count/32000.0-2)<.1,$"Voice samples are written and read as well ({count/32000.0:F2} s)");}
            string missing=Path.Combine(folder,"none.wav"),none=Path.Combine(folder,"none.mp3");bool failed=false;try{Mp3.Encode(missing,none,48000,2,128000);}catch(Exception){failed=true;}Check(failed&&!File.Exists(none),"What cannot be encoded at all is reported and leaves no empty file");
        }finally{Mp3.WithoutWindows.Value=before;try{Directory.Delete(folder,true);}catch(Exception fault){Faults.Note("test folder",fault);}}
    }
    static void Processor(){
        foreach(string id in new[]{"parakeet-ultra","parakeet","nemotron"})Check(Acceleration.MissingInstructions(id,false) is {} text&&text.Contains("AVX2")&&Acceleration.MissingInstructions(id,true)==null,Models.Name(id)+" says that the processor lacks AVX2 instead of ending without a reason");
        Check(new[]{"whisper","cohere-2","qwen3-asr",TinyAsr.Id}.All(id=>Acceleration.MissingInstructions(id,false)==null),"The other models also run without AVX2");
    }
}
internal sealed partial class MainWindow
{
    // --ui-test long-transcript: a meeting of several hours. A new paragraph must not cost more at the end than at the beginning.
    internal async Task CheckLongTranscript(){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        async Task Settle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);}
        var id=Guid.NewGuid();string text=string.Concat(Enumerable.Repeat("A sentence of an ordinary length with nothing special in it. ",7)).Trim();long revision=0;
        void Add(int i,double? at=null)=>Apply(new(1,id,i%2,i,1,"final",at??i*1000,(at??i*1000)+900,text));
        async Task<double> Cost(int from){var times=new List<double>();for(int i=from;i<from+9;i++){var w=Stopwatch.StartNew();Add(i);await Settle();Apply(new(1,id,i%2,i,2+(int)revision++,"final",i*1000,i*1000+900,text+" More."));await Settle();times.Add(w.Elapsed.TotalMilliseconds);}times.Sort();return times[times.Count/2];}
        for(int i=0;i<30;i++)Add(i);await Settle();double early=await Cost(30);
        for(int i=39;i<800;i++)Add(i);await Settle();double late=await Cost(800);
        Console.WriteLine($"INFO: a new and a changed paragraph take {early:F0} ms at 30 paragraphs and {late:F0} ms at 800");
        Require(late<early*3+150,"A new paragraph takes no longer at the end of a long meeting than at its beginning");
        Require(rows.Count==809&&TranscriptRows.Count()==809&&sections.Count>=20&&sections.All(s=>s.Group.Rows.Count is >0 and <=SectionRows)&&document.Document.Blocks.Count==sections.Count,$"809 paragraphs stand in {sections.Count} sections");
        double Top(int i)=>rows[(id,i%2,i)].Body.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        Require(Math.Abs(Top(SectionRows)-Top(SectionRows-1)-(Top(2*SectionRows+1)-Top(2*SectionRows)))<1,$"The border between two sections cannot be seen ({Top(SectionRows)-Top(SectionRows-1):F1} and {Top(2*SectionRows+1)-Top(2*SectionRows):F1} px from one paragraph to the next)");
        string Words(int from,int to)=>string.Join(Environment.NewLine+Environment.NewLine,Enumerable.Range(from,to-from+1).Select(i=>rows[(id,i%2,i)].Body.Text));
        foreach(var (from,to) in new[]{(SectionRows-2,SectionRows+2),(10,3*SectionRows+5)}){
            document.Selection.Select(rows[(id,from%2,from)].Body.ContentStart,rows[(id,to%2,to)].Body.ContentEnd);Require(SelectedText()==Words(from,to),$"A selection over the border of sections copies every paragraph (from {from} to {to})");}
        document.Selection.Select(document.Document.ContentEnd,document.Document.ContentEnd);
        bool Ordered()=>TranscriptRows.Where(r=>!addInfoMarks.ContainsValue(r)).SequenceEqual(segments.Ordered.Select(e=>tlines[(e.sessionId,e.streamId,e.segmentId)].Row));
        for(int i=0;i<SectionRows+10;i++)Add(2000+i,59_001+i);await Settle();
        Require(Ordered()&&sections.All(s=>s.Group.Rows.Count<2*SectionRows)&&TranscriptRows.Count()==809+SectionRows+10,"Paragraphs that arrive late stand at their time; a section that grows too long is divided");
        try{
            var note=addInfo.AddText("Border note");note.Added=currentStart.AddMilliseconds((3*SectionRows-1)*1000+500);addInfoMeetingForTest=true;UpdateAddInfoMarks(true);await Settle();
            var order=TranscriptRows.ToList();int mark=order.IndexOf(addInfoMarks[note]),before=order.IndexOf(tlines[(id,(3*SectionRows-1)%2,3*SectionRows-1)].Row);
            Require(mark==before+1&&Ordered(),"The box of an entry sits between two paragraphs, also at the border of sections");
            Add(3000,(3*SectionRows-1)*1000+200);await Settle();order=TranscriptRows.ToList();Require(order.IndexOf(tlines[(id,0,3000)].Row)<order.IndexOf(addInfoMarks[note])&&Ordered(),"Speech that is recognized later but began before the entry stands above its box");
        }finally{addInfoMeetingForTest=false;ForgetAddInfoMarks(true);addInfo.Clear();await Settle();}
        translationOpen=true;ApplyTranslationLayout();Add(4000,900_000);bool open=sections.All(s=>s.Table.Columns[1].Width==new GridLength(1,GridUnitType.Star));await Settle();open&=sections.All(s=>s.Table.Columns[1].Width.IsStar&&s.Table.Columns[1].Width.Value==1);
        translationOpen=false;ApplyTranslationLayout();await Settle();Require(open&&sections.All(s=>s.Table.Columns[1].Width.Value==0),"The translation column opens and closes in every section");
        await ClearAll();Require(sections.Count==1&&!TranscriptRows.Any()&&document.Document.Blocks.Count==1,"Clear all leaves one empty section");
    }
}
