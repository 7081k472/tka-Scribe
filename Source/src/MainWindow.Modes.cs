using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
namespace TkaScribe;

// Two views of the main window. "Simple" shows what is needed to transcribe and translate: the model list in the header, the two audio sources with their level, the translation switch with its language beside Start/Pause/Stop, the transcript with a few tools and the same footer as the extended view. "Extended" is the full window. Switching only changes what is visible:
// nothing that is running is stopped (Summary and Screens that are on keep running and are named in the footer), and the choice is saved (settings.UiMode).
internal sealed partial class MainWindow
{
    internal const string SimpleView="Simple",ExtendedView="Extended";
    // Tests and screenshots force a view regardless of the settings file.
    internal static string? ModeOverride;
    bool simple,applyingMode;
    readonly RadioButton simpleChoice=new(){Name="ViewSimple",Content="Simple",GroupName="UiMode"},extendedChoice=new(){Name="ViewExtended",Content="Extended",GroupName="UiMode"};
    readonly StackPanel translateRow=new(){Name="SimpleTranslationRow",Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,8,0),Visibility=Visibility.Collapsed};
    readonly ToggleButton simpleTranslate=new(){Name="SimpleTranslate",Content="Translate to",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0),ToolTip="Show a translation beside the transcript"};
    readonly ComboBox simpleLanguage=new(){Name="SimpleTranslationLanguage",Width=150,Height=30,FontSize=14,ToolTip="Output language of the translation"};
    readonly TextBlock extrasNote=new(){Name="ExtrasNote",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0),Visibility=Visibility.Collapsed};
    // Recognition accuracy (Parakeet model), extended view only: beside the line that describes the output.
    readonly DockPanel accuracyRow=new(){Name="AccuracyRow",Margin=new Thickness(0,0,0,8)};
    readonly ComboBox accuracyChoice=new(){Name="AccuracyQuick",Width=132,Height=30,FontSize=14,ItemsSource=new[]{RecognitionAccuracy.Fast,RecognitionAccuracy.Balanced,RecognitionAccuracy.Accurate,RecognitionAccuracy.Custom}};bool accuracyUpdating;
    readonly List<UIElement> extendedOnly=new();
    Action fitMeters=()=>{},fitPicker=()=>{};
    internal bool SimpleViewActive=>simple;
    // Labels of speakers: the simple view shows only "Speaker 1, 2, …"; names (typed by hand or suggested from a voice profile) belong to the extended view.
    static readonly Dictionary<int,string> NoNames=new();
    string SpeakerLabel(int speaker)=>simple?SpeakerNames.Label(speaker,NoNames):SpeakerNames.Label(speaker,speakerNames,speakerSuggested);
    // Called once at the end of the constructor, when every control exists.
    void SetUpModes(StackPanel head,DockPanel brand,StackPanel headerActions,StackPanel record,Grid topicField,Button versionLink,Grid foot,Grid sources,Border appHeader,bool preview){
        // the model picker takes the width the header has left (the view switch needs room): between 140 and 300 pixels
        // the model chip sits in the status bar since 0.12 and sizes itself
        void FitPicker(){}
        fitPicker=FitPicker;appHeader.SizeChanged+=(_,_)=>FitPicker();headerActions.SizeChanged+=(_,_)=>FitPicker();
        // switch in the header
        var corners=new[]{new CornerRadius(4,0,0,4),new CornerRadius(0,4,4,0)};var radios=new[]{simpleChoice,extendedChoice};string[] tips=["Simple view · transcription and translation","Extended view · all functions"],names=["Simple view","Extended view"];
        var modeSwitch=new StackPanel{Name="ViewSwitch",Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,12,0)};
        for(int i=0;i<2;i++){radios[i].SetResourceReference(StyleProperty,"SegmentRadio");radios[i].Tag=corners[i];radios[i].ToolTip=tips[i];AutomationProperties.SetName(radios[i],names[i]);modeSwitch.Children.Add(radios[i]);}
        // 0.12.9: the two views sit on one tinted track; the chosen one is a raised segment (no outlines).
        modeSwitch.Margin=new Thickness(0);var track=new Border{Name="ViewSwitchTrack",Child=modeSwitch,CornerRadius=new CornerRadius(8),Padding=new Thickness(2),Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Bottom};AppTheme.Bind(track,Border.BackgroundProperty,"HeaderGroup");
        headerActions.Children.Insert(0,track);if(helperButton!=null&&headerActions.Children.Contains(helperButton)){headerActions.Children.Remove(helperButton);headerActions.Children.Insert(0,helperButton);} // 0.12.9.18: the Scribe Helper walks right before the view switch
        simpleChoice.Checked+=(_,_)=>SetUiMode(SimpleView);extendedChoice.Checked+=(_,_)=>SetUiMode(ExtendedView);
        // translation switch and language at the left of the Start row (simple view; the row is empty there otherwise)
        simpleTranslate.SetResourceReference(StyleProperty,"SwitchToggle");AutomationProperties.SetName(simpleTranslate,"Translation");
        simpleLanguage.ItemsSource=TranslationLanguages.All.Select(x=>x.Name).ToArray();DefaultMark.Apply(simpleLanguage,x=>Equals(x,TranslationLanguages.Default));DefaultMark.Apply(accuracyChoice,x=>Equals(x,RecognitionAccuracy.Balanced));simpleLanguage.SelectedItem=settings.Translation.Language;AutomationProperties.SetName(simpleLanguage,"Translation output language");
        translateRow.Children.Add(simpleTranslate);translateRow.Children.Add(simpleLanguage);((Panel)record.Parent).Children.Insert(0,translateRow);
        simpleTranslate.Click+=(_,_)=>UserToggleTranslation(simpleTranslate.IsChecked==true);
        simpleLanguage.SelectionChanged+=(_,_)=>{if(simpleLanguage.SelectedItem is string name&&!Equals(translateTarget.SelectedItem,name))translateTarget.SelectedItem=name;};
        translateTarget.SelectionChanged+=(_,_)=>{if(translateTarget.SelectedItem is string name&&!Equals(simpleLanguage.SelectedItem,name))simpleLanguage.SelectedItem=name;};
        // what runs in the background is named at the right of the activity line (same footer in both views)
        AppTheme.Bind(extrasNote,TextBlock.ForegroundProperty,"Secondary");DockPanel.SetDock(extrasNote,Dock.Right);foot.Children.OfType<DockPanel>().First().Children.Insert(0,extrasNote);
        head.Children.Remove(outputMode);outputMode.Margin=new Thickness(0);outputMode.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(accuracyChoice,Dock.Right);AutomationProperties.SetName(accuracyChoice,"Transcription accuracy");accuracyRow.Children.Add(accuracyChoice);accuracyRow.Children.Add(outputMode); // 0.12: not shown in the main window any more (accuracy: Settings › Models; output: tooltip of the transcription chip)
        accuracyChoice.SelectionChanged+=(_,_)=>{
            if(accuracyUpdating||accuracyChoice.SelectedItem is not string level||level==RecognitionAccuracy.Custom)return;
            if(RecognitionSelectionLocked){RefreshAccuracy();return;}
            RecognitionAccuracy.Apply(settings.Recognition.Parakeet,level);try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}
            SetStatus($"Transcription accuracy {level} · applied from the next recording");RefreshAccuracy();
        };
        // everything that exists only in the extended view
        extendedOnly.AddRange(new UIElement[]{accuracyRow,record,topicField,searchMeetings,transcribeFiles}); // 0.12.1: the translation button sits in the transcript tools in both views; the summary chip shows only with the summary column open
        simple=(ModeOverride??settings.UiMode)==SimpleView;ApplyMode();
        // the translation column is restored as it was left (off for a new installation)
        if(!preview)Loaded+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>{if(settings.Translation.Enabled&&!translationOpen)ToggleTranslation(true,false);}),DispatcherPriority.ApplicationIdle);
    }
    internal string CurrentMode=>simple?SimpleView:ExtendedView;
    internal void SetUiMode(string mode){
        bool wantSimple=mode==SimpleView;if(applyingMode||wantSimple==simple)return;
        simple=wantSimple;settings.UiMode=wantSimple?SimpleView:ExtendedView;ApplyMode();
        try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}
    }
    // Translation switch of either view: the column opens or closes and the choice is remembered.
    void UserToggleTranslation(bool? open=null){
        ToggleTranslation(open);settings.Translation.Enabled=translationOpen;simpleTranslate.IsChecked=translationOpen;
        try{settings.Save();}catch(Exception ex){SetStatus(ex.Message);}
    }
    void ApplyMode(){
        foreach(var element in extendedOnly)element.Visibility=simple?Visibility.Collapsed:Visibility.Visible;
        translateRow.Visibility=Visibility.Collapsed; // 0.12.1: no translation switch beside Start any more (user decision 2026-12-02)
        applyingMode=true;try{simpleChoice.IsChecked=simple;extendedChoice.IsChecked=!simple;}finally{applyingMode=false;}
        translateTarget.Visibility=translationOpen?Visibility.Visible:Visibility.Collapsed;simpleTranslate.IsChecked=translationOpen;
        if(translateTarget.SelectedItem is string language&&!Equals(simpleLanguage.SelectedItem,language))simpleLanguage.SelectedItem=language;
        fitMeters();fitPicker();RefreshAccuracy();UpdateSpeakerButton();UpdateExtrasNote();
        if(simple){namesWindow?.Close();if(drawerOpen&&!drawerAnimating)ToggleSummary(false,true);}
        foreach(var key in speakerOf.Keys.ToArray())RefreshMeta(key.Item1,key.Item2,key.Item3);
    }
    // The accuracy choice is offered for the Parakeet model only and cannot change while a recording runs.
    void RefreshAccuracy(){
        bool parakeet=Models.IsParakeet(settings.Recognition.SelectedModel);accuracyChoice.Visibility=parakeet?Visibility.Visible:Visibility.Collapsed;
        string level=RecognitionAccuracy.Level(settings.Recognition.Parakeet);accuracyUpdating=true;try{accuracyChoice.SelectedItem=level;}finally{accuracyUpdating=false;}
        accuracyChoice.ToolTip=RecognitionAccuracy.Tip(level);accuracyChoice.IsEnabled=!RecognitionSelectionLocked;
    }
    // Design review only (--ui-preview ... --font <size> --recording --long): states for screenshots; nothing is saved.
    internal void PreviewState(int font,bool recording,bool longText){
        if(font>0){settings.FontSize=font;foreach(var r in rows.Values)r.Body.FontSize=font;ResizeTranslation();}
        if(recording){previewRecording=true;FoldSources();play.IsEnabled=false;pause.IsEnabled=stop.IsEnabled=true;state.Text="Recording";}
        if(longText)Apply(new(1,Guid.Empty,0,2,1,"final",9000,30000,"A much longer paragraph that fills several lines, so that wrapping, line height and the width of the text frame can be judged at the narrowest window and at a large text size, including a long_unbreakable_path_like_word_C:\\Users\\Name\\Documents\\Meetings\\2026\\Quarterly\\review.txt in the middle."));
    }    internal void UpdateExtrasNote(){
        var parts=new List<string>();if(settings.Summary.Enabled)parts.Add("Summary on");if(ScreensOn)parts.Add("Screens on");
        string text=simple?string.Join(" · ",parts):"";
        if(extrasNote.Text!=text&&extrasNote.Text!=Localization.T(text)){extrasNote.Text=text;extrasNote.ToolTip=text.Length==0?null:"Running in the background: "+text+". Switch to the extended view to change it.";}
        extrasNote.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }
}
