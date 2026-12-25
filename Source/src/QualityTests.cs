using System.Windows.Controls;
using System.Windows.Documents;
namespace TkaScribe;
// 0.15.2.1 (user report 2026-12-23): words doubled at the window seams of Parakeet, computer audio placed too early after a jump of the
// device time, and the crash when the program language changes while a text with several parts is shown.
internal static class QualityTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(string? only=null){if(only is null or "seams")Seams();if(only is null or "clock")ClockJump();if(only is null or "language")LanguageChange();if(only is null or "text"){Terms();Pieces();}Console.WriteLine("PASS: no doubled or lost words at window seams, device time jumps move the timeline, language change with composed texts, glossary after recognition, long dictations cut at pauses");}
    // Each window hears its own word times (absolute ms); the recognizer is asked once per window.
    static string Windowed(params (double Start,double End,string Text)[][] heard){
        var events=new List<TranscriptEvent>();int call=0;long[] begins=[0,2000,6000];
        var window=new ParakeetWindow(Guid.NewGuid(),0,0,new(){WindowSeconds=4,LeftContextSeconds=2,RightContextSeconds=1},_=>{double at=begins[call];return heard[call++].Select(w=>(w.Start-at,w.End-at,w.Text)).ToList();},events.Add);
        window.Push(new float[16000*heard.Length*4]);window.Finish();
        Check(events.All(e=>e.words!.Length==e.text.Split(' ').Length),"Every word keeps its time");
        return string.Join(" ",events.Select(e=>e.text));
    }
    static void Seams(){
        // the same word, once just before and once 80 ms later just after the seam at 4000 ms
        string shifted=Windowed([(3000,3400,"das"),(3760,4160,"Haus")],[(3840,4240,"Haus,"),(4400,4700,"steht")]);
        Check(shifted=="das Haus steht","A word that two windows place on both sides of the seam appears once: "+shifted);
        // the longest distance seen in real dictations: 240 ms
        string far=Windowed([(3000,3400,"es"),(3680,3920,"wird")],[(3920,4160,"wird"),(4400,4700,"kalt")]);
        Check(far=="es wird kalt","A word placed 240 ms apart on both sides of the seam appears once: "+far);
        // really said twice: the starts are far apart
        string twice=Windowed([(3000,3200,"ja"),(3600,3900,"ja")],[(3600,3900,"ja"),(4320,4600,"ja"),(4900,5200,"gut")]);
        Check(twice=="ja ja ja gut","Words really said twice stay: "+twice);
        // the other direction: the first window places it after the seam, the second one before it
        string lost=Windowed([(3000,3400,"das"),(3900,4200,"Haus")],[(3000,3400,"das"),(3780,4100,"Haus"),(4400,4700,"steht")]);
        Check(lost=="das Haus steht","A word that each window leaves to the other one is not lost: "+lost);
        string plain=Windowed([(3000,3400,"das"),(4300,4600,"steht")],[(3000,3400,"das"),(4300,4600,"steht")]);
        Check(plain=="das steht","Words clearly on one side of the seam appear once: "+plain);
    }
    static void ClockJump(){
        const long ms=1_000_000,packet=100_000; // 10 ms in 100 ns
        // the device time jumps by 55 s (PC locked) without a discontinuity flag; the position counter goes on without a jump
        foreach(bool unreliable in new[]{false,true}){
            var clock=new PacketClock(48000);long qpc=10_000_000,position=0,end=0;int resets=0;
            for(int i=0;i<600;i++){
                if(i==100){qpc+=550_000_000;if(unreliable)position=0;}
                var stamp=clock.Observe(position,480,qpc,false,false,qpc*100+20*ms);if(stamp.Reset)resets++;Check(stamp.StartNs>=end,"The timeline never runs backwards");end=stamp.StartNs+10*ms;
                qpc+=packet;position+=480;
            }
            Check(resets==1&&Math.Abs(end-qpc*100)<50*ms,$"After an unflagged jump of the device time the audio is placed at the right time (position unreliable: {unreliable}, resets {resets}, off by {(qpc*100-end)/ms} ms)");
        }
        // late delivery alone, and a single wrong time stamp, change nothing
        {var clock=new PacketClock(48000);int resets=0;long end=0;for(int i=0;i<400;i++){long qpc=10_000_000+i*packet+(i==200?30_000_000:0);var stamp=clock.Observe(i*480,480,qpc,false,false,10_000_000*100L+(i>=100&&i<300?5000*ms:0)+i*10*ms+3100*ms);if(stamp.Reset)resets++;end=stamp.StartNs+10*ms;}
         Check(resets==0&&end==1_000_000_000L+4000*ms,$"Late packets and one wrong time stamp do not cut the timeline ({resets} resets)");}
    }
    static void Terms(){
        string[] glossary=["PLORIS","Wandelo","Green Field","Wetterprotokoll","Ida","Backlog","ECO"];
        foreach(var (said,written) in new[]{("Das PloRis läuft.","Das PLORIS läuft."),("Pluris, bitte.","PLORIS, bitte."),("Die Vandelo-Daten in Vandelo.","Die Vandelo-Daten in Wandelo."),("ein Greenfield und ein green Field","ein Green Field und ein Green Field"),("Das Wetterpratokoll fehlt","Das Wetterprotokoll fehlt"),
            // stays: endings, short terms, ordinary words, punctuation between the words, a capital at the start of a sentence
            ("Zwei Wetterprotokolle.","Zwei Wetterprotokolle."),("Kein Preis, keine Ecke.","Kein Preis, keine Ecke."),("Das ist green. Field kommt.","Das ist green. Field kommt."),("Backlog zuerst, dann backlog","Backlog zuerst, dann Backlog"),("","")})
            Check(GlossaryMatcher.Apply(said,glossary)==written,$"Glossary after recognition: “{said}” → “{GlossaryMatcher.Apply(said,glossary)}” (expected “{written}”)");
        Check(GlossaryMatcher.Apply("Pluris",null)=="Pluris"&&GlossaryMatcher.Apply("Pluris",[])=="Pluris","Without a glossary nothing changes");
        // 0.15.3.3: a finished paragraph of a meeting, with its words and their times
        WordTime[] spoken=[new("Das",0,200),new("Greenfield",200,1000),new("nutzt",1000,1300),new("green",1300,1500),new("Field.",1500,1900)];
        var (text,words)=GlossaryMatcher.Apply("Das Greenfield nutzt green Field.",spoken,glossary);
        Check(text=="Das Green Field nutzt Green Field."&&string.Join(" ",words!.Select(w=>w.text))==text,"Text and words carry the same spelling: "+text+" / "+string.Join(" ",words!.Select(w=>w.text)));
        Check(words!.Length==6&&words[1].startMs==200&&words[1].endMs==600&&words[2].startMs==600&&words[2].endMs==1000&&words[^1].endMs==1900&&words.Zip(words.Skip(1)).All(x=>x.First.endMs<=x.Second.startMs),"The words of a term share the time of the words it replaces");
        var shown=new List<TranscriptEvent>();var session=Guid.NewGuid();var composer=new ParagraphComposer(shown.Add){Correct=(t,w)=>GlossaryMatcher.Apply(t,w,glossary)};
        composer.Apply(new(1,session,0,1,1,"partial",0,900,"Das Pluris"));composer.Apply(new(1,session,0,1,2,"final",0,1500,"Das Pluris läuft.",words:[new("Das",0,300),new("Pluris",300,900),new("läuft.",900,1500)]));
        Check(shown[0].text=="Das Pluris"&&shown[^1] is {kind:"final",text:"Das PLORIS läuft."} last&&last.words![1] is {text:"PLORIS",startMs:300,endMs:900},"A paragraph of a meeting gets the glossary spelling when it is finished: "+string.Join(" | ",shown.Select(e=>e.kind+" "+e.text)));
        shown.Clear();var plain=new ParagraphComposer(shown.Add);plain.Apply(new(1,session,0,1,1,"final",0,1500,"Das Pluris läuft."));Check(shown[^1].text=="Das Pluris läuft.","Without a glossary the paragraph stays as recognized");
    }
    static void Pieces(){
        var audio=new float[16000*150];for(int i=0;i<audio.Length;i++)audio[i]=(float)Math.Sin(i*.2)*.2f;Array.Clear(audio,16000*50,8000);Array.Clear(audio,16000*95,8000);
        var pieces=DictationPieces.Split(audio);
        Check(pieces.Count==3&&pieces[0].From==0&&pieces.Zip(pieces.Skip(1)).All(x=>x.First.From+x.First.Length==x.Second.From)&&pieces[^1].From+pieces[^1].Length==audio.Length,"A long dictation is cut into pieces without a gap or an overlap");
        Check(Math.Abs(pieces[1].From/16000.0-50.25)<.3&&Math.Abs(pieces[2].From/16000.0-95.25)<.3&&pieces.All(p=>p.Length<=DictationPieces.Longest),$"The cuts lie in the pauses ({pieces[1].From/16000.0:0.0} s, {pieces[2].From/16000.0:0.0} s)");
        Check(DictationPieces.Split(new float[16000*20]).Count==1&&DictationPieces.Split([]).Count==0,"A short dictation stays in one piece");
        Check(DictationPieces.Plausible("hallo team","Hallo Team.")&&!DictationPieces.Plausible("hallo team ich komme später","Hallo")&&!DictationPieces.Plausible("hallo","")&&!DictationPieces.Plausible("","Hallo"),"Only a plausible text of the whole pass replaces the live text");
    }
    static void LanguageChange(){
        try{
            var text=new TextBlock();text.Inlines.Add(new Run("Start recording"));text.Inlines.Add(new Run(" "));var bold=new Bold();bold.Inlines.Add(new Run("Settings"));bold.Inlines.Add(new Run(" · "));text.Inlines.Add(bold);
            var panel=new StackPanel();panel.Children.Add(text);
            Localization.Set(Localization.German);Localization.ApplyTree(panel);
            Check(new TextRange(text.ContentStart,text.ContentEnd).Text.StartsWith("Aufnahme starten Einstellungen"),"A text of several parts is translated part by part without an error");
            Localization.Set(Localization.English);Localization.ApplyTree(panel);Check(new TextRange(text.ContentStart,text.ContentEnd).Text.StartsWith("Start recording Settings"),"And back again");
        }finally{Localization.Set(Localization.English);}
    }
}
