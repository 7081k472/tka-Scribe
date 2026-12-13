namespace TkaScribe;

// What a transcript contains and in which order: the spoken paragraphs and recording notes that have text, and the additional information
// at its time. The copied text, the saved text file and the summary input all come from here, so a new rule is made in one place.
// No window needed (tests: TranscriptTests). startOf gives the start of a session, sourceOf the label of a paragraph (with speaker name).
internal sealed class Transcript(Segments segments,Func<Guid,DateTimeOffset> startOf,Func<TranscriptEvent,string> sourceOf)
{
    internal DateTimeOffset At(Guid session,double milliseconds)=>startOf(session).ToLocalTime().AddMilliseconds(milliseconds);
    // sessions: the sessions of one meeting; null: everything in the window, also earlier recordings.
    IEnumerable<TranscriptEvent> Spoken(IReadOnlySet<Guid>? sessions)=>segments.Ordered.Where(e=>(sessions==null||sessions.Contains(e.sessionId))&&(e.kind is "partial" or "final")&&!string.IsNullOrWhiteSpace(e.text));
    // All entries by time; at the same time the spoken paragraph comes first.
    internal IReadOnlyList<RecordedText> Entries(IReadOnlySet<Guid>? sessions,IEnumerable<AddInfoItem> info)=>
        Spoken(sessions).Select(e=>new RecordedText(At(e.sessionId,e.startMs),sourceOf(e),e.text))
            .Concat(info.Select(i=>new RecordedText(i.Added,"",AdditionalInfo.Entry(i),true))).OrderBy(e=>e.Start).ToArray();
    internal string Copy(IReadOnlySet<Guid>? sessions,IEnumerable<AddInfoItem> info)=>string.Join(Environment.NewLine+Environment.NewLine,Entries(sessions,info).Select(e=>e.Block));
    // The spoken part as evidence for the summary; additional information reaches it as separate evidence (MainWindow.AddInfoEvidence).
    internal List<SummaryEvidence> Evidence(IReadOnlySet<Guid> sessions)=>Spoken(sessions).Select(e=>new SummaryEvidence(
        $"{e.sessionId}:{(e.streamId==0?"Microphone":e.streamId==1?"Computer audio":"Recording note")}:{e.segmentId}",At(e.sessionId,e.startMs),At(e.sessionId,e.endMs),e.text)).ToList();
}
