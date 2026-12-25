using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace TkaScribe;

// Regression checks for the simple and the extended view (run from --ui-test, once per colour scheme and mode).
internal sealed partial class MainWindow
{
    internal async Task CheckViewModes(Action<DependencyObject> flat,string themeMode){
        void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        static IEnumerable<DependencyObject> Tree(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var item in Tree(VisualTreeHelper.GetChild(parent,i)))yield return item;}
        static bool Inside(DependencyObject? item,DependencyObject parent){for(;item!=null;item=VisualTreeHelper.GetParent(item))if(ReferenceEquals(item,parent))return true;return false;}
        T Find<T>(string name) where T:FrameworkElement=>Tree(this).OfType<T>().Single(e=>e.Name==name);
        async Task Settled(){await Task.Delay(60);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
        async Task Until(Func<bool> ok,string message){for(int i=0;i<80&&!ok();i++)await Task.Delay(50);Require(ok(),message);}
        bool drawerWasOpen=drawerOpen;bool summaryWas=settings.Summary.Enabled;bool screensWas=ScreensOn;string languageWas=settings.Translation.Language;bool enabledWas=settings.Translation.Enabled;
        var header=Tree(this).OfType<Border>().Single(b=>b.Name=="AppHeader");
        try{
            if(translationOpen){UserToggleTranslation(false);await Until(()=>!translationAnimating,"Translation closes");}
            // 0.15.0.1 (user report 2026-12-12): switching from Simple to Extended must not widen the window; both views share the minimum width.
            if(drawerOpen){ToggleSummary(false,false);await Until(()=>!drawerAnimating,"The summary column closes");}
            SetUiMode(SimpleView);await Settled();Width=MinWidth;await Settled();double simpleWidth=ActualWidth,simpleMin=MinWidth;
            SetUiMode(ExtendedView);await Settled();await Settled();
            Console.WriteLine($"View widths: simple {simpleWidth:0} (minimum {simpleMin:0}), extended {ActualWidth:0} (minimum {MinWidth:0})");
            Require(Math.Abs(ActualWidth-simpleWidth)<1&&Math.Abs(MinWidth-simpleMin)<1,$"Simple to Extended keeps the window width ({simpleWidth:0} to {ActualWidth:0})");
            {var controls=(FrameworkElement)VisualTreeHelper.GetParent(Find<TextBox>("MeetingTopic").Parent as FrameworkElement ?? Find<TextBox>("MeetingTopic"));Require(controls.ActualHeight<=ControlHeight+1,$"The control row stays on one line at the narrowest width ({controls.ActualHeight:0})");
             var chips=Find<WrapPanel>("ModelChips");Require(LoadGroup==null||DockPanel.GetDock(LoadGroup)==Dock.Right,"Chips and load display stay on one line at the narrowest width");}
            if(drawerWasOpen){ToggleSummary(true,false);await Until(()=>!drawerAnimating,"The summary column opens again");}
            // 0.15.0.1: one monitor symbol per display (at most four) instead of the Screens switch; a click turns that display on and shows its number.
            {var shown=new List<int>();ScreenNumberShown=shown.Add;var chosenWas=settings.Screenshots.Screens;
             try{
                int count=Math.Min(MaxScreens,ScreenRecorder.PhysicalDisplays().Count);
                Require(screenButtons.Count==Math.Max(1,count)&&screenButtons.All(b=>b.IsVisible&&b.Content is Viewbox{Tag:"device-monitor"}&&b.Cursor==System.Windows.Input.Cursors.Hand),$"One monitor symbol per display ({screenButtons.Count} for {count})");
                SetAllScreens(false);await Settled();Require(!ScreensOn&&screenButtons.All(b=>b.Tag is false),"All monitor symbols are grey when no display is recorded");
                // 0.15.1.3: number inside each symbol, smaller buttons side by side, the display outlined while the pointer rests on its symbol
                Require(screenButtons.Select((b,i)=>ScreenDigit(b)?.Text==(i+1).ToString()&&b.Width==ScreenButtonSize&&b.Margin.Right==0).All(x=>x),"Each monitor symbol shows its display number, the symbols are small and close together");
                var hovered=new List<int>();ScreenHoverShown=hovered.Add;try{screenButtons[0].RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=System.Windows.Input.Mouse.MouseEnterEvent});screenButtons[0].RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=System.Windows.Input.Mouse.MouseLeaveEvent});}finally{ScreenHoverShown=null;}
                Require(hovered.SequenceEqual([1])&&screenButtons.All(b=>b.Tag is false),"Resting the pointer on a symbol shows which display it is, without choosing it");
                screenButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Settled();
                Require(ScreensOn&&settings.Screenshots.Screens!.SequenceEqual([1])&&screenButtons[0].Tag is true&&shown.SequenceEqual([1])&&Math.Abs(((SolidColorBrush)screenButtons[0].Foreground).Color.A-255)<1&&screenButtons[0].Foreground==FindResource("AccentLabel"),"A click records that display, colours its symbol and shows its number on it");
                screenButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Settled();Require(!ScreensOn&&screenButtons[0].Tag is false&&shown.Count==1,"A second click turns it off again without showing the number");
                for(int n=1;n<=ScreenRecorder.PhysicalDisplays().Count;n++){var number=ScreenNumberWindow.Show(this,n)!;await Settled();await Task.Delay(150);var d=ScreenRecorder.PhysicalDisplays()[n-1];var r=number.PhysicalBounds;Console.WriteLine($"Display {n}: {d} · number {r}");
                 Require(number.IsVisible&&Math.Abs((r.Left+r.Right)/2.0-(d.Left+d.Width/2.0))<4&&Math.Abs((r.Top+r.Bottom)/2.0-(d.Top+d.Height/2.0))<4,$"0.15.2.2: the number appears in the middle of display {n}, whatever its scale ({r.Left},{r.Top} to {r.Right},{r.Bottom})");
                 await Until(()=>!number.IsVisible,"The number disappears after a moment");}
                var options=new ScreenshotOptions{Enabled=true};options.Normalize();Require(options.Screens!.SequenceEqual([1,2,3,4]),"Screens on in earlier settings means all displays");
                options=new ScreenshotOptions{Screens=[3,9,3,1]};options.Normalize();Require(options.Enabled&&options.Screens!.SequenceEqual([1,3]),"Stored display numbers are cleaned up");
                options=new ScreenshotOptions();options.Normalize();Require(!options.Enabled&&options.Screens!.Count==0,"A new installation records no display");
             }finally{ScreenNumberShown=null;SetScreens(chosenWas?.ToList()??[]);}}
            // ---- extended: everything is there
            SetUiMode(ExtendedView);await Settled();
            Require(!simple&&Find<RadioButton>("ViewExtended").IsChecked==true&&Find<TextBox>("MeetingTopic").IsVisible&&Find<StackPanel>("ScreenCapture").IsVisible&&Find<Button>("TranscribeFiles").IsVisible&&Find<TextBlock>("ReleaseStamp").IsVisible&&RecognitionMenu.IsVisible&&microphone.IsVisible&&playback.IsVisible&&speakerButton.IsVisible&&summaryToggle.IsVisible&&translateToggle.IsVisible&&StatusSummaryPicker.IsVisible==drawerOpen&&!StatusTranslationChip.IsVisible,"The extended view shows every control, with the transcription chip in the status bar (0.12.2: the summary chip with the summary column, the translation chip only while the translation is on)");
            Require(Tree(this).OfType<SummaryModelPicker>().Count()==1&&!ModelChips.Children.OfType<SummaryModelPicker>().Any(),"0.12.2: the summary model appears only once in the main window, at the foot of the summary column");
            Require(!outputMode.IsVisible&&!accuracyRow.IsVisible,"0.12: the accuracy choice and the output line are no longer in the main window (Settings › Models; tooltip of the chip)");
            Require(!translateRow.IsVisible&&!extrasNote.IsVisible,"The extended view has none of the simple-view elements");
            // ---- simple: only transcription and translation
            SetUiMode(SimpleView);await Settled();await Until(()=>!drawerAnimating,"The summary column finishes closing");flat(this);
            Require(simple&&Find<RadioButton>("ViewSimple").IsChecked==true&&Find<RadioButton>("ViewSimple").Focusable&&!string.IsNullOrEmpty(AutomationProperties.GetName(Find<RadioButton>("ViewSimple")))&&!string.IsNullOrEmpty(AutomationProperties.GetName(Find<RadioButton>("ViewExtended"))),"The view switch is a pair of radio buttons with names");
            Require(!accuracyChoice.IsVisible&&!Find<TextBox>("MeetingTopic").IsVisible&&!Find<StackPanel>("ScreenCapture").IsVisible&&!Find<Button>("TranscribeFiles").IsVisible&&!Find<Button>("SearchMeetings").IsVisible&&!summaryToggle.IsVisible&&!speakerButton.IsVisible&&!outputMode.IsVisible&&folder.IsVisible&&!StatusSummaryPicker.IsVisible,"The simple view hides summary (also its chip), screens, topic, files, speakers and accuracy; the transcript folder stays in the header (0.12.7)");
            var visibleHeader=Tree(header).OfType<Button>().Where(b=>b.IsVisible&&b.Name is not ("LogoManual" or "ScribeHelper")&&!Inside(b,RecognitionMenu)).Select(b=>b.Name=="ExitApp"?"exit":b.ToolTip as string??"").ToArray();
            Require(visibleHeader.Length==3&&visibleHeader.Contains("Open transcript folder")&&visibleHeader.Contains("exit")&&visibleHeader.Contains("Settings"),"The simple header keeps the transcript folder (0.12.7), Settings and the quit button ("+string.Join(", ",visibleHeader)+")");
            Require(RecognitionMenu.IsVisible&&!Inside(RecognitionMenu,header)&&!StatusTranslationChip.IsVisible&&microphone.IsVisible&&playback.IsVisible&&mic.IsVisible&&loop.IsVisible&&Find<TextBlock>("ReleaseStamp").IsVisible&&Find<Button>("VersionChangelog").IsVisible,"The simple view keeps the transcription chip in the status bar (the translation chip appears with the translation), both sources with their device lists and the footer");
            Require(Find<Button>("ClearTranscript").IsVisible&&copy.IsVisible&&currentFolder.IsVisible&&translateToggle.IsVisible&&!translateRow.IsVisible&&!translateTarget.IsVisible,"0.12.1: the simple view has the translation button in the transcript tools, like the extended view; nothing beside Start");
            // 0.15.3.3: "Jump to latest" only while the view does not follow; nothing else in the tool bar moves
            { double At()=>copy.TranslatePoint(new Point(),this).X;double was=At();HoldPosition();await Settled();bool shown=live.IsVisible&&Math.Abs(At()-was)<.5;EnableFollowing();await Settled();
              Require(shown&&!live.IsVisible&&Math.Abs(At()-was)<.5,"Jump to latest appears after scrolling up and goes when the view follows again, without moving the tools"); }
            // 0.15.3.3: while a recording runs, the two source cards are one line high and the transcript gets the room
            { var card=Tree(this).OfType<Border>().Single(b=>b.Name=="MicrophoneCard");double full=card.ActualHeight,text=transcriptFrame.ActualHeight;
              flow.Force(loading:true);ShowFlow();await Settled();double line=card.ActualHeight,more=transcriptFrame.ActualHeight-text;bool folded=SourcesFolded&&!microphone.IsVisible&&!playback.IsVisible&&mic.IsVisible&&loop.IsVisible&&meters.All(m=>m.IsVisible);
              flow.Force(loading:false);ShowFlow();await Settled();
              Require(folded&&line<=34&&more>=full-line-1&&more>=30&&!SourcesFolded&&microphone.IsVisible&&Math.Abs(card.ActualHeight-full)<.5&&Math.Abs(transcriptFrame.ActualHeight-text)<1,$"While recording the source cards shrink from {full:0} to {line:0} and the transcript gains {more:0}; afterwards everything is as before");
              Console.WriteLine($"Source cards while recording: {full:0} -> {line:0} DIP, transcript frame {text:0} -> {text+more:0} DIP"); }
            Require(play.IsVisible&&!pause.IsVisible&&!stop.IsVisible&&play.Content is StackPanel,"0.12: Start says what it does; Pause and Stop appear only while recording, in both views");



            Require(settings.UiMode==SimpleView&&File.ReadAllText(AppSettings.SettingsPath).Contains("\"UiMode\": \"Simple\""),"The chosen view is saved");
            Require(settings.Summary.Enabled==summaryWas&&ScreensOn==screensWas,"Switching the view changes no function setting");
            // things that run are named
            settings.Summary.Enabled=true;UpdateExtrasNote();Require(extrasNote.IsVisible&&extrasNote.Text.Contains("Summary on"),"A running summary is named in the simple view");
            SetUiMode(ExtendedView);await Settled();Require(!extrasNote.IsVisible,"The note is only for the simple view");SetUiMode(SimpleView);await Settled();settings.Summary.Enabled=summaryWas;UpdateExtrasNote();
            // translation button and language (0.12.1: the same in both views)
            Require(!translationOpen,"The translation is off");
            translateToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Until(()=>!translationAnimating,"The translation column opens");
            Require(translationOpen&&settings.Translation.Enabled&&translateTarget.IsVisible,"The translation button opens the translation column, shows the language beside it and remembers it");
            Require(StatusTranslationChip.IsVisible,"0.12.2: the translation chip appears in the status bar while the translation is on");
            // 0.12.8: the chip lists both translation models; choosing an installed one is saved, a missing one is not chosen (its click starts the download).
            {var chipModels=StatusTranslationChip;string before=settings.Translation.Model;Require(chipModels.Rows.Count==2&&chipModels.Rows.ContainsKey(ModelStore.TranslationPackage)&&chipModels.Rows.ContainsKey(ModelStore.TranslationLarge),"0.12.8: the translation chip offers TranslateGemma 4B and 12B");
             ChooseTranslationModel(ModelStore.TranslationLarge);Require(settings.Translation.Model==ModelStore.TranslationLarge,"0.12.8: choosing TranslateGemma 12B is saved");ChooseTranslationModel(before);Require(settings.Translation.Model==before,"0.12.8: the earlier translation model can be chosen again");}
            translateTarget.SelectedItem="English";await Settled();Require(settings.Translation.Language=="English","The language list beside the button changes the output language");
            translateTarget.SelectedItem=languageWas;await Settled();
            SetUiMode(ExtendedView);await Settled();Require(translationOpen&&translateTarget.IsVisible&&translateToggle.IsVisible,"The extended view shows the open translation with the same language list");
            SetUiMode(SimpleView);await Settled();translateToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Until(()=>!translationAnimating,"The translation column closes");
            Require(!translationOpen&&!settings.Translation.Enabled&&!translateTarget.IsVisible&&!StatusTranslationChip.IsVisible,"The button closes the translation again and hides the language and the translation chip");
            // speaker labels: names and suggestions only in the extended view
            var id=Guid.NewGuid();Apply(new(1,id,0,1,1,"final",0,3000,"A paragraph to check the speaker labels in both views."));await Settled();SpeakerChanged(id,0,1,0);speakerNames[0]="Boris";RefreshSpeaker(0);
            Require(rows[(id,0,1)].Meta.Text.Contains("Speaker 1")&&!rows[(id,0,1)].Meta.Text.Contains("Boris"),"The simple view shows Speaker 1, 2, 3 …, not names");
            SetUiMode(ExtendedView);await Settled();Require(rows[(id,0,1)].Meta.Text.Contains("Boris")&&!rows[(id,0,1)].Meta.Text.Contains("Speaker 1"),"The extended view shows the name");
            speakerSuggested.Add(0);RefreshSpeaker(0);Require(rows[(id,0,1)].Meta.Text.Contains("Speaker 1")&&!rows[(id,0,1)].Meta.Text.Contains("Boris"),"A suggested name is not shown in the transcript before it is confirmed (also in the extended view)");
            SetUiMode(SimpleView);await Settled();Require(rows[(id,0,1)].Meta.Text.Contains("Speaker 1")&&!rows[(id,0,1)].Meta.Text.Contains("Boris"),"A suggested name is not shown in the simple view");
            speakerSuggested.Clear();speakerNames.Clear();
            // the summary column gives way to the simple view
            SetUiMode(ExtendedView);await Settled();if(drawerWasOpen&&!drawerOpen){ToggleSummary(true,false);await Settled();}
            if(drawerOpen){
                UpdateLayout();double chipY=StatusSummaryPicker.OpenButton.TranslatePoint(new Point(),this).Y,recognitionY=RecognitionMenu.OpenButton.TranslatePoint(new Point(),this).Y;
                Require(StatusSummaryPicker.IsVisible&&Math.Abs(chipY-recognitionY)<=3,$"0.12.2: the summary chip sits at the foot of the summary column, level with the transcription chip ({chipY:0} / {recognitionY:0} px)");
                SetUiMode(SimpleView);await Until(()=>!drawerAnimating&&!drawerOpen,"The summary column closes in the simple view");}
            // 0.15.2.2 (user report 2026-12-23: "Start recording" in the German program): after a change of language, of the view and of the place of
            // a label nothing stays English that has a German text; the settings pages as well.
            SetUiMode(ExtendedView);await Settled();Localization.Set(Localization.German);SettingsWindow? german=null;
            try{
                string English(DependencyObject root)=>string.Join(" | ",Tree(root).OfType<TextBlock>().Where(t=>t.IsVisible&&!(bool)t.GetValue(Localization.KeepProperty)&&t.Inlines.Count<2&&Localization.T(t.Text)!=t.Text).Select(t=>t.Text).Distinct());
                var body=(Panel)startLabel.Parent;body.Children.Remove(startLabel);body.Children.Add(startLabel);SetUiMode(SimpleView);await Settled();await Task.Delay(300);Require(startLabel.Text=="Aufnahme starten"&&English(this)=="","The simple view is German: "+startLabel.Text+" · "+English(this));
                SetUiMode(ExtendedView);await Settled();startShown="";await Task.Delay(300);Require(startLabel.Text=="Aufnahme starten"&&English(this)=="","The extended view is German: "+startLabel.Text+" · "+English(this));
                german=new SettingsWindow(new AppSettings{Theme=themeMode,UiLanguage=Localization.German},false,simpleView:false){Owner=this,Opacity=0,ShowInTaskbar=false,ShowActivated=false};german.Show();
                foreach(var tab in Tree(german).OfType<Button>().Where(b=>b.Name.EndsWith("Tab")).ToArray()){tab.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));german.UpdateLayout();await Settled();Require(English(german)=="","The settings page "+tab.Name+" is German: "+English(german));
                    // 0.15.4.0 (user request 2026-12-25): "Besprechungszusammenfassung" broke inside the word in the list on the left; the open page is semibold and widest.
                    var entry=(TextBlock)tab.Content;if(tab.IsVisible)Require(entry.ActualHeight<entry.FontSize*2,$"The entry “{entry.Text}” stands on one line in the settings list ({entry.ActualHeight:0} high)");}
                Console.WriteLine("No German text yet: "+string.Join(" | ",Localization.Missing)+" || parts: "+string.Join(" | ",Localization.MissingParts));
            }finally{german?.Close();Localization.Set(Localization.English);await Settled();}
            Require(startLabel.Text=="Start recording","Back to English");SetUiMode(SimpleView);await Settled();await Until(()=>!drawerAnimating,"The summary column closes");
            // settings (2026-12-02): every page is listed, in four groups; no "Show all settings" any more
            var settingsWindow=new SettingsWindow(new AppSettings{Theme=themeMode},false,simpleView:true){Owner=this,Opacity=0,ShowInTaskbar=false,ShowActivated=false};settingsWindow.Show();settingsWindow.UpdateLayout();
            var tabs=Tree(settingsWindow).OfType<Button>().Where(b=>b.Name.EndsWith("Tab")).ToArray();
            Require(tabs.Length==10&&tabs.All(b=>b.IsVisible)&&!Tree(settingsWindow).OfType<Button>().Any(b=>b.Name=="ShowAllSettings"),"0.12: the settings list 10 pages, also from the simple view");
            string[] Group(string name){var nav=(Panel)VisualTreeHelper.GetParent(tabs[0]);var items=nav.Children.Cast<FrameworkElement>().ToList();int at=items.FindIndex(e=>e.Name=="SettingsGroup"+name);return items.Skip(at+1).TakeWhile(e=>e is Button).Select(e=>((TextBlock)((Button)e).Content).Text).ToArray();}
            Require(Group("Program").SequenceEqual(["General"])&&Group("Recording").SequenceEqual(["Recording","Meeting Summary","Speakers","Screens","Glossary"])&&Group("Dictation").SequenceEqual(["Dictation","Prompts & Style","Dictation History"])&&Group("Models").SequenceEqual(["Models"]),"The pages are grouped: Program · Recording · Dictation · Models (one page with three tabs)");
            Button Tab(string name)=>tabs.Single(b=>b.Name==name+"Tab");
            Tab("Recording").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<ComboBox>().Any(c=>c.Name=="RecordingSegmentLength"&&c.IsVisible)&&Tree(settingsWindow).OfType<CheckBox>().Any(c=>c.Name=="EchoCancellation"&&c.IsVisible),"Recording holds the recording parts and the microphone treatment");
            Tab("Speakers").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<CheckBox>().Any(c=>c.Name=="RecognizeSpeakers"&&c.IsVisible)&&Tree(settingsWindow).OfType<VoiceProfilePanel>().Single().IsVisible,"Speakers holds recognition, suggestions and the remembered voices");
            Tab("MeetingSummary").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<TextBox>().Any(t=>t.IsVisible&&System.Windows.Automation.AutomationProperties.GetName(t)=="Global summary writing instructions"),"Meeting Summary holds the writing instructions");
            Tab("Models").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<StackPanel>().Any(s=>s.Name=="ModelList_"+ModelStore.Recognition&&s.IsVisible)&&Tree(settingsWindow).OfType<TextBlock>().Any(d=>d.Name=="ModelDiskUsage"&&d.Text.StartsWith("Models on this PC")),"Models opens on the transcription tab with the model cards and the disk use");
            Tree(settingsWindow).OfType<Button>().Single(b=>b.Name=="ModelTabSummary").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<StackPanel>().Any(s=>s.Name=="ModelList_"+ModelStore.Summary&&s.IsVisible)&&!Tree(settingsWindow).OfType<ComboBox>().Any(c=>c.Name=="SummaryModelChoice"&&c.IsVisible),"Summary Model holds the model choice");
            Tab("Prompts").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));settingsWindow.UpdateLayout();Require(Tree(settingsWindow).OfType<TextBox>().Any(t=>t.Name=="DictationStyle"&&t.IsVisible)&&Tree(settingsWindow).OfType<TextBox>().Any(t=>t.Name=="DictationPromptName1"&&t.IsVisible),"Prompts & Style holds the prompts and the writing style");
            Require(!Tree(settingsWindow).OfType<CheckBox>().Any(c=>c.Name=="ShowExplanations"&&c.IsVisible),"0.12.1: the longer explanations are always shown; there is no switch for them");
            settingsWindow.Close();
        }finally{
            settings.Summary.Enabled=summaryWas;speakerSuggested.Clear();speakerNames.Clear();if(languageWas!=settings.Translation.Language)settings.Translation.Language=languageWas;
            if(translationOpen){UserToggleTranslation(false);for(int i=0;i<80&&translationAnimating;i++)await Task.Delay(50);}settings.Translation.Enabled=enabledWas;
            SetUiMode(ExtendedView);await Settled();if(drawerWasOpen&&!drawerOpen){ToggleSummary(true,false);await Settled();}
            await ClearAll();
        }
    }
}
