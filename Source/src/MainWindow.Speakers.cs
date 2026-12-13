using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
namespace TkaScribe;
// Speaker labels on both channels, speaker blocks, and the names typed in for the speakers during a meeting.
internal sealed partial class MainWindow
{
    // Speaker recognition: labels appear as "Computer audio · Speaker 2" (microphone and computer audio) and are refined once more at Stop.
    // Names typed into the speaker names window replace "Speaker n" everywhere, live and in the saved files.
    SpeakerTracker? speakerTracker;readonly Dictionary<(Guid,int,long),int> speakerOf=new();bool speakersRefined;
    readonly Dictionary<int,string> speakerNames=new();SpeakerNamesWindow? namesWindow;int speakersSeen;
    // Permanent voice prints (voice-profiles.json): names suggested from them (shown with "?" until confirmed), suggestions the user cleared, the final voices of the finished meeting and what was already learned from it.
    bool voiceProblemShown;readonly HashSet<int> speakerSuggested=new(),speakerRejected=new();DateTime lastSuggestion=DateTime.MinValue;
    IReadOnlyDictionary<int,IReadOnlyList<float[]>>? finalClips;readonly Dictionary<int,int> sampleCursor=new();readonly HashSet<(int,string)> learnedTraits=new();IReadOnlyList<(int Speaker,int Stream,float[] Voice,double Seconds)>? finalVoices;readonly HashSet<(int,string)> learned=new();
    internal VoiceProfiles VoiceProfileStore=>VoiceProfiles.Shared;internal bool SpeakerSuggested(int speaker)=>speakerSuggested.Contains(speaker);
    // Button next to the transcript tools; a dot on it says that new speakers were detected.
    readonly Button speakerButton=IconButton("","Speaker names …");readonly Border speakerBadge=new(){Width=9,Height=9,CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-1,-1,0),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    // Only speakers that hold at least one paragraph (2026-11-29): a number the recognizer gave out and later moved away from every paragraph is not listed.
    internal IReadOnlyList<int> PresentSpeakers=>speakerOf.Values.Distinct().Order().ToArray();
    int SpeakerCount=>speakerOf.Values.Distinct().Count();
    // A suggestion from a saved voice stays out of the transcript until it is confirmed; the names window shows it in light grey.
    string ConfirmedName(int speaker)=>speakerSuggested.Contains(speaker)?"":speakerNames.GetValueOrDefault(speaker,"");
    string SuggestionOf(int speaker)=>speakerSuggested.Contains(speaker)?speakerNames.GetValueOrDefault(speaker,""):"";
    internal void RejectSuggestion(int speaker){if(!speakerSuggested.Remove(speaker))return;speakerNames.Remove(speaker);speakerRejected.Add(speaker);RefreshSpeaker(speaker);namesWindow?.RefreshList();}
    void SetUpSpeakerButton(){
        AppTheme.Bind(speakerBadge,Border.BackgroundProperty,"Orange");speakerButton.Name="SpeakerNames";
        var icon=speakerButton.Content as UIElement;speakerButton.Content=null; // the icon moves into a grid that also holds the dot
        var content=new Grid();if(icon!=null)content.Children.Add(icon);content.Children.Add(speakerBadge);speakerButton.Content=content;
        speakerButton.Click+=(_,_)=>OpenSpeakerNames();UpdateSpeakerButton();
    }
    void UpdateSpeakerButton(){
        speakerButton.Visibility=settings.Speakers&&!simple?Visibility.Visible:Visibility.Collapsed;
        bool fresh=SpeakerCount>speakersSeen&&!(namesWindow?.IsVisible??false);speakerBadge.Visibility=fresh?Visibility.Visible:Visibility.Collapsed;
        string tip=fresh?$"Speaker names · {SpeakerCount-speakersSeen} new speaker{(SpeakerCount-speakersSeen==1?"":"s")} detected, click to name":SpeakerCount==0?"Speaker names · no speaker detected yet":"Speaker names";
        speakerButton.ToolTip=tip;System.Windows.Automation.AutomationProperties.SetName(speakerButton,tip);
    }
    internal void OpenSpeakerNames(){
        if(namesWindow!=null&&namesWindow.IsVisible){namesWindow.Activate();return;}
        var window=new SpeakerNamesWindow(AppTheme.Mode(this),()=>PresentSpeakers,ConfirmedName,SetSpeakerName,SuggestionOf,ConfirmSpeaker,HasSpeakerSample,PlaySpeakerSample,RejectSuggestion){Owner=this};namesWindow=window;speakersSeen=SpeakerCount;
        window.Closed+=(_,_)=>{if(ReferenceEquals(namesWindow,window))namesWindow=null;VoiceSnippet.Stop();LearnConfirmedVoices();UpdateSpeakerButton();};
        WindowPlacement.PlaceNear(window,this,speakerButton);window.Show();UpdateSpeakerButton();
    }
    // Finished paragraphs with several speakers are cut into one block per speaker before they are shown (see SpeakerTracker.TrySplit).
    void SplitOrApply(TranscriptEvent e){var tracker=speakerTracker;if(tracker!=null&&tracker.TrySplit(e,Apply))return;Apply(e);}
    string SourceLabel(TranscriptEvent e){
        if(e.streamId==NoteStream)return "Recording note";string channel=e.streamId==0?"Microphone":"Computer audio";
        return speakerOf.TryGetValue((e.sessionId,e.streamId,e.segmentId),out int speaker)?channel+" · "+SpeakerLabel(speaker):channel;
    }
    string MetaText(TranscriptEvent e)=>$"{(e.timestampQuality=="estimated"?"≈ ":"")}{Stamp(e):HH:mm:ss}  ·  {SourceLabel(e)}  ·  {(e.kind=="partial"?"in progress":"final")}";
    void RefreshMeta(Guid session,int stream,long segment){if(rows.TryGetValue((session,stream,segment),out var row)&&segments.TryGet(session,stream,segment,out var e)){row.Meta.Text=Localization.T(MetaText(e));RefreshTranslationHead((session,stream,segment));}}
    void SpeakerChanged(Guid session,int stream,long segment,int speaker,bool refined=false){
        if(speakersRefined&&!refined)return;speakerOf[(session,stream,segment)]=speaker;RefreshMeta(session,stream,segment);if(speakerTracker!=null&&!speakersRefined)SuggestSpeakers(speakerTracker);
        if(namesWindow is {IsVisible:true} window){speakersSeen=SpeakerCount;window.RefreshList();}
        UpdateSpeakerButton();
    }
    // Name of a speaker (empty = the number is shown again); the paragraphs of that speaker are updated.
    internal void SetSpeakerName(int speaker,string text){
        // Typing is a decision of the user: it confirms the name; clearing a suggested name rejects it for this meeting.
        bool wasSuggestion=speakerSuggested.Remove(speaker);
        if(string.IsNullOrWhiteSpace(text)){speakerNames.Remove(speaker);if(wasSuggestion)speakerRejected.Add(speaker);}else{speakerNames[speaker]=text.Trim();speakerRejected.Remove(speaker);}
        RefreshSpeaker(speaker);
    }
    // Speech samples: the clearest clip of a speaker, from the running meeting or (after Stop) from the finished one. Playing one while recording would put it into the transcript.
    internal bool RecordingActive=>engine!=null||paused||busy||capturing;
    bool HasSpeakerSample(int speaker)=>finalClips!=null?finalClips.ContainsKey(speaker):(speakerTracker?.Snippets(speaker,1).Count??0)>0;
    internal void PlaySpeakerSample(int speaker){
        if(RecordingActive){SetStatus("Samples cannot be played while recording · the sound would be transcribed");return;}
        // every click plays the next of up to three samples
        var clips=finalClips!=null?finalClips.GetValueOrDefault(speaker):speakerTracker?.Snippets(speaker);
        if(clips==null||clips.Count==0){SetStatus("No clear speech sample of this speaker yet");return;}
        int turn=sampleCursor.GetValueOrDefault(speaker)%clips.Count;sampleCursor[speaker]=turn+1;VoiceSnippet.PlayClip(clips[turn]);if(clips.Count>1)SetStatus($"Sample {turn+1} of {clips.Count}");
    }
    void RefreshSpeaker(int speaker){foreach(var pair in speakerOf.Where(p=>p.Value==speaker).ToArray())RefreshMeta(pair.Key.Item1,pair.Key.Item2,pair.Key.Item3);}
    // The check mark in the names window: the suggested name is right.
    internal void ConfirmSpeaker(int speaker){if(!speakerSuggested.Remove(speaker))return;RefreshSpeaker(speaker);namesWindow?.RefreshList();LearnConfirmedVoices();}
    // Looks for known voices among the unnamed speakers of the running (or just finished) meeting and suggests their names. A suggestion is only a suggestion:
    // it never replaces a name the user typed, and a person is suggested for at most one speaker per meeting (the closer voice wins).
    internal bool WouldSuggestNames=>!simple&&settings.SuggestSpeakerNames;
    void SuggestSpeakers(SpeakerTracker tracker,bool force=false){
        if(!WouldSuggestNames)return; // names and suggestions belong to the extended view; off by default
        if(!force&&(DateTime.UtcNow-lastSuggestion).TotalSeconds<3)return;lastSuggestion=DateTime.UtcNow;
        try{
            var store=VoiceProfileStore;if(store.Problem!=null){if(!voiceProblemShown){voiceProblemShown=true;SetStatus("Voice profiles are not used · "+store.Problem);}return;}if(store.Profiles.Count==0)return;
            var best=new Dictionary<int,(string Name,double Similarity)>();
            foreach(var voice in tracker.Voices()){
                if(voice.Seconds<VoiceProfiles.MinSuggestSeconds||speakerRejected.Contains(voice.Speaker))continue;
                if(speakerNames.ContainsKey(voice.Speaker)&&!speakerSuggested.Contains(voice.Speaker))continue;
                if(store.Match(voice.Voice) is {} match&&(!best.TryGetValue(voice.Speaker,out var old)||match.Similarity>old.Similarity))best[voice.Speaker]=match;
            }
            foreach(var group in best.GroupBy(p=>p.Value.Name,StringComparer.OrdinalIgnoreCase).ToArray()){var keep=group.OrderByDescending(p=>p.Value.Similarity).First().Key;foreach(var other in group.Where(p=>p.Key!=keep))best.Remove(other.Key);}
            var confirmed=speakerNames.Where(p=>!speakerSuggested.Contains(p.Key)).Select(p=>p.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changed=new List<int>();
            foreach(int speaker in speakerSuggested.ToArray())if(!best.ContainsKey(speaker)){speakerSuggested.Remove(speaker);speakerNames.Remove(speaker);changed.Add(speaker);}
            foreach(var (speaker,match) in best){
                if(confirmed.Contains(match.Name)||speakerSuggested.Contains(speaker)&&speakerNames.GetValueOrDefault(speaker)==match.Name)continue;
                speakerNames[speaker]=match.Name;speakerSuggested.Add(speaker);changed.Add(speaker);
            }
            if(changed.Count==0)return;foreach(int speaker in changed)RefreshSpeaker(speaker);namesWindow?.RefreshList();UpdateSpeakerButton();
        }catch(Exception ex){SetStatus("Voice profiles: "+ex.Message);}
    }
    // After the meeting: every speaker whose name the user typed or confirmed adds its voice print to that person (once per speaker and name).
    void LearnConfirmedVoices(){
        var voices=finalVoices;if(voices==null||!speakersRefined)return;
        try{
            var store=VoiceProfileStore;var names=new List<string>();
            foreach(var voice in voices){
                if(!speakerNames.TryGetValue(voice.Speaker,out var name)||speakerSuggested.Contains(voice.Speaker)||string.IsNullOrWhiteSpace(name)||!learned.Add((voice.Speaker*2+voice.Stream,name.Trim().ToLowerInvariant())))continue;
                string source=voice.Stream==0?"Microphone":"Computer audio",device=((voice.Stream==0?microphone.SelectedItem:playback.SelectedItem) as AudioDevice)?.Name??"";
                if(store.Learn(name,voice.Voice,source,device,voice.Seconds,finalClips?.GetValueOrDefault(voice.Speaker)?.FirstOrDefault()))names.Add(name.Trim());
            }
            // samples and voice characteristics once per speaker and name
            foreach(int speaker in voices.Select(v=>v.Speaker).Distinct().ToArray()){
                if(!speakerNames.TryGetValue(speaker,out var person)||speakerSuggested.Contains(speaker)||string.IsNullOrWhiteSpace(person)||!learnedTraits.Add((speaker,person.Trim().ToLowerInvariant())))continue;
                VoiceTraits.Measurement? audio=null;if(finalClips?.GetValueOrDefault(speaker) is {} clips){if(store.AddSamples(person,clips)>0)names.Add(person.Trim());audio=VoiceTraits.Measure(clips);}
                var (words,minutes,language)=SpeechOf(speaker);store.AddTraits(person,audio,words,minutes,language);names.Add(person.Trim());
            }
            if(names.Count==0)return;store.Save();SetStatus("Voice profile updated · "+string.Join(", ",names.Distinct()));
        }catch(Exception ex){SetStatus("Voice profiles could not be saved: "+ex.Message);}
    }
    // Words, minutes of speech and language of one speaker, from the finished paragraphs of the meeting (short interjections are left out).
    (double Words,double Minutes,string? Language) SpeechOf(int speaker){
        var texts=new List<string>();double words=0,ms=0;
        foreach(var e in segments.Ordered){
            if(e.kind!="final"||string.IsNullOrWhiteSpace(e.text)||!speakerOf.TryGetValue((e.sessionId,e.streamId,e.segmentId),out int s)||s!=speaker)continue;
            int n=e.text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length;if(n<3||e.endMs<=e.startMs)continue;words+=n;ms+=e.endMs-e.startMs;texts.Add(e.text);
        }
        string? language=null;if(texts.Count>0){var (found,sure)=LanguageDetector.Detect(texts);if(sure)language=found;}
        return (words,ms/60000,language);
    }
    void ResetSpeakers(){
        LearnConfirmedVoices();finalVoices=null;finalClips=null;VoiceSnippet.Stop();learned.Clear();learnedTraits.Clear();sampleCursor.Clear();speakerSuggested.Clear();speakerRejected.Clear();
        speakerTracker?.Dispose();speakerTracker=null;speakerOf.Clear();speakerNames.Clear();speakersRefined=false;speakersSeen=0;namesWindow?.Close();namesWindow=null;UpdateSpeakerButton();
    }
    SpeakerTracker? StartSpeakerTracker(){
        ResetSpeakers();
        if(!settings.Speakers||mic.IsChecked!=true&&loop.IsChecked!=true)return null;
        if(!SpeakerEmbedder.Available){SetStatus("Speaker model not found · transcribing without speaker labels");return null;}
        try{var tracker=new SpeakerTracker();tracker.Labeled+=(session,stream,segment,speaker)=>Dispatcher.InvokeAsync(()=>SpeakerChanged(session,stream,segment,speaker));return speakerTracker=tracker;}
        catch(Exception ex){SetStatus("Speaker recognition is unavailable: "+ex.Message);return null;}
    }
    // After Stop all voices are clustered once more. That can renumber the speakers, so every name follows its voice to the new number.
    async Task RefineSpeakers(){
        var tracker=speakerTracker;if(tracker==null)return;speakerTracker=null;
        try{
            finishStage="Assigning speakers …";UpdateFinishing();var changes=await tracker.RefineAsync();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);speakersRefined=true; // blocks reported by the worker are shown first
            var before=speakerOf.ToDictionary(p=>p.Key,p=>p.Value);foreach(var change in changes)speakerOf[(change.Session,change.Stream,change.Segment)]=change.Speaker;
            // Only names the user typed or confirmed follow their voice to the new numbers; suggestions are made again from the final voice prints.
            var pairs=before.Select(p=>(p.Value,speakerOf[p.Key])).ToArray();
            var named=SpeakerNames.Remap(pairs,speakerNames.Where(p=>!speakerSuggested.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value));
            var rejected=SpeakerNames.Remap(pairs,speakerRejected.ToDictionary(i=>i,_=>"x"));
            speakerNames.Clear();foreach(var (index,name) in named)speakerNames[index]=name;speakerSuggested.Clear();speakerRejected.Clear();foreach(int index in rejected.Keys)speakerRejected.Add(index);
            finalVoices=tracker.Voices();finalClips=tracker.Clips();SuggestSpeakers(tracker,true);
            foreach(var key in speakerOf.Keys.ToArray())RefreshMeta(key.Item1,key.Item2,key.Item3);
            if(namesWindow is {IsVisible:true} window){speakersSeen=SpeakerCount;window.RefreshList(true);}
            UpdateSpeakerButton();LearnConfirmedVoices();
        }
        catch(Exception ex){SetStatus("Speaker labels could not be refined: "+ex.Message);}
        finally{tracker.Dispose();}
    }
}
