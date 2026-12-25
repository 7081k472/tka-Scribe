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
internal sealed record HelpAnswer(string Text,IReadOnlyList<HelpNote> Notes,bool FromModel){internal string? Setting=>Notes.FirstOrDefault(n=>n.Set!=null)?.Set;}
// What is set now on this PC, page by page, in the words of the settings window (read from tka-Scribe.json, the configuration file).
internal static class HelpSettings
{
    internal static int Page(string name)=>Array.IndexOf(SettingsWindow.PageNames,name);
    static string OnOff(bool on)=>on?"on":"off";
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
    static IReadOnlyList<HelpNote>? all;static (HashSet<string> Head,HashSet<string> Body)[]? index;static Dictionary<string,int>? frequency;
    static string? language;
    // 0.15.0.1: the notes of the program language (assets/help/help-de.json for German).
    internal static IReadOnlyList<HelpNote> All{get{if(language!=ProgramLanguage.Code){language=ProgramLanguage.Code;all=null;index=null;frequency=null;}return all??=Load();}}
    static IReadOnlyList<HelpNote> Load(){
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(ProgramLanguage.HelpResource)??throw new FileNotFoundException("The help notes are missing from the application.");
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
    static void Build(){
        if(index!=null)return;var notes=All;
        index=notes.Select(n=>(new HashSet<string>(Words(n.Title+" "+string.Join(" ",n.Questions)+" "+n.Keys)),new HashSet<string>(Words(n.Answer)))).ToArray();
        frequency=new();foreach(var (head,body) in index)foreach(var w in head.Union(body))frequency[w]=frequency.GetValueOrDefault(w)+1;
    }
    // The notes that fit a question best (at most count, at least half as good as the best; none when no word of the question appears in
    // any note). Words in the title, the sample questions and the keywords count twice as much as words in the answer.
    internal static IReadOnlyList<HelpNote> Find(string question,int count=3){
        Build();var notes=All;var words=Words(question).Distinct().ToArray();if(words.Length==0)return [];
        var scores=new double[notes.Count];
        foreach(var word in words){
            int df=frequency!.Where(f=>Match(f.Key,word)).Select(f=>f.Value).DefaultIfEmpty(0).Max();if(df==0)continue;
            double idf=Math.Log(1+notes.Count/(double)df);
            for(int i=0;i<notes.Count;i++){var (head,body)=index![i];double h=head.Max(w=>Similarity(w,word)),b=body.Count==0?0:body.Max(w=>Similarity(w,word));scores[i]+=Math.Max(2*h,b)*idf;}
        }
        double best=scores.Max();if(best<=0)return [];
        return Enumerable.Range(0,notes.Count).Where(i=>scores[i]>=best*.5).OrderByDescending(i=>scores[i]).Take(count).Select(i=>notes[i]).ToArray();
    }
    // A follow-up such as "and in German?" or "und wie stelle ich die Sprache um?" refers to the question before.
    internal static bool FollowUp(string question)=>Regex.IsMatch(question.Trim().ToLowerInvariant(),@"^(und|and|also|auch|dann|then|what about|how about|und wenn|and if|aber|but|geht das|is that|ok|okay)\b");
    // The language of a question: German when it has umlauts or typical German words, otherwise English (the app and the notes are English).
    static readonly HashSet<string> GermanWords=new(StringComparer.Ordinal){"wie","wo","warum","was","ich","ist","das","der","die","und","nicht","kann","ein","eine","mein","meine","wird","werden","bei","mit","auf","für","geht","gibt","man","bitte","welche","welches","sich","mir","mich","wenn","dann","auch","noch","nur"};
    internal static string Language(string question){var lower=question.ToLowerInvariant();if(lower.IndexOfAny(['ä','ö','ü','ß'])>=0)return "German";int german=Regex.Matches(lower,@"\p{L}+").Count(m=>GermanWords.Contains(m.Value));return german>=1?"German":"English";}
    internal const string NothingFoundGerman="Ich helfe nur bei Fragen zur Bedienung von tka-Scribe und habe dazu nichts in meinen Hilfenotizen gefunden. Das Handbuch (das Logo oben links) beschreibt alle Teile des Programms.";
    internal const string NothingFound="I can only help with questions about using tka-Scribe, and I found nothing about that in my help notes. The manual (the logo at the top left) describes every part of the program.";
    // 0.14.0.0 (user request 2026-12-09): a question that is not about tka-Scribe gets the note that the helper is only for tka-Scribe and a
    // witty, slightly ironic remark. The model writes only the remark (one sentence, no answer to the question); the first sentence is fixed.
    internal const string OffTopicGerman="Da muss ich passen: Ich bin nur für Fragen zu tka-Scribe zuständig.";
    internal const string OffTopic="I have to pass on that one: I only answer questions about tka-Scribe.";
    internal const string OffTopicInstructions="You are Scribe Helper, a small, friendly help figure inside the Windows program tka-Scribe (it records, transcribes, translates and summarizes meetings and dictations). "+
        "The user asked something that has nothing to do with tka-Scribe. You do NOT answer it. Write exactly one short, witty, slightly ironic sentence about the question or about being a very specialised helper. "+
        "No facts, no advice, no answer to the question, nothing rude, no Markdown, no emojis, no dashes. At most 25 words.";
    internal static string OffTopicPrompt(string question,bool german)=>"QUESTION:\n"+question.Trim()+(german?"\n\nSchreibe den einen Satz auf Deutsch.":"\n\nWrite the one sentence in English.");
    // The first sentence of what the model wrote, without quotes or Markdown (small models sometimes add more).
    internal static string Remark(string text){
        text=Clean(text).Trim().Trim('"','„','“','”','\'');if(text.Length==0)return "";
        var m=Regex.Match(text,@"^.+?[.!?…](?=\s|$)",RegexOptions.Singleline);string first=(m.Success?m.Value:text).Replace('\n',' ').Trim();
        return first.Length>220?first[..217].TrimEnd()+" …":first;
    }
    static readonly string[] StockGerman=["Ich höre zwar den ganzen Tag zu, verstehen tue ich aber nur tka-Scribe.","Meine Allgemeinbildung passt leider komplett in eine Hilfenotiz.","Ich bin Spezialist. Ein sehr, sehr enger Spezialist.","Für alles andere gibt es Suchmaschinen, Kollegen und notfalls Kaffee.","Ich würde ja gern helfen, aber dann müsste ich mein Fachgebiet um etwa alles erweitern."];
    static readonly string[] Stock=["I listen all day, but tka-Scribe is the only thing I truly understand.","My general knowledge fits neatly into a single help note.","I am a specialist. A very, very narrow specialist.","For everything else there are search engines, colleagues and, in emergencies, coffee.","I would love to help, but that would mean widening my field to roughly everything."];
    internal static string StockRemark(string question,bool german){var list=german?StockGerman:Stock;int i=(int)((uint)question.Trim().ToLowerInvariant().Aggregate(17,(h,c)=>h*31+c)%(uint)list.Length);return list[i];}
    // The small summary models answer reliably when they only carry over what a note says. So the model gets the fitting notes and the task to
    // answer from the first one that fits, translated into the language of the question and shortened, with nothing added.
    internal static string Instructions=>"You are Scribe Helper, the help assistant inside the Windows program tka-Scribe. "+
        "You receive HELP NOTES and a QUESTION. Answer the question by carrying over the facts of the note that fits best: translate them into the language of the question (a German question gets a German answer) and shorten them. "+
        "Add nothing that is not written in the notes: no screen positions, no extra steps, no guesses, no general knowledge. "+
        (Localization.IsGerman?"Keep the names of buttons, menus, settings and shortcuts exactly as written in the notes, in German, because the program itself is shown in German (for example Aufnahme starten or Einstellungen › Diktat). ":"Keep the names of buttons, menus, settings and shortcuts exactly as written in the notes, in English, because the program itself is in English (for example Start recording or Settings › Dictation). ")+
        "CURRENT SETTINGS lists what is set on this PC right now (from its configuration file): when the question is about a shortcut, an interval, a length or another setting, say what it is set to now and where it is changed. "+
        "At most four sentences, plain text without Markdown. If no note fits the question, answer only that you can help with questions about tka-Scribe and point to the manual (the logo at the top left).";
    // The current values of the settings pages the notes name (at most two pages).
    internal static IReadOnlyList<(string Page,IReadOnlyList<string> Facts)> Current(IReadOnlyList<HelpNote> notes,AppSettings? settings)=>settings==null?[]:notes.Where(n=>n.Set!=null).Select(n=>n.Set!).Distinct().Take(2).Select(p=>(p,HelpSettings.Facts(settings,p))).Where(x=>x.Item2.Count>0).ToArray();
    internal static string Prompt(string question,IReadOnlyList<HelpNote> notes,IReadOnlyList<(string Question,string Answer)> earlier,AppSettings? settings=null){
        var text=new StringBuilder("HELP NOTES:\n");
        if(notes.Count==0)text.Append("(no note fits this question)\n");
        for(int i=0;i<notes.Count;i++)text.Append('[').Append(i+1).Append("] ").Append(notes[i].Title).Append('\n').Append(notes[i].Answer).Append("\n\n");
        var current=Current(notes,settings);
        if(current.Count>0){text.Append("CURRENT SETTINGS:\n");foreach(var (page,facts) in current){text.Append(SettingsWindow.PagePath(HelpSettings.Page(page))).Append(":\n");foreach(var f in facts)text.Append("- ").Append(f).Append('\n');}text.Append('\n');}
        var recent=earlier.TakeLast(1).ToArray();
        if(recent.Length>0){text.Append("EARLIER IN THIS CHAT:\n");foreach(var (q,a) in recent)text.Append("Q: ").Append(q).Append("\nA: ").Append(a.Length>400?a[..400]+" …":a).Append('\n');text.Append('\n');}
        text.Append("QUESTION:\n").Append(question.Trim());
        // Small models tend to copy the English notes; the language is named once more at the very end.
        string language=Language(question);
        return text.Append(language=="German"?(Localization.IsGerman?"\n\nAntworte auf Deutsch, in ganzen Sätzen. Übernimm die Namen von Schaltflächen, Menüs und Einstellungen genau so, wie sie in den Notizen stehen.":"\n\nAntworte auf Deutsch, in ganzen Sätzen. Behalte die englischen Namen von Schaltflächen, Menüs und Einstellungen bei."):"\n\nWrite the answer in English.").ToString();
    }
    // Answers without a model: the best note as it is.
    internal static string Plain(IReadOnlyList<HelpNote> notes,string question="",AppSettings? settings=null){
        if(notes.Count==0)return Language(question)=="German"?NothingFoundGerman:NothingFound;
        var current=Current([notes[0]],settings);
        return current.Count==0?notes[0].Answer:notes[0].Answer+"\n\nSet on this PC now: "+string.Join(" · ",current[0].Facts)+".";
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
    internal async Task<HelpAnswer> Ask(string question,IReadOnlyList<(string Question,string Answer)> earlier,Action<string> partial,Action<string> status,CancellationToken token){
        // A follow-up ("and in German?") keeps the two best notes of the question before it and adds what both questions together find.
        var notes=earlier.Count>0&&HelpNotes.FollowUp(question)?HelpNotes.Find(earlier[^1].Question).Take(2).Concat(HelpNotes.Find(earlier[^1].Question+" "+question)).Distinct().Take(3).ToArray():HelpNotes.Find(question);
        // Nothing fits (a question that is not about the program): the helper says it only helps with tka-Scribe and adds a witty remark
        // (0.14.0.0, user request 2026-12-09); the model writes the remark when it is installed, otherwise a stock one is used.
        if(notes.Count==0)return await OffTopic(question,partial,status,token);
        if(!ModelInstalled)return new(HelpNotes.Plain(notes,question,settings),notes,false);
        state=status;string prompt=HelpNotes.Prompt(question,notes,earlier,settings);
        string answer;
        if(AnswerForTest!=null)answer=await AnswerForTest(HelpNotes.Instructions,prompt,value=>partial(HelpNotes.Clean(value)),token);
        else{
            var m=await Ready();
            if(!m.IsLoaded)status("Loading the summary model …");
            answer=await m.Rewrite(HelpNotes.Instructions,prompt,value=>partial(HelpNotes.Clean(value)),token,temperature:.1,maxTokens:400);
        }
        answer=HelpNotes.Clean(answer);return new(answer.Length==0?HelpNotes.Plain(notes,question,settings):answer,notes,answer.Length>0);
    }
    async Task<HelpAnswer> OffTopic(string question,Action<string> partial,Action<string> status,CancellationToken token){
        bool german=HelpNotes.Language(question)=="German";string lead=german?HelpNotes.OffTopicGerman:HelpNotes.OffTopic;
        if(ModelInstalled){
            try{
                state=status;string ask=HelpNotes.OffTopicPrompt(question,german);string Joined(string v)=>lead+" "+HelpNotes.Remark(v);
                string remark=AnswerForTest!=null?await AnswerForTest(HelpNotes.OffTopicInstructions,ask,v=>partial(Joined(v)),token)
                    :await (await Ready()).Rewrite(HelpNotes.OffTopicInstructions,ask,v=>partial(Joined(v)),token,temperature:.8,maxTokens:90);
                remark=HelpNotes.Remark(remark);if(remark.Length>0)return new(lead+" "+remark,[],true);
            }catch(OperationCanceledException){throw;}catch(Exception fault){Faults.Note("helper remark",fault);}
        }
        return new(lead+" "+HelpNotes.StockRemark(question,german),[],false);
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
