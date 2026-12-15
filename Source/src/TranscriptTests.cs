namespace TkaScribe;

// What the copied text, the saved text file and the summary contain. The expectations were recorded from the code before the Transcript
// module existed (2026-12-09) and checked against it in the window; they must not change without a decision about the behaviour.
internal static class TranscriptTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static readonly DateTimeOffset Start=new(new DateTime(2026,12,9,10,0,0,DateTimeKind.Local));
    static string Line(params string[] parts)=>string.Join(Environment.NewLine,parts);
    static readonly string Gap=Environment.NewLine+Environment.NewLine;
    // Two sessions of one meeting (a pause in between), a running and an empty paragraph, a recording note and a status; delivered out of order.
    internal static TranscriptEvent[] Events(Guid first,Guid second)=>[
        new(1,second,0,1,1,"final",0,3000,"After the pause."),
        new(1,first,1,2,1,"partial",8000,9000,"Still speaking"),
        new(1,first,0,1,1,"final",2000,5000,"We meet Kaiyuan."),
        new(1,first,2,3,1,"final",20000,21000,"Recording note · paused"),
        new(1,first,0,4,1,"final",30000,31000,"   ")];
    internal static DateTimeOffset SecondStart=>Start.AddMinutes(5);
    // Added before Start, during the recording (exactly at the time of a paragraph) and after Stop.
    internal static void Add(AdditionalInfo info){
        info.AddText("Agenda").Added=Start.AddMinutes(-1);
        var shot=info.AddPng([1,2,3]);shot.State="done";shot.Recognized="Kaiyuan Zhang\nProcurement";shot.Added=Start.AddSeconds(8);
        info.AddText("Offer #4711").Added=Start.AddHours(2);
    }
    // 0.15.1.4 (user decision 2026-12-14): every added block carries a note that it was not spoken and where it comes from.
    static string Entry(string time,string kind,params string[] text)=>Line([AdditionalInfo.Separator,$"[{time}] {AdditionalInfo.Title} · {kind}",kind.StartsWith("SCREENSHOT")?"(Not spoken: text recognized in a screenshot that was added as additional material at this time.)":"(Not spoken: text that was added as additional material at this time.)",..text,AdditionalInfo.Separator]);
    internal static string Copied(AdditionalInfo info)=>string.Join(Gap,[
        Entry("09:59:00",$"TEXT {info.Items[0].Number}","Agenda"),
        "[10:00:02] Microphone\nWe meet Kaiyuan.",
        "[10:00:08] Computer audio\nStill speaking",
        Entry("10:00:08",$"SCREENSHOT {info.Items[1].Number} (OCR) · {AdditionalInfo.Folder}\\{info.Items[1].ImageName}","Kaiyuan Zhang","Procurement"),
        "[10:00:20] Recording note\nRecording note · paused",
        "[10:05:00] Microphone\nAfter the pause.",
        Entry("12:00:00",$"TEXT {info.Items[2].Number}","Offer #4711")]);
    internal static void CheckSaved(IReadOnlyList<RecordedText> saved,AdditionalInfo info){
        Check(string.Join(Gap,saved.OrderBy(e=>e.Start).Select(e=>e.Block))==Copied(info),"The saved transcript has the same content in the same order as the copy");
        Check(saved.Count(e=>e.Added)==3&&saved.Where(e=>!e.Added).All(e=>e.Source.Length>0),"Only additional information is marked as added");
    }
    internal static void CheckEvidence(IReadOnlyList<SummaryEvidence> evidence,Guid first,Guid second){
        SummaryEvidence[] expected=[
            new($"{first}:Microphone:1",Start.AddSeconds(2),Start.AddSeconds(5),"We meet Kaiyuan."),
            new($"{first}:Computer audio:2",Start.AddSeconds(8),Start.AddSeconds(9),"Still speaking"),
            new($"{first}:Recording note:3",Start.AddSeconds(20),Start.AddSeconds(21),"Recording note · paused"),
            new($"{second}:Microphone:1",SecondStart,SecondStart.AddSeconds(3),"After the pause.")];
        Check(evidence.SequenceEqual(expected),"The summary gets the spoken paragraphs and notes, session by session, without additional information");
    }
    internal static void Unit(){
        Guid first=Guid.NewGuid(),second=Guid.NewGuid(),earlier=Guid.NewGuid();var segments=new Segments();
        segments.Apply(new(1,earlier,0,1,1,"final",0,1000,"Earlier recording."));foreach(var e in Events(first,second).OrderBy(e=>e.sessionId==second))segments.Apply(e);
        var transcript=new Transcript(segments,id=>id==first?Start:id==second?SecondStart:Start.AddDays(-1),e=>e.streamId switch{0=>"Microphone",1=>"Computer audio",_=>"Recording note"});
        var info=new AdditionalInfo();Add(info);var meeting=new HashSet<Guid>{first,second};
        string copied=transcript.Copy(meeting,info.Items);Check(copied==Copied(info),"Copied transcript differs:\n"+copied);
        Check(transcript.Copy(null,[])=="[10:00:00] Microphone\nEarlier recording."+Gap+transcript.Copy(meeting,[]),"The copy of the whole window starts with earlier recordings");
        CheckSaved(transcript.Entries(meeting,info.Items),info);CheckEvidence(transcript.Evidence(meeting),first,second);
        Check(transcript.Copy(new HashSet<Guid>(),[])==""&&transcript.Evidence(new HashSet<Guid>()).Count==0,"A meeting without text gives empty outputs");
        Console.WriteLine("PASS: transcript content: copy, saved file and summary input");
    }
}
internal sealed partial class MainWindow
{
    // UI test: the window's own copy, text file and summary input (TranscriptTests holds the expectations).
    internal async Task CheckTranscriptOutputs(){
        async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
        Guid first=Guid.NewGuid(),second=Guid.NewGuid(),earlier=Guid.NewGuid();var sessions=savedSessions.ToArray();savedSessions.Clear();
        try{
            epochs[first]=TranscriptTests.Start;epochs[second]=TranscriptTests.SecondStart;epochs[earlier]=TranscriptTests.Start.AddDays(-1);savedSessions.Add(first);savedSessions.Add(second);
            Apply(new(1,earlier,0,1,1,"final",0,1000,"Earlier recording."));foreach(var e in TranscriptTests.Events(first,second).OrderBy(e=>e.sessionId==second))Apply(e);
            addInfoMeetingForTest=true;TranscriptTests.Add(addInfo);await Settle();
            string own=Text(true),all=Text();if(own!=TranscriptTests.Copied(addInfo))throw new Exception("Copied transcript differs:\n"+own);
            if(own.Contains("Earlier recording.")||!all.Contains("Earlier recording."))throw new Exception("The copy of the whole window includes earlier recordings, the copy of the meeting does not");
            TranscriptTests.CheckSaved(ArchiveText(),addInfo);TranscriptTests.CheckEvidence(SummarySnapshot(),first,second);
        }finally{savedSessions.Clear();savedSessions.UnionWith(sessions);addInfoMeetingForTest=false;ForgetAddInfoMarks(true);addInfo.Clear();await Settle();}
        Console.WriteLine("PASS: copied transcript, saved transcript and summary input agree");
    }
}
