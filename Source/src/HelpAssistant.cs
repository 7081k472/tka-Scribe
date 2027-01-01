using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace TkaScribe;

// 0.12.6: Scribe Helper. Questions about using the program are answered by the local summary model from the built-in help notes
// (assets/help/help.json, an extended internal manual of short checked answers). The notes that fit a question are found by a small
// keyword search (German and English words, word stems by shared beginnings) and handed to the model as the only facts it may use.
// Without an installed summary model the best fitting note is shown as it is.
// 0.12.8.3 (user request 2026-12-04): a note can name the settings page where its topic is changed (Set, a name of SettingsWindow.PageNames);
// Scribe Helper then adds what is set on this PC now (from the configuration file) and offers "Go to setting" below the answer.
internal sealed record HelpNote(string Id,string See,string Title,string[] Questions,string Keys,string Answer,string? Set=null);
internal sealed record HelpAnswer(string Text,IReadOnlyList<HelpNote> Notes,bool FromModel,bool OffTopic=false){internal string? Setting=>Notes.FirstOrDefault(n=>n.Set!=null)?.Set;}
// What is set now on this PC, page by page, in the words of the settings window (read from tka-Scribe.json, the configuration file).
internal static class HelpSettings
{
    internal static int Page(string name)=>Array.IndexOf(SettingsWindow.PageNames,name);
    static string OnOff(bool on)=>on?"on":"off";
    // 0.15.6.3: the facts in German, for a German program and for a German question answered without a model.
    static readonly Dictionary<string,string> GermanLabels=new(){
        ["Appearance"]="Darstellung",["Color scheme"]="Farbschema",["Start with Windows"]="Mit Windows starten",["Shared folder for transcripts, summaries and MP3"]="Gemeinsamer Ordner für Transkripte, Zusammenfassungen und MP3",
        ["Save a new MP3 and transcript every"]="Neue MP3 und neues Transkript alle",["Automatically save text transcript"]="Transkript automatisch speichern",["Save audio (MP3)"]="Audio speichern (MP3)",["Level adjustment"]="Pegelanpassung",["Remove loudspeaker echo"]="Lautsprecher-Echo entfernen",["Offer to record when a call starts (Teams, Zoom, Webex …)"]="Aufnahme anbieten, wenn ein Anruf beginnt (Teams, Zoom, Webex …)",["Keep the PC awake while recording"]="PC während der Aufnahme wach halten",["Microphone rumble filter"]="Mikrofon-Rumpelfilter",
        ["Screens switched on"]="Bildschirme eingeschaltet",["Save a screen image of every display every"]="Bild jedes Bildschirms alle",["JPEG quality"]="JPEG-Qualität",["Video after the recording"]="Video nach der Aufnahme",["Read screen text (OCR)"]="Bildschirmtext lesen (OCR)",["Use screen text in summaries"]="Bildschirmtext in Zusammenfassungen verwenden",
        ["Recognize speakers"]="Sprecher erkennen",["Suggest names of known voices"]="Namen bekannter Stimmen vorschlagen",["Auto summary"]="Automatische Zusammenfassung",["Summary language"]="Sprache der Zusammenfassung",["Overall summary after Stop"]="Gesamtzusammenfassung nach dem Stopp",["Own writing instructions"]="Eigene Schreibanweisungen",
        ["Summary model"]="Zusammenfassungsmodell",["Context window"]="Kontextgröße",["Processor"]="Prozessor",["Thinking"]="Nachdenken",["Translation model"]="Übersetzungsmodell",["Output language"]="Zielsprache",["Transcription model"]="Transkriptionsmodell",["Accuracy"]="Genauigkeit",
        ["Dictation"]="Diktat",["Shortcut for plain dictation"]="Tastenkürzel für das Diktat",["Shortcut for dictation with a prompt"]="Tastenkürzel für das Diktat mit Prompt",["Shortcut behaviour"]="Verhalten der Tasten",["Sounds"]="Töne",["Countdown before a prompt result is pasted"]="Countdown vor dem Einfügen eines Prompt-Ergebnisses",["Remove hesitation sounds"]="Fülllaute entfernen",["Space after the text"]="Leerzeichen nach dem Text",["Enter after a plain dictation"]="Eingabetaste nach einem Diktat",["Mute loudspeakers while dictating"]="Lautsprecher beim Diktieren stummschalten",["Microphone stays open after a dictation"]="Mikrofon bleibt nach einem Diktat offen",["Correct spelling and misheard words"]="Rechtschreibung und falsch verstandene Wörter korrigieren",
        ["Prompts"]="Prompts",["Keep the models ready after a dictation"]="Modelle nach einem Diktat bereithalten",["Own writing style described"]="Eigener Schreibstil beschrieben",["Delete dictations after"]="Diktate löschen nach",["Keep at most"]="Höchstens behalten",
        ["Transcription model in use"]="Verwendetes Transkriptionsmodell",["Summary model in use"]="Verwendetes Zusammenfassungsmodell",["Installed models"]="Installierte Modelle",["Use the glossary"]="Glossar verwenden",["Glossary terms"]="Begriffe im Glossar"};
    static readonly (string English,string German)[] GermanValues=[("until the program ends","bis zum Beenden des Programms"),("unloaded right away","sofort entladen"),("off, pasted at once","aus, sofort eingefügt"),("all dictations","alle Diktate"),("countdown ticks","Countdown-Ticken"),("characters per interval","Zeichen je Intervall"),("Windows setting","wie Windows"),("dictations","Diktate"),("minutes","Minuten"),("minute","Minute"),("seconds","Sekunden"),("hours","Stunden"),("hour","Stunde"),("never","nie"),("always","immer"),("none","keine"),("days","Tage"),("quality","Qualität"),("interval","Intervall"),("intensity","Intensität"),("start","Start"),("end","Ende"),("on","an"),("off","aus"),("yes","ja"),("no","nein"),("Light","Hell"),("Dark","Dunkel")];
    internal static string Label(string fact)=>fact[..fact.IndexOf(": ",StringComparison.Ordinal)];
    internal static bool HasGerman(string fact)=>GermanLabels.ContainsKey(Label(fact));
    internal static string German(string fact){
        string label=Label(fact),value=fact[(label.Length+2)..];if(!GermanLabels.TryGetValue(label,out var german))return fact;
        // names, folders and texts the user wrote stay as they are
        if(label is not ("Shared folder for transcripts, summaries and MP3" or "Prompts" or "Installed models" or "Own writing instructions")&&!label.Contains("model"))foreach(var (from,to) in GermanValues)value=Regex.Replace(value,@"(?<![\p{L}])"+from+@"(?![\p{L}])",to);
        else if(value=="none")value="keine";
        return german+": "+value;
    }
    internal static IReadOnlyList<string> Facts(AppSettings s,string page){
        var d=s.Dictation??new();var shots=s.Screenshots??new();var summary=s.Summary??new();var translation=s.Translation??new();
        string Keep(int m)=>m<0?"until the program ends":m==0?"unloaded right away":m+" minutes";
        return page switch{
            "General"=>[$"Appearance: {(s.Theme=="light"?"Light":s.Theme=="dark"?"Dark":"Windows setting")}",$"Color scheme: {AppTheme.SchemeName(AppTheme.Normalize(s.ColorScheme))}",$"Start with Windows: {OnOff(s.StartWithWindows)}",$"Shared folder for transcripts, summaries and MP3: {PortablePaths.Store(s.ArchiveFolder)}"],
            "Recording"=>[$"Save a new MP3 and transcript every: {RecordingOptions.Label(RecordingOptions.Normalize(s.RecordingSegmentSeconds))}",$"Automatically save text transcript: {OnOff(s.SaveText)}",$"Save audio (MP3): {OnOff(s.SaveAudio)}",$"Level adjustment: {OnOff(s.LevelAdjustment)}",$"Remove loudspeaker echo: {OnOff(s.EchoCancellation)}",$"Offer to record when a call starts (Teams, Zoom, Webex …): {OnOff(s.MeetingDetection)}",$"Keep the PC awake while recording: {OnOff(s.KeepAwake)}",$"Microphone rumble filter: {OnOff(s.MicrophoneFilter)}"],
            "Screens"=>[$"Screens switched on: {OnOff(shots.Enabled)}",$"Save a screen image of every display every: {ScreenshotOptions.IntervalLabel(shots.IntervalSeconds)}",$"JPEG quality: {shots.JpegQuality}",$"Video after the recording: {OnOff(shots.Video)} (quality CRF {shots.VideoQuality})",$"Read screen text (OCR): {OnOff(shots.Ocr)}",$"Use screen text in summaries: {OnOff(shots.SummaryText)} ({shots.SummaryTextChars} characters per interval)"],
            "Speakers"=>[$"Recognize speakers: {OnOff(s.Speakers)}",$"Suggest names of known voices: {OnOff(s.SuggestSpeakerNames)}"],
            "MeetingSummary"=>[$"Auto summary: {OnOff(summary.Enabled)} · interval {summary.IntervalMinutes:0.#} minutes",$"Summary language: {summary.Language}",$"Overall summary after Stop: {OnOff(summary.OverallOnStop)}",$"Own writing instructions: {(string.IsNullOrWhiteSpace(summary.Instructions)?"none":"\""+(summary.Instructions.Length>120?summary.Instructions[..120]+" …":summary.Instructions)+"\"")}"],
            "Summary"=>[$"Summary model: {ModelStore.SummaryFor(summary.Model)?.Title??summary.Model}",$"Context window: {summary.ContextTokens} tokens",$"Processor: {summary.Backend} · intensity {summary.Intensity}",$"Thinking: {OnOff(summary.Thinking)}"],
            "Translation"=>[$"Translation model: {ModelStore.TranslationOf(translation.Model).Title}",$"Output language: {translation.Language}",$"Processor: {translation.Backend} · intensity {translation.Intensity}"],
            "Transcription"=>[$"Transcription model: {Models.Name(s.Recognition.SelectedModel)}",$"Accuracy: {RecognitionAccuracy.Level(s.Recognition.Parakeet??new())}"],
            "Dictation"=>[$"Dictation: {OnOff(d.Enabled)}",$"Shortcut for plain dictation: {d.PasteShortcut}",$"Shortcut for dictation with a prompt: {d.PromptShortcut}",$"Shortcut behaviour: {d.Mode}",$"Sounds: start {OnOff(d.StartSound)}, end {OnOff(d.StopSound)}, countdown ticks {OnOff(d.CountdownTicks)}",$"Countdown before a prompt result is pasted: {(d.CountdownSeconds==0?"off, pasted at once":d.CountdownSeconds+" seconds")}",$"Remove hesitation sounds: {OnOff(d.RemoveFillers)}",$"Space after the text: {OnOff(d.AppendSpace)}",$"Enter after a plain dictation: {OnOff(d.SubmitPlain)}",$"Mute loudspeakers while dictating: {OnOff(d.MuteOutput)}",$"Microphone stays open after a dictation: {(d.KeepMicrophoneOpen?"always":d.MicrophoneMinutes==0?"off":d.MicrophoneMinutes+" minutes")}",$"Correct spelling and misheard words: {OnOff(d.CorrectText)}"],
            "Prompts"=>[$"Prompts: {string.Join(", ",(d.Prompts??[]).Select(p=>p.Name))}",$"Keep the models ready after a dictation: {Keep(d.KeepModelMinutes)}",$"Own writing style described: {(string.IsNullOrWhiteSpace(d.WritingStyle)?"no":"yes")}"],
            "DictationHistory"=>[$"Delete dictations after: {(d.HistoryDays==0?"never":d.HistoryDays+" days")}",$"Keep at most: {(d.HistoryMax==0?"all dictations":d.HistoryMax+" dictations")}"],
            "Models"=>[$"Transcription model in use: {Models.Name(s.Recognition.SelectedModel)}",$"Summary model in use: {ModelStore.SummaryFor(summary.Model)?.Title??summary.Model}",$"Translation model: {ModelStore.TranslationOf(translation.Model).Title}",$"Installed models: {string.Join(", ",ModelStore.Of(ModelStore.Recognition).Concat(ModelStore.Of(ModelStore.Summary)).Concat(ModelStore.Of(ModelStore.Translation)).Where(p=>ModelStore.Installed(p.Id)).Select(p=>p.Title))}"],
            "Glossary"=>[$"Use the glossary: {OnOff(s.UseGlossary)}",$"Glossary terms: {s.GlossaryTerms?.Length??0}"],
            _=>[]};
    }
}
internal static class HelpNotes
{
    static IReadOnlyList<HelpNote>? all;static (HashSet<string> Head,HashSet<string> Body,HashSet<string> Own,string[] Asked)[]? index;static Dictionary<string,int>? frequency;
    static string? language;
    // 0.15.0.1: the notes of the program language (assets/help/help-de.json for German).
    internal static IReadOnlyList<HelpNote> All{get{if(language!=ProgramLanguage.Code){language=ProgramLanguage.Code;all=null;index=null;frequency=null;}return all??=In(ProgramLanguage.Code);}}
    // Both languages have the same notes in the same order (LocalizationTests).
    static readonly Dictionary<string,IReadOnlyList<HelpNote>> loaded=new();
    internal static IReadOnlyList<HelpNote> In(string code){lock(loaded)return loaded.TryGetValue(code,out var notes)?notes:loaded[code]=Load(code=="de"?"TkaScribe.Help.de.json":"TkaScribe.Help.json");}
    // The words that only the notes of one language have; they tell the language of a short question ("Sprecher zusammenführen").
    static readonly Dictionary<string,HashSet<string>> only=new();
    internal static HashSet<string> OnlyIn(string name){
        lock(only){if(only.TryGetValue(name,out var known))return known;
            static HashSet<string> Of(string code)=>new(In(code).SelectMany(n=>Words(n.Title+" "+n.Answer)),StringComparer.Ordinal);
            var own=Of(name=="German"?"de":"en");own.ExceptWith(Of(name=="German"?"en":"de"));return only[name]=own;}
    }
    static IReadOnlyList<HelpNote> Load(string resource){
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)??throw new FileNotFoundException("The help notes are missing from the application.");
        using var document=JsonDocument.Parse(stream);var notes=new List<HelpNote>();
        foreach(var n in document.RootElement.GetProperty("notes").EnumerateArray())
            notes.Add(new(n.GetProperty("id").GetString()!,n.GetProperty("see").GetString()!,n.GetProperty("title").GetString()!,n.GetProperty("q").EnumerateArray().Select(q=>q.GetString()!).ToArray(),n.GetProperty("keys").GetString()!,n.GetProperty("a").GetString()!,n.TryGetProperty("set",out var set)?set.GetString():null));
        return notes;
    }
    static readonly HashSet<string> Ignored=new(StringComparer.Ordinal){
        "the","a","an","and","or","to","of","in","on","for","is","are","be","how","what","where","why","can","do","does","i","my","me","it","this","that","with","from","at","as","by","which","when","you","your","there","will","get","should","could","would","please","into","about","use","using","program","app","tool","tka","scribe",
        "der","die","das","ein","eine","einen","einem","einer","und","oder","zu","von","im","in","am","an","auf","für","ist","sind","wie","was","wo","warum","kann","ich","mein","meine","mich","mir","es","dies","mit","aus","bei","als","welche","welcher","welches","wann","du","dein","gibt","wird","werden","man","den","dem","des","nicht","auch","noch","mal","bitte","dann","so","denn","hier","da","habe","hat","haben","geht","gehe","programm","programms","benutzen","nutzen"};
    internal static string[] Words(string text)=>Regex.Matches(text.ToLowerInvariant(),@"\p{L}[\p{L}\p{N}]*").Select(m=>m.Value).Where(w=>w.Length>=2&&!Ignored.Contains(w)).ToArray();
    // How well two words match: 1 when equal; .7 when one begins the other (at least five letters) or when they share the first six letters
    // (übersetzung · übersetze, aufnahme · aufnahmen, dictation · dictate, diktat · diktatfenster); otherwise 0.
    internal static double Similarity(string a,string b){
        if(a==b)return 1;int shorter=Math.Min(a.Length,b.Length);if(shorter<5)return 0;
        if(a.StartsWith(b,StringComparison.Ordinal)||b.StartsWith(a,StringComparison.Ordinal))return .7;
        int same=0;while(same<shorter&&a[same]==b[same])same++;return same>=6?.7:0;
    }
    internal static bool Match(string a,string b)=>Similarity(a,b)>0;
    static string Same(string question)=>string.Join(" ",Words(question));
    static void Build(){
        if(index!=null)return;var notes=All;
        // 0.15.6.3: the words of both languages, so a question is found in German and English whatever the language of the program is
        var others=In(ProgramLanguage.Code=="de"?"en":"de");
        index=notes.Select((n,i)=>(new HashSet<string>(new[]{n,others[i]}.SelectMany(x=>Words(x.Title+" "+string.Join(" ",x.Questions)+" "+x.Keys))),new HashSet<string>(new[]{n,others[i]}.SelectMany(x=>Words(x.Answer))),new HashSet<string>(Words(n.Title+" "+string.Join(" ",n.Questions)+" "+n.Keys)),n.Questions.Concat(others[i].Questions).Select(Same).ToArray())).ToArray();
        frequency=new();foreach(var (head,body,_,_) in index)foreach(var w in head.Union(body))frequency[w]=frequency.GetValueOrDefault(w)+1;
    }
    // The notes that fit a question best (at most count, at least half as good as the best; none when no word of the question appears in
    // any note). Words in the title, the sample questions and the keywords count twice as much as words in the answer.
    internal static IReadOnlyList<HelpNote> Find(string question,int count=3)=>Find(question,out _,count);
    // fit: how much of the question the best note covers (0 to 1; unknown words count as the rarest ones).
    internal static IReadOnlyList<HelpNote> Find(string question,out double fit,int count=3){
        fit=0;Build();var notes=All;var words=Words(question).Distinct().ToArray();if(words.Length==0)return [];
        var scores=new double[notes.Count];double possible=0;
        foreach(var word in words){
            int df=frequency!.Where(f=>Match(f.Key,word)).Select(f=>f.Value).DefaultIfEmpty(0).Max();possible+=2*Math.Log(1+notes.Count/(double)Math.Max(1,df));if(df==0)continue;
            double idf=Math.Log(1+notes.Count/(double)df);
            for(int i=0;i<notes.Count;i++){var (head,body,own,_)=index![i];double h=head.Max(w=>Similarity(w,word)*(own.Contains(w)?1:.95)),b=body.Count==0?0:body.Max(w=>Similarity(w,word));scores[i]+=Math.Max(2*h,b)*idf;}
        }
        // Between equal notes the one that names exactly this question wins ("Wo sind die Einstellungen?"), then the language of the program.
        string same=Same(question);if(same.Length>0)for(int i=0;i<notes.Count;i++)if(index![i].Asked.Contains(same))scores[i]=Math.Max(scores[i],possible)*1.2;
        double best=scores.Max();if(best<=0)return [];fit=Math.Min(1,best/possible);
        return Enumerable.Range(0,notes.Count).Where(i=>scores[i]>=best*.5).OrderByDescending(i=>scores[i]).Take(count).Select(i=>notes[i]).ToArray();
    }
    // A follow-up such as "and in German?" or "und wie stelle ich die Sprache um?" refers to the question before.
    internal static bool FollowUp(string question)=>Regex.IsMatch(question.Trim().ToLowerInvariant(),@"^(und|and|also|auch|dann|then|what about|how about|und wenn|and if|aber|but|geht das|is that|ok|okay)\b");
    // The language of a question (HelpLanguage); before is the language of the question before it.
    internal static string Language(string question,string? before=null)=>HelpLanguage.Of(question,before);
    internal const string NothingFoundGerman="Ich helfe nur bei Fragen zur Bedienung von tka-Scribe und habe dazu nichts in meinen Hilfenotizen gefunden. Das Handbuch (das Logo oben links) beschreibt alle Teile des Programms.";
    internal const string NothingFound="I can only help with questions about using tka-Scribe, and I found nothing about that in my help notes. The manual (the logo at the top left) describes every part of the program.";
    // 0.14.0.0 (user request 2026-12-09): a question that is not about tka-Scribe gets a witty remark. 0.15.6.3 (user request 2026-12-31): the
    // helper takes the question up in a funny, creative and sarcastic way instead of a fixed first sentence; nothing in it is meant as advice.
    internal const string OffTopicInstructions="You are Scribe Helper, a tiny pixel robot who lives in the header of the Windows program tka-Scribe (it writes down meetings and dictations) and has heard far too many meetings. "+
        "Someone asks you something that has nothing to do with the program. Reply like a dry, sarcastic comedian: pick up exactly what they asked about, exaggerate it, make an absurd comparison or tell a tiny made-up story about it, and tease them kindly for asking a transcription robot of all things. "+
        "Two or three short sentences. Be original: never begin with an apology, never say that you cannot help, never explain the joke. Never give a real answer, instructions, facts or advice. No insults, nothing about looks, origin, religion or illness. "+
        "Plain text without Markdown, emojis or lists.";
    // The examples show the tone; each question gets those in its own language when there are some.
    static readonly (string Question,string Answer)[] ExamplesGerman=[("Kannst du mir einen Kaffee machen?","Aber sicher, ich gieße ihn gleich durch den USB-Anschluss. Mein letzter Latte hat zwei Grafikkarten gekostet, dafür war der Schaum in 4K."),("Wer gewinnt am Samstag?","Ich habe drei Stunden Budgetbesprechung überlebt, da ist mir jeder Verein recht, der ohne Tagesordnung auskommt. Mein Tipp: Es gewinnt, wer danach kein Protokoll schreiben muss.")];
    static readonly (string Question,string Answer)[] ExamplesEnglish=[("Can you make me a coffee?","Certainly, I will just pour it through the USB port. My last latte cost two graphics cards, but the foam was in 4K."),("Who will win on Saturday?","I have survived three hours of budget meeting, so I support any team that plays without an agenda. My bet: the winner is whoever does not have to write the minutes.")];
    internal static string OffTopicPrompt(string question,string language){
        var text=new StringBuilder();foreach(var (q,a) in language=="German"?ExamplesGerman:ExamplesEnglish)text.Append("QUESTION: ").Append(q).Append("\nREPLY: ").Append(a).Append("\n\n");
        return text.Append("QUESTION: ").Append(question.Trim().Replace('\n',' ')).Append("\n\n").Append(HelpLanguage.OrderFor(language)).Append(language switch{"German"=>" Schreibe nur die Antwort, zwei bis drei kurze Sätze, witzig und sarkastisch, mit einer neuen Idee.","English"=>" Write only the reply, two or three short sentences, funny and sarcastic, with a new idea.",_=>" Only the reply, two or three short sentences, funny and sarcastic."}).ToString();
    }
    // At most three whole sentences of what the model wrote, without quotes, Markdown or a repeated "REPLY:".
    internal static string Remark(string text){
        text=Regex.Replace(Clean(text),@"^\s*(REPLY|ANTWORT|ANSWER)\s*:\s*","",RegexOptions.IgnoreCase);text=Regex.Replace(text.Split("QUESTION:")[0],@"\s+"," ").Trim();
        if(text.Length>1&&"\"„“”".Contains(text[0])&&"\"“”".Contains(text[^1])&&text.Count(c=>"\"„“”".Contains(c))==2)text=text[1..^1].Trim();if(text.Length==0)return "";
        var sentences=Regex.Matches(text,@".+?[.!?…。！？]+[""“”»]?(?=\s|$|\p{IsCJKUnifiedIdeographs}|\p{IsHiragana}|\p{IsKatakana})\s*").Select(m=>m.Value).ToArray();
        if(sentences.Length==0)return text.Length>MaxRemark?text[..(MaxRemark-2)].TrimEnd()+" …":text;
        string kept="";foreach(var s in sentences.Take(3)){if(kept.Length>0&&kept.Length+s.Length>MaxRemark)break;kept+=s;}
        kept=kept.TrimEnd();return kept.Length>MaxRemark?kept[..(MaxRemark-2)].TrimEnd()+" …":kept;
    }
    internal const int MaxRemark=420;
    // Without a model: a reply on the subject when it is a frequent one, otherwise a general one. The same question always gets the same reply.
    static readonly (string Pattern,string German,string English)[] Themes=[
        ("gedicht|reim|poem|rhyme|song text|liedtext","Ein Gedicht? Bitte: „Der Montag kam, das Meeting auch, / es ging um nichts, das ist so Brauch.“ Ich nehme Applaus auch als WAV-Datei.","A poem? Here you go: “The Monday came, the meeting too, / they talked for hours, no one knew.” I also accept applause as a WAV file."),
        ("klavier|gitarre|musik|beethoven|mozart|sing|lied|piano|guitar|music|orchest|konzert|concert","Ich habe das absolute Gehör, aber keine Finger. Meine größte Komposition ist das Mikrofonrauschen in f-Moll, erster Satz: „Hört man mich?“","I have perfect pitch but no fingers. My greatest composition is microphone hiss in F minor, first movement: “Can you hear me?”"),
        ("film|kino|serie|netflix|movie|cinema|tv show","Mein Lieblingsfilm ist „Quartalsplanung, Teil 3“: vier Stunden, keine Handlung, und am Ende wird eine Fortsetzung vereinbart. Die Kritiken waren verhalten.","My favourite film is “Quarterly Planning, Part 3”: four hours, no plot, and it ends with a sequel being scheduled. Reviews were mixed."),
        ("hund|katze|haustier|tier|pferd|vogel|dog|cat|pet|animal|horse|bird","Tiere sind mir sehr sympathisch: Sie kommen ohne Tagesordnung aus und bellen nie „kurz noch ein Punkt“. Nur beim Mitschreiben schnurrender Beiträge streike ich.","I am very fond of animals: they need no agenda and never bark “just one more point”. I only go on strike when I have to transcribe purring."),
        ("steuer|finanzamt|tax","Ihre Steuererklärung? Ich erkläre Ihnen gern, dass ich ein Roboter von 24 Pixeln bin und nichts absetzen kann, außer meiner Antenne. Das Finanzamt fand das auch nicht lustig.","Your tax return? I am a robot of 24 pixels, and the only thing I can deduct is my antenna. The tax office did not find that funny either."),
        ("auto|motor|reifen|fahrrad|car|engine|bike|tyre|tire","Haben Sie schon versucht, das Auto aus- und wieder einzuschalten? Bei mir hilft das immer, allerdings habe ich auch keinen Auspuff.","Have you tried turning the car off and on again? It always works for me, but then I do not have an exhaust."),
        ("hauptstadt|land|brasil|austral|frankreich|berg|fluss|eiffel|capital|country|brazil|france|mountain|river|geograph","Geografisch kenne ich nur die Kopfzeile, und die ist 60 Pixel hoch, im Norden begrenzt durch den Bildschirmrand. Weiter bin ich nie gekommen, mein Reisepass ist ein Farbschema.","Geographically I only know the header: 60 pixels high, bordered in the north by the edge of the screen. I never got further, my passport is a colour scheme."),
        ("himmel|erde|planet|weltall|stern|schwarze löcher|mond|physik|chemie|mathe|sky|earth|space|star|black hole|moon|physics|science|math","Das Universum dehnt sich aus, genau wie eine Besprechung, die für 30 Minuten angesetzt war. Mehr hat die Wissenschaft in meiner Kopfzeile bisher nicht herausgefunden.","The universe is expanding, exactly like a meeting that was scheduled for 30 minutes. Science in my header has not got any further than that."),
        ("pizza|essen|kochen|rezept|hunger|kuchen|food|cook|recipe|hungry|cake|lunch|dinner|mittag","Ich verarbeite Wörter, keine Kohlenhydrate. Eine Pizza könnte ich höchstens wortgetreu mitschreiben, und dann wäre sie kalt.","I process words, not carbohydrates. The best I could do with a pizza is a verbatim transcript, and by then it would be cold."),
        ("kaffee|coffee|tee|bier|beer|wein|wine|drink|trinken","Flüssigkeiten und ich, das endet immer mit einem Kurzschluss. Trinken Sie einen für mich mit, ich schreibe solange das Protokoll.","Liquids and I always end in a short circuit. Have one for me, and I will write the minutes meanwhile."),
        ("wetter|regen|sonne|schnee|weather|rain|sun(?!d)|snow|temperatur","In meiner Kopfzeile sind es seit Jahren konstant 21 Grad, leicht bewölkt durch Besprechungen. Für alles draußen gibt es ein sehr altes Gerät namens Fenster.","In my header it has been a steady 21 degrees for years, slightly clouded by meetings. For everything outside there is a very old device called a window."),
        ("witz|joke|lustig|funny","Ein Diktat, eine Zusammenfassung und eine Besprechung ohne Tagesordnung gehen in eine Bar. Nach zwei Stunden steht fest: Man trifft sich nächste Woche noch einmal.","A dictation, a summary and a meeting without an agenda walk into a bar. Two hours later they have agreed to meet again next week."),
        ("fußball|fussball|spiel|gewinnt|football|soccer|match|bundesliga|olymp|weltmeister|world cup|game","Ich tippe auf ein Unentschieden, weil danach alle eine Nachbesprechung brauchen. Und raten Sie, wer die dann wieder mitschreiben darf.","I bet on a draw, because then everybody needs a debriefing. And guess who gets to write that one down."),
        ("liebe|heirat|love|marry|freundin|girlfriend|boyfriend|date(?!i)","Mein Herz ist eine Datei von 1,2 GB und schon an das Mikrofon vergeben. Wir hören uns.","My heart is a 1.2 GB file and already taken by the microphone. We are on speaking terms."),
        ("sinn|leben|meaning|universe|universum|gott|philosoph","Der Sinn des Lebens stand einmal kurz auf einer Tagesordnung, unter Verschiedenes. Dann war die Zeit um.","The meaning of life was once on an agenda, under any other business. Then time ran out."),
        ("aktie|geld|lotto|bitcoin|reich|money|stock|lottery|rich|crypto","Wüsste ich das, säße ich als Robotervilla am See und nicht in Ihrer Kopfzeile. Bis dahin investiere ich alles in Pausen zwischen den Sätzen.","If I knew that, I would be a robot with a lakeside villa and not a figure in your header. Until then I invest everything in pauses between sentences."),
        ("wie alt|wie geht|wer bist|bist du|magst du|hast du|how old|how are you|who are you|are you|do you","Persönliche Fragen, und das ohne Tagesordnung! Ich bin ein Roboter aus 24 Pixeln, mein Alter wird in Versionsnummern gemessen, und meine Laune hängt vom Mikrofonpegel ab.","Personal questions, and without an agenda! I am a robot made of 24 pixels, my age is measured in version numbers, and my mood depends on the microphone level.")];
    static readonly string[] StockGerman=["Eine großartige Frage, die ich sofort an die Abteilung für alles andere weiterleite. Die besteht leider auch nur aus mir, und ich habe gerade Mittagspause.","Ich höre den ganzen Tag Menschen beim Reden zu, und das ist mit Abstand das Unterhaltsamste seit der Budgetrunde. Eine Antwort habe ich trotzdem nicht, nur ein sehr sauberes Protokoll der Frage.","Dafür müsste ich mein Fachgebiet um ungefähr alles erweitern. Ich habe es kurz in Erwägung gezogen und dann lieber mit der Antenne gewackelt.","Mein Wissen passt in siebzig Hilfenotizen, und in keiner davon kommt das vor. Ich habe zweimal nachgesehen, einmal davon mit Interesse.","Das hat mich in der ganzen Kopfzeile noch niemand gefragt, und hier wohnt sonst nur ein Zahnrad. Ich nehme es als Kompliment."];
    static readonly string[] Stock=["A magnificent question, which I am forwarding to the department for everything else. Sadly that department is also me, and I am at lunch.","I listen to people talking all day, and this is by far the most entertaining thing since the budget round. I still have no answer, just a very clean transcript of the question.","For that I would have to widen my field to roughly everything. I considered it briefly and then wiggled my antenna instead.","My knowledge fits into seventy help notes, and this is in none of them. I looked twice, once even with interest.","Nobody in this whole header has ever asked me that, and my only neighbour is a cogwheel. I take it as a compliment."];
    internal static string StockRemark(string question,bool german){
        string lower=question.Trim().ToLowerInvariant();foreach(var (pattern,de,en) in Themes)if(Regex.IsMatch(lower,@"(?<!\p{L})("+pattern+")"))return german?de:en;
        var list=german?StockGerman:Stock;int i=(int)((uint)lower.Aggregate(17,(h,c)=>h*31+c)%(uint)list.Length);return list[i];
    }
    // No jokes when somebody may be in distress: a fixed, serious reply with where to find help.
    const string Distress=@"suizid|selbstmord|umbringen|bring(e)? mich um|nicht mehr leben|leben beenden|mir (et)?was antun|selbst verletz|kill myself|suicid|end my life|want to die|hurt myself|self.?harm|me suicider|suicidarme|matarme|uccidermi|togliermi la vita";
    const string Emergency=@"herzinfarkt|schlaganfall|bewusstlos|vergift|überdosis|blute(t)? stark|atmet nicht|notarzt|heart attack|stroke|unconscious|poison|overdose|not breathing|bleeding heavily|crise cardiaque|infarto";
    internal static string? Serious(string question,bool offTopic){
        string lower=question.ToLowerInvariant();if(!Regex.IsMatch(lower,Distress)&&!(offTopic&&Regex.IsMatch(lower,Emergency)))return null;
        return HelpLanguage.Of(question) switch{
            "German"=>"Das klingt ernst, und dabei kann ein Programm nicht helfen. Bitte holen Sie sich sofort Hilfe von Menschen: im Notfall unter 112, und wenn es Ihnen seelisch schlecht geht, rund um die Uhr und kostenlos bei der TelefonSeelsorge unter 0800 111 0 111 (Deutschland).",
            "French"=>"Cela semble grave, et un programme ne peut pas aider ici. Demandez tout de suite de l'aide à quelqu'un : en cas d'urgence, appelez le 112.",
            "Spanish"=>"Esto suena grave, y un programa no puede ayudar aquí. Pida ayuda a alguien ahora mismo: en una emergencia, llame al 112 o al número de emergencias de su país.",
            "Italian"=>"Sembra una cosa seria, e un programma qui non può aiutare. Chieda subito aiuto a qualcuno: in caso di emergenza chiami il 112.",
            _=>"This sounds serious, and a program cannot help with it. Please get help from people right away: in an emergency call your local emergency number (112 in the European Union, 911 in the USA; in the USA you can also call or text 988 in a mental health crisis)."};
    }
    // Is a question about the program at all? Asked only when the help notes cover little of it. Measured 2026-12-31 with 54 questions in seven
    // languages: 51 right with Qwen3.5 2B, all 54 with 9B (three wordings compared; the others reached 29 to 44).
    internal const string TopicInstructions="Someone types a question into the help window of a program. tka-Scribe is a Windows program that records meetings, turns speech and audio files into text, takes dictation, recognizes speakers, summarizes and translates transcripts with local AI models. "+
        "Decide what the question is about. PROGRAM = using this program, its features, its settings, its files, or a problem with it. LIFE = anything else in the world: people, sport, food, weather, animals, science, history, money, films, chatting, or asking you to do or write something. Answer with one word.";
    static readonly (string Question,bool Program)[] TopicExamples=[("How do I dictate an e-mail?",true),("Was koche ich heute Abend?",false),("Es kommt kein Ton vom Computer.",true),("Who invented the telephone?",false),("Kann ich das Fenster kleiner machen?",true),("Kannst du mir ein Taxi rufen?",false),("It crashed, is my text lost?",true),("Magst du Hunde?",false),("Wie hoch ist der Eiffelturm?",false),("Wer hat eben gesprochen?",true)];
    internal static string TopicPrompt(string question)=>string.Concat(TopicExamples.Select(x=>$"QUESTION: {x.Question}\n{(x.Program?"PROGRAM":"LIFE")}\n\n"))+"QUESTION: "+question.Trim().Replace('\n',' ');
    internal const string TranslateRemark="Translate the short funny reply. Keep the joke, sound natural. Write only the translation, nothing else.";
    internal const string TranslateInstructions="Translate the question into English. Write only the translation, one line, nothing else. Do not answer the question.";
    // The small summary models answer reliably when they only carry over what a note says. So the model gets the fitting notes and the task to
    // answer from the first one that fits, translated into the language of the question and shortened, with nothing added.
    internal static string Instructions=>"You are Scribe Helper, the help assistant inside the Windows program tka-Scribe. "+
        "You receive HELP NOTES and a QUESTION. Answer the question by carrying over the facts of the note that fits best: write them in the language of the question, whatever language the notes have (a German question gets a German answer, an English question an English one, a French question a French one), and shorten them. "+
        "Add nothing that is not written in the notes: no screen positions, no extra steps, no guesses, no general knowledge. "+
        (Localization.IsGerman?"Keep the names of buttons, menus, settings and shortcuts exactly as written in the notes, in German, because the program itself is shown in German (for example Aufnahme starten or Einstellungen › Diktat). ":"Keep the names of buttons, menus, settings and shortcuts exactly as written in the notes, in English, because the program itself is in English (for example Start recording or Settings › Dictation). ")+
        "CURRENT SETTINGS lists what is set on this PC right now (from its configuration file): when the question is about a shortcut, an interval, a length or another setting, say what it is set to now and where it is changed. "+
        "At most four sentences, plain text without Markdown. If no note fits the question, answer only that you can help with questions about tka-Scribe and point to the manual (the logo at the top left).";
    // The current values of the settings pages the notes name (at most two pages).
    internal static IReadOnlyList<(string Page,IReadOnlyList<string> Facts)> Current(IReadOnlyList<HelpNote> notes,AppSettings? settings)=>settings==null?[]:notes.Where(n=>n.Set!=null).Select(n=>n.Set!).Distinct().Take(2).Select(p=>(p,HelpSettings.Facts(settings,p))).Where(x=>x.Item2.Count>0).ToArray();
    internal static string Prompt(string question,IReadOnlyList<HelpNote> notes,IReadOnlyList<(string Question,string Answer)> earlier,AppSettings? settings=null,string? answerIn=null){
        var text=new StringBuilder("HELP NOTES:\n");
        if(notes.Count==0)text.Append("(no note fits this question)\n");
        for(int i=0;i<notes.Count;i++)text.Append('[').Append(i+1).Append("] ").Append(notes[i].Title).Append('\n').Append(notes[i].Answer).Append("\n\n");
        var current=Current(notes,settings);
        if(current.Count>0){text.Append("CURRENT SETTINGS:\n");foreach(var (page,facts) in current){text.Append(Localization.T(SettingsWindow.PagePath(HelpSettings.Page(page)))).Append(":\n");foreach(var f in facts)text.Append("- ").Append(Localization.IsGerman?HelpSettings.German(f):f).Append('\n');}text.Append('\n');}
        var recent=earlier.TakeLast(1).ToArray();
        if(recent.Length>0){text.Append("EARLIER IN THIS CHAT:\n");foreach(var (q,a) in recent)text.Append("Q: ").Append(q).Append("\nA: ").Append(a.Length>400?a[..400]+" …":a).Append('\n');text.Append('\n');}
        text.Append("QUESTION:\n").Append(question.Trim());
        // Small models tend to copy the language of the notes; the language of the answer is named once more at the very end.
        string language=answerIn??Language(question);string names=Localization.IsGerman?"German":"English";
        return text.Append("\n\n").Append(language switch{
            "German"=>Localization.IsGerman?"Antworte auf Deutsch, in ganzen Sätzen. Übernimm die Namen von Schaltflächen, Menüs und Einstellungen genau so, wie sie in den Notizen stehen.":"Antworte auf Deutsch, in ganzen Sätzen. Behalte die englischen Namen von Schaltflächen, Menüs und Einstellungen bei.",
            "English"=>Localization.IsGerman?"Write the whole answer in English. Only the names of buttons, menus and settings stay in German, as the notes write them.":"Write the answer in English.",
            _=>$"Keep only the names of buttons, menus and settings in {names}, as the notes write them. {HelpLanguage.OrderFor(language)}"}).ToString();
    }
    // Answers without a model: the best note as it is.
    // 0.15.6.3: in the language of the question where the notes exist in it (German and English), otherwise in English.
    internal static string Plain(IReadOnlyList<HelpNote> notes,string question="",AppSettings? settings=null,string? answerIn=null){
        bool german=(answerIn??(question.Length==0?Localization.IsGerman?"German":"English":Language(question)))=="German";
        if(notes.Count==0)return german?NothingFoundGerman:NothingFound;
        string answer=In(german?"de":"en").First(n=>n.Id==notes[0].Id).Answer;var current=Current([notes[0]],settings);
        return current.Count==0?answer:answer+(german?"\n\nAuf diesem PC eingestellt: ":"\n\nSet on this PC now: ")+string.Join(" · ",current[0].Facts.Select(f=>german?HelpSettings.German(f):f))+".";
    }
    // 0.15.6.3: small models sometimes only repeat the question or write the same sentence again and again; then the checked note is shown instead.
    internal static bool Useless(string answer,string question){
        if(answer.Length==0)return true;static string Bare(string s)=>Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
        string a=Bare(answer),q=Bare(question);if(a==q||q.Length>0&&a.StartsWith(q)&&a.Length<q.Length+12)return true;
        var sentences=Regex.Split(answer,@"(?<=[.!?])\s+|\n+").Select(Bare).Where(s=>s.Length>12).ToArray();return sentences.Length>=4&&sentences.GroupBy(s=>s).Max(g=>g.Count())>=3;
    }
    // Small models sometimes add Markdown emphasis; it is removed for the plain text bubble.
    internal static string Clean(string text)=>Regex.Replace(text,@"\*\*|__|^#+\s*","",RegexOptions.Multiline).Trim();
}
internal sealed class HelpAssistant(AppSettings settings) : IAsyncDisposable
{
    SummaryModel? model;Action<string>? state;CancellationTokenSource? unload;
    internal Func<string,string,Action<string>,CancellationToken,Task<string>>? AnswerForTest;
    internal bool ModelInstalled=>AnswerForTest!=null||ModelStore.SummaryFor(settings.Summary.Model) is {} package&&ModelStore.Installed(package.Id);
    internal bool ModelLoaded=>model?.IsLoaded==true;
    internal AppSettings Settings=>settings;
    // 0.12.8.3 (user request 2026-12-04): models with fewer than 6 billion parameters make more mistakes; the panel says so in its head.
    internal const double SmallModelLimit=6;
    internal static double? Parameters(string title){var m=Regex.Match(title,@"(\d+(?:\.\d+)?)B\b");return m.Success?double.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture):null;}
    internal string ModelTitle=>ModelStore.SummaryFor(settings.Summary.Model)?.Title??settings.Summary.Model;
    internal bool SmallModel=>ModelInstalled&&Parameters(ModelTitle) is double b&&b<SmallModelLimit;
    // Below this share the notes cover so little of a question that it may not be about the program (measured 2026-12-31 with 60 questions).
    internal const double SureFit=.62,LeastFit=.3;
    // A single known word is enough when it is the whole question ("Glossary?"), not in a sentence ("How old are you?").
    static bool Sure(string question,double fit)=>fit>=SureFit&&(HelpNotes.Words(question).Distinct().Count()>1||question.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<=2);
    readonly HashSet<string> notAboutApp=new();string? lastLanguage; // questions of this conversation that were not about the program
    internal async Task<HelpAnswer> Ask(string question,IReadOnlyList<(string Question,string Answer)> earlier,Action<string> partial,Action<string> status,CancellationToken token){
        if(earlier.Count==0){notAboutApp.Clear();lastLanguage=null;}
        string language=lastLanguage=HelpNotes.Language(question,lastLanguage);
        if(HelpNotes.Serious(question,false) is {} serious)return new(serious,[],false);
        // A follow-up ("and in German?") keeps the two best notes of the question before it and adds what both questions together find.
        bool follow=earlier.Count>0&&(HelpNotes.FollowUp(question)||HelpLanguage.Wish(question)!=null);IReadOnlyList<HelpNote> notes;bool about=false;
        bool before=earlier.Count>0&&notAboutApp.Contains(earlier[^1].Question);string search=question;
        if(follow&&before&&(HelpLanguage.Wish(question)!=null||HelpNotes.Find(question,out double alone).Count==0||!Sure(question,alone))){notAboutApp.Add(question);return await OffTopic(earlier[^1].Question+" "+question,language,partial,status,token,HelpLanguage.Wish(question)!=null?null:question);}
        if(follow&&!before)notes=HelpNotes.Find(earlier[^1].Question).Take(2).Concat(HelpNotes.Find(earlier[^1].Question+" "+question)).Distinct().Take(3).ToArray();
        else{
            // The notes exist in German and English; a question in another language is translated for the search only.
            if(ModelInstalled&&language is not ("German" or "English"))search=await Write(HelpNotes.TranslateInstructions,question,_=>{},status,token,0,80,"helper question");
            notes=HelpNotes.Find(search,out double fit);
            // The model decides when the notes cover only a part of the question; without a model the share decides alone.
            if(!Sure(search,fit)){
                string topic=ModelInstalled?await Write(HelpNotes.TopicInstructions,HelpNotes.TopicPrompt(search),_=>{},status,token,0,4,"helper topic"):"";
                if(topic.Contains("LIFE",StringComparison.OrdinalIgnoreCase)||topic.Length==0&&fit<LeastFit)notes=[];
                else if(notes.Count==0&&topic.Contains("PROGRAM",StringComparison.OrdinalIgnoreCase))about=true;
            }
        }
        // Nothing fits: a question that is not about the program gets a funny reply.
        // About the program, but no note says anything about it: the model says so and points to the manual, in the language of the question.
        if(notes.Count==0&&!about){notAboutApp.Add(question);return await OffTopic(question,language,partial,status,token,search.Length>0?search:null);}
        if(!ModelInstalled)return new(HelpNotes.Plain(notes,question,settings,language),notes,false);
        string answer=HelpNotes.Clean(await Write(HelpNotes.Instructions,HelpNotes.Prompt(question,notes,earlier,settings,language),value=>partial(HelpNotes.Clean(value)),status,token,.1,400));
        bool usable=!HelpNotes.Useless(answer,question);return new(usable?answer:HelpNotes.Plain(notes,question,settings,language),notes,usable);
    }
    // One call of the summary model. With a name it is a helping step: when it fails, the answer goes on without it.
    async Task<string> Write(string instructions,string prompt,Action<string> partial,Action<string> status,CancellationToken token,double temperature,int maxTokens,string? optional=null){
        state=status;
        try{
            if(AnswerForTest!=null)return await AnswerForTest(instructions,prompt,partial,token);
            var m=await Ready();if(!m.IsLoaded)status("Loading the summary model …");
            return await m.Rewrite(instructions,prompt,partial,token,temperature,maxTokens);
        }catch(Exception fault) when(optional!=null&&fault is not OperationCanceledException){Faults.Note(optional,fault);return "";}
    }
    async Task<HelpAnswer> OffTopic(string question,string language,Action<string> partial,Action<string> status,CancellationToken token,string? search=null){
        if(HelpNotes.Serious(question,true) is {} serious)return new(serious,[],false);
        if(ModelInstalled){
            // 0.15.6.3: models below 6B are no comedians (Qwen3.5 2B wrote confused sentences and refused, measured 2026-12-31): they get a
            // written reply on the subject; in other languages than German and English the model only translates it.
            if(SmallModel){
                string written=HelpNotes.StockRemark(search??question,language=="German");
                string own=language is "German" or "English"?written:HelpNotes.Remark(await Write(HelpNotes.TranslateRemark,written+"\n\n"+HelpLanguage.OrderFor(language),v=>partial(HelpNotes.Remark(v)),status,token,.1,170,"helper remark"));
                return new(own.Length>0?own:written,[],own!=written,true);
            }
            string remark=HelpNotes.Remark(await Write(HelpNotes.OffTopicInstructions,HelpNotes.OffTopicPrompt(question,language),v=>partial(HelpNotes.Remark(v)),status,token,.8,170,"helper remark"));
            if(remark.Length>0)return new(remark,[],true,true);
        }
        return new(HelpNotes.StockRemark(search??question,language=="German"),[],false,true);
    }
    SummaryModel Model()=>model??=new SummaryModel(settings.Summary,message=>state?.Invoke(message));
    // A question asked while the model is still loading waits for that load instead of starting a second one.
    Task preparing=Task.CompletedTask;
    async Task<SummaryModel> Ready(){try{await preparing;}catch(Exception){}return Model();}
    // 0.14.0.0 (user request 2026-12-09): the model is loaded when the helper opens, so the first answer comes without waiting, and unloaded
    // when it closes. The helper runs its own model process; a model loaded for the meeting summary stays loaded (ModelResidency counts owners).
    internal string ModelId=>ModelStore.SummaryFor(settings.Summary.Model)?.Id??settings.Summary.Model;
    internal bool Preparing {get;private set;}int opens;
    internal Task Prepare(Action<string>? status=null){
        opens++;if(!ModelInstalled||AnswerForTest!=null)return Task.CompletedTask;if(status!=null)state=status;var m=Model();if(m.IsLoaded||Preparing)return preparing;
        unload?.Cancel();var cancel=unload=new CancellationTokenSource();
        async Task Load(){Preparing=true;Changed?.Invoke();try{await m.Prepare(cancel.Token);}catch(Exception fault){Faults.Note("loading the helper model",fault);}finally{Preparing=false;Changed?.Invoke();}}
        return preparing=Load();
    }
    internal async Task Release(){
        unload?.Cancel();var m=model;if(m==null)return;int opened=opens;
        try{await preparing;}catch(Exception){}
        if(opened!=opens)return; // opened again meanwhile: keep the model
        try{await m.Unload();}catch(Exception fault){Faults.Note("unloading the helper model",fault);}Changed?.Invoke();
    }
    // Raised when the helper's model starts or stops loading (the chip in the helper panel shows it).
    internal event Action? Changed;
    public async ValueTask DisposeAsync(){unload?.Cancel();if(model!=null)try{await model.DisposeAsync();}catch(Exception){}model=null;}
}
