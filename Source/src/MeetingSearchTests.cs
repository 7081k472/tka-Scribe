using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace TkaScribe;

// Search over all saved meetings (0.15.3.3), with made-up meetings in a folder of their own.
internal static class MeetingSearchTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    const string First="2026-11-03_09-00-00-000_a1b2c3d4_Projekt-Atlas (44 min)",Second="2026-12-01_14-30-00-120_0f0e0d0c (3 min)",Third="2026-10-05_08-15-00_Quarterly-Review";
    // Three meetings, a dictation and a folder that is no meeting.
    internal static string Samples(){
        string root=Path.Combine(Path.GetTempPath(),"tka-search-"+Guid.NewGuid().ToString("N"));
        void Write(string folder,string file,string text){Directory.CreateDirectory(Path.Combine(root,folder));File.WriteAllText(Path.Combine(root,folder,file),text);}
        string a="2026-11-03_09-00-00-000_a1b2c3d4_Projekt-Atlas",b="2026-12-01_14-30-00-120_0f0e0d0c",c="2026-10-05_08-15-00_Quarterly-Review";
        Write(First,a+"_part1-2_ParakeetU.txt",SpeakerNotice.Prepend("[09:00:04] Microphone · Speaker 1\r\nThe release date moves to Friday because the quality review is still open.\r\n\r\n[09:01:10] Computer audio · Speaker 2\r\nThen we inform the customer about the release today.\r\n"));
        Write(First,a+"_part2-2_ParakeetU.txt",SpeakerNotice.Prepend("[09:31:00] Microphone · Speaker 1\nThe budget for the test hall is approved.\n"));
        Write(First,a+".summary.txt",SpeakerNotice.Prepend("Meeting Summary · 09:00:00–09:44:00 · English\nThe release moves to Friday; the budget is approved."));
        Write(First,a+"_part1-2.translation-German_TGemma4B.txt",SpeakerNotice.Prepend("[09:00:04] Microphone · Speaker 1\nDie Freigabe verschiebt sich auf Freitag."));
        Write(First,a+".screen-ocr.txt","[2026-11-03 09:05:00] Display 1\nRelease plan\nMilestones\n");
        Write(First,a+"_part1-2.json","{\"topic\":\"release\"}");
        Write(Second,b+"_ParakeetU.txt","[14:30:05] Microphone\nÜber die Größe der Halle sprechen wir später. "+string.Concat(Enumerable.Repeat("Weitere Punkte folgen im Protokoll. ",40))+"Am Ende geht es um das Budget.\n");
        Write(Third,c+"_ParakeetU.txt","[08:15:00] Microphone\nNothing special here.\n");
        Write("Dictations","2026-12-02_10-00-00.txt","The release text of a dictation");Write("Notes","notes.txt","release");
        return root;
    }
    internal static void Unit(){
        Check(MeetingSearch.Words("  budget \"test hall\" Budget „zwei Worte“ ").SequenceEqual(["budget","test hall","zwei Worte"])&&MeetingSearch.Words(null).Length==0&&!MeetingSearch.Enough(["a"])&&MeetingSearch.Enough(["a","ab"]),"Words, phrases in quotation marks, no doubles; at least one word of two letters");
        Check(MeetingSearch.Parse(First)==(new DateTime(2026,11,3,9,0,0),"Projekt Atlas",44)&&MeetingSearch.Parse(Second)==(new DateTime(2026,12,1,14,30,0),"",3)&&MeetingSearch.Parse(Third)==(new DateTime(2026,10,5,8,15,0),"Quarterly Review",0)&&MeetingSearch.Parse("Dictations")==null,"Start, topic and length come from the folder name, also of older recordings");
        Check(MeetingSearch.Marks("Release the release",["release","lease"]).SequenceEqual([(0,7),(12,7)]),"Marks do not overlap");
        string root=Samples();try{
            var search=new MeetingSearch(root);search.Refresh().GetAwaiter().GetResult();Check(search.Count==3,"Three meetings; dictations and other folders are left out ("+search.Count+")");
            IReadOnlyList<MeetingSearch.Meeting> Find(string query)=>search.Find(MeetingSearch.Words(query)).GetAwaiter().GetResult();
            var release=Find("RELEASE");Check(release.Count==1&&release[0].Texts.Select(t=>t.Kind).SequenceEqual([MeetingSearch.Kind.Transcript,MeetingSearch.Kind.Summary,MeetingSearch.Kind.ScreenText])&&release[0].Hits==4,"One meeting with hits in transcript, summary and screen text: "+string.Join(", ",release.SelectMany(m=>m.Texts).Select(t=>t.Kind+" "+t.Hits)));
            Check(release[0].Texts[0].Passages[0] is {Heading:"[09:00:04] Microphone · Speaker 1"} p&&p.Text.StartsWith("The release date"),"A passage carries its time, source and speaker");
            Check(Find("budget").Select(m=>m.Start.Month).SequenceEqual([12,11]),"Newest meeting first");
            Check(Find("customer friday")[0].Texts.Single().Passages.Count==2&&Find("release friday")[0].Texts[0].Passages.Count==1,"All words in one paragraph go first; otherwise the paragraphs with one of them");
            Check(Find("budget unknownword").Count==0&&Find("\"test hall\"").Count==1&&Find("\"hall test\"").Count==0,"All words must occur; a phrase as it stands");
            Check(Find("speaker recognition").Count==0&&Find("experimentell").Count==0,"The note on speaker recognition at the top of the texts is not searched");
            var topic=Find("quarterly");Check(topic.Count==1&&topic[0].Texts.Count==0&&Find("atlas budget").Count==1,"The topic counts as well");
            Check(Find("größe").Count==1&&Find("GRÖSSE").Count==0&&Find("x").Count==0,"Umlauts, upper and lower case; one letter searches nothing");
            var late=Find("budget")[0].Texts[0].Passages[0].Text;Check(late.StartsWith("… ")&&late.Contains("Budget")&&late.Length<=MeetingSearch.LongText+10,"A long paragraph is shortened around the hit: "+late.Length);
            // a recording that goes on
            string running=Directory.GetFiles(Path.Combine(root,Third)).Single();using(var open=new FileStream(running,FileMode.Append,FileAccess.Write,FileShare.ReadWrite)){open.Write("\n[08:16:00] Microphone\nA new milestone.\n"u8);open.Flush();search.Refresh().GetAwaiter().GetResult();Check(Find("milestone").Count==2,"New text of a running recording is found while the file is open");}
            Directory.Delete(Path.Combine(root,Second),true);search.Refresh().GetAwaiter().GetResult();Check(search.Count==2&&Find("Halle").Count==0,"A deleted meeting is no longer found");
            var none=new MeetingSearch(Path.Combine(root,"missing"));none.Refresh().GetAwaiter().GetResult();Check(none.Count==0,"No transcript folder yet: nothing found, no error");
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS: search over all meetings: words, phrases, topic, kinds of text, newest first, running recording");
    }
    // The button and shortcut of the main window and the window itself.
    internal static async Task CheckUi(MainWindow owner){
        async Task Settle(){await Task.Delay(50);await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
        string root=Samples();
        try{
            var opened=new List<string>();var window=new MeetingSearchWindow(root,"light"){Owner=owner,ShowInTaskbar=false,ShowActivated=false,Opacity=0,Open=opened.Add};window.Show();await window.Run();await Settle();
            Check(window.Results.Count==0&&window.Status=="3 saved meetings · Type at least two letters."&&!window.TextButton.IsEnabled&&!window.FolderButton.IsEnabled,"At first the window says how many meetings it can search: "+window.Status);
            window.Query.Text="budget";for(int i=0;i<60&&window.Results.Count==0;i++)await Task.Delay(50);
            Check(window.Results.Count==2&&window.Status=="2 meetings · 3 hits"&&window.List.SelectedIndex==0&&window.Marked==1&&window.Shown.Contains("Budget"),$"Typing searches by itself; the newest meeting is shown ({window.Status}, {window.Marked} marked)");
            window.List.SelectedIndex=1;Check(window.Marked==2&&window.Shown.Contains("[09:31:00] Microphone · Speaker 1")&&window.Shown.Contains("Summary · 1 hit"),"The passages of the chosen meeting: "+window.Shown);
            window.TextButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.FolderButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(opened.Count==2&&opened[0].EndsWith("_part2-2_ParakeetU.txt")&&opened[1]==Path.Combine(root,First),"Text and folder can be opened: "+string.Join(" | ",opened));
            window.Query.Text="unknownword";await window.Run();Check(window.Results.Count==0&&window.Status=="Nothing found."&&window.Marked==0,"Nothing found");
            window.Close();
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS: search window: result list, passages with marks, open text and folder");
    }
    internal static Window Preview(string theme){
        string root=Samples();var window=new MeetingSearchWindow(root,theme);window.Query.Text="release";window.Closed+=(_,_)=>{try{Directory.Delete(root,true);}catch(IOException){}};
        return window;
    }
}