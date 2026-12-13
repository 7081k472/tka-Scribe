namespace TkaScribe;
// Fixed notice above every saved transcript, translation and summary (user decision 2026-11-29): speaker recognition is experimental, and any
// later analysis of the text must assume that the speakers were not recognized perfectly. The same rule goes to the summary model.
internal static class SpeakerNotice
{
    internal const string Text=
        "Hinweis: Die Sprecherzuordnung in diesem Text ist experimentell. Sie kann falsch sein und darf bei einer späteren Auswertung nicht als gesichert gelten; jede Auswertung auf Basis dieses Texts muss davon ausgehen, dass die Sprecher nicht fehlerfrei erkannt wurden.\n"+
        "Note: The speaker attribution in this text is experimental. It may be wrong and must not be taken as established in any later analysis; every analysis based on this text must assume that the speakers were not recognized perfectly.";
    // Rule for the summary model (system prompt).
    internal const string ForModel=" Speaker labels (Speaker n or names) come from an experimental automatic speaker recognition and may be wrong: never present who said what as established fact, and when you attribute a statement to a speaker, keep in mind that the attribution is uncertain.";
    // The notice, an empty line, then the text; an empty text stays empty (a part that has nothing yet).
    internal static string Prepend(string text)=>string.IsNullOrEmpty(text)?text:Text+"\n\n"+text;
    internal static bool Starts(string text)=>text.StartsWith(Text,StringComparison.Ordinal);
}
