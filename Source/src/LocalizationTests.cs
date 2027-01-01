using System.Windows.Controls;
namespace TkaScribe;
// 0.15.0.1: program language German. Texts, combined texts and interpolated texts translate; values and content stay.
internal static class LocalizationTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        try{
            Localization.Set(Localization.German);
            Check(Localization.LoadError==null,"German texts load: "+Localization.LoadError);Check(Localization.IsGerman&&Localization.T("Start recording")=="Aufnahme starten"&&Localization.T("Settings")=="Einstellungen","Plain texts are shown in German");
            Check(Localization.T("Screen images off")=="Bildschirmbilder aus"&&Localization.T("Recording · Parakeet Ultra · Automatic language detection")=="Aufnahme · Parakeet Ultra · Automatische Spracherkennung",$"Combined texts are translated part by part, names stay ({Localization.T("Recording · Parakeet Ultra · Automatic language detection")})");
            Check(Localization.T("Screen 2 · click to record images of this display (interval and quality in Settings)")=="Bildschirm 2 · klicken, um Bilder dieses Bildschirms aufzunehmen (Intervall und Qualität in den Einstellungen)",$"Interpolated texts keep their values ({Localization.T("Screen 2 · click to record images of this display (interval and quality in Settings)")})");
            // 0.15.4.2: decimal comma in sizes, also inside combined texts and back again; versions and names keep their dots
        foreach(var (en,de) in new[]{("Models on this PC: 18.3 GB · free on the drive: 101.4 GB","Modelle auf diesem PC: 18,3 GB · frei auf dem Laufwerk: 101,4 GB"),("2.4 GB","2,4 GB"),("Qwen3.5 2B","Qwen3.5 2B"),("v0.15.4.2","v0.15.4.2")})
            Check(Localization.T(en)==de&&Localization.T(de)==de&&Localization.Original(de)==en,$"Sizes in German: {en} -> {Localization.T(en)} -> {Localization.Original(de)}");
        Check(Localization.T("Use")=="Verwenden","The button of a model says Verwenden");
            Check(Localization.T("We met Kaiyuan on Friday")=="We met Kaiyuan on Friday","Unknown text stays as it is");
            Check(Localization.T("Click or press 1–6 · 0 pastes the text · ✕ or Esc cancels")=="Klicken oder 1–6 drücken · 0 fügt den Text ein · ✕ oder Esc bricht ab"&&Localization.T("Start with Windows · current user, this PC (default: off)").StartsWith("Mit Windows starten"),$"0.15.0.2: a pattern value may hold \" · \" and the dictation hint keeps its word order ({Localization.T("Start with Windows · current user, this PC (default: off)")})");
            Check(Localization.Original("Aufnahme starten")=="Start recording","The English original of a shown text can be found");
            // 0.15.1.3 (user report 2026-12-14: English fragments in the German view)
            Check(Localization.T("Settings › Models › Translation")=="Einstellungen › Modelle › Übersetzung"&&Localization.T("· loading")=="· wird geladen"&&Localization.T("Show the help note: Übersetzung")=="Hilfenotiz anzeigen: Übersetzung"&&Localization.T("Medium · 4 threads")!.EndsWith("4 Threads")&&Localization.T("Paused: resume or stop; the topic stays as it is")=="Pausiert: fortsetzen oder beenden; der Themenzusatz bleibt unverändert",$"Paths with ›, states after a name, prefixes with a colon, thread counts and pause hints are German ({Localization.T("Medium · 4 threads")})");
            string joined=Localization.T("25 European languages, including English and German. Local window-based recognition; this runtime cannot stream Parakeet natively. Glossary hints are not applied. Parakeet Ultra is Moondream's post-trained Parakeet v3 and shares these window settings with Parakeet TDT v3.");
            Check(joined.StartsWith("25 europäische Sprachen")&&joined.EndsWith("mit Parakeet TDT v3."),"Two known sentences joined by the code are both translated: "+joined);
            // 0.15.2.2 (user report 2026-12-23): texts outside the windows (dialogs, tray menu, taskbar list) are German too
            foreach(string outside in new[]{"Delete Whisper Base (57 MB) from the models folder?\n\nFiles shared with another installed model stay. You can download it again later.","Delete Whisper Base (57 MB) from the models folder?\n\nYou can download it again later.","Delete model","Speaker profiles","Audio and video files","All files","Choose audio or video files","Folder for the transcripts","The update could not be installed:","The previous version stays in place and starts again.","tka-Scribe update","Open tka-Scribe","Start recording","Start recording with Screens","Start recording with Screens and Summary","Toggle Screens","Pause / resume","Stop recording","Dictation History …","Fully quit application","Ready","Recording","Paused"}){
                Localization.MissingParts.Clear();Check(Localization.T(outside)!=outside&&Localization.MissingParts.Count==0,"German text for: "+outside+" -> "+Localization.T(outside));}
            var text=new TextBlock{Text="Start recording"};var keep=Localization.Keep(new TextBlock{Text="Settings"});
            var panel=new StackPanel();panel.Children.Add(text);panel.Children.Add(keep);
            Localization.ApplyTree(panel);Check(text.Text=="Aufnahme starten"&&keep.Text=="Settings","Shown texts change; content marked Keep does not");
            Localization.Set(Localization.English);Localization.ApplyTree(panel);Check(!Localization.IsGerman&&text.Text=="Start recording","Back to English at once");
            Check(Localization.Normalize("German")==Localization.German&&Localization.Normalize(null)==Localization.English&&Localization.Normalize("x")==Localization.English,"Stored language values are normalized; English is the default");
            Check(new AppSettings().UiLanguage=="English","A new installation starts in English");
            // help notes and manual exist in both languages with the same notes and sections
            static System.Text.Json.JsonDocument Resource(string name){using var s=typeof(LocalizationTests).Assembly.GetManifestResourceStream(name)??throw new Exception("Missing resource "+name);return System.Text.Json.JsonDocument.Parse(s);}
            static string[] Ids(System.Text.Json.JsonDocument d)=>d.RootElement.GetProperty("notes").EnumerateArray().Select(n=>n.GetProperty("id").GetString()+"|"+n.GetProperty("see").GetString()+"|"+(n.TryGetProperty("set",out var s)?s.GetString():"")).Order().ToArray();
            // 0.15.3.2 (user report 2026-12-24): "Herunterladen:" on a button, "Glossar: No" and "After 10 Minuten" in the German settings
            Localization.Set(Localization.German);
            foreach(var (en,de) in new[]{("Download","Herunterladen"),("Glossary: No","Glossar: Nein"),("Glossary: Yes","Glossar: Ja"),("After 5 minutes","Nach 5 Minuten"),("After 10 minutes (default)","Nach 10 Minuten (Standard)"),("Could not delete Whisper Base: in use","Whisper Base konnte nicht gelöscht werden: in use")})
                Check(Localization.T(en)==de&&Localization.Original(de)==en,$"{en} -> {Localization.T(en)} -> {Localization.Original(de)}");
            Localization.Set(Localization.English);
            var colons=Resource("TkaScribe.i18n.de.json").RootElement.GetProperty("texts").EnumerateObject().Where(p=>p.Value.GetString()!.EndsWith(':')&&!p.Name.EndsWith(':')).Select(p=>p.Name).ToArray();
            Check(colons.Length==0,"A German text ends with a colon only where the English one does: "+string.Join(", ",colons));
            var helpEn=Ids(Resource("TkaScribe.Help.json"));var helpDe=Ids(Resource("TkaScribe.Help.de.json"));
            Check(helpEn.SequenceEqual(helpDe),"German help notes have the same ids, sections and settings pages as the English ones: "+string.Join(", ",helpEn.Except(helpDe).Concat(helpDe.Except(helpEn))));
            var manualDe=Resource("TkaScribe.Manual.manual-de.json").RootElement;var manualEn=Resource("TkaScribe.Manual.manual.json").RootElement;
            Check(manualDe.GetProperty("language").GetString()=="de"&&manualDe.GetProperty("build").GetString()==manualEn.GetProperty("build").GetString(),"The German manual belongs to this build");
            static string[] Sections(string body)=>System.Text.RegularExpressions.Regex.Matches(body,"\"id\":\\s*\"([a-z0-9-]+)\"").Select(m=>m.Groups[1].Value).ToArray();
            var se=Sections(manualEn.GetProperty("body").GetRawText());var sd=Sections(manualDe.GetProperty("body").GetRawText());
            Check(se.Length>100&&se.SequenceEqual(sd),"The German manual has the same sections as the English one: "+string.Join(", ",se.Except(sd).Concat(sd.Except(se))));
        }finally{Localization.Set(Localization.English);}
        Console.WriteLine("PASS: program language German (plain, combined and interpolated texts, Keep, switching back, default English, help notes and manual in both languages)");
    }
}
