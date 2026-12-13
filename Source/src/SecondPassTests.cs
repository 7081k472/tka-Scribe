namespace TkaScribe;
// Second pass: a finished paragraph is recognised once more in one piece; the better text replaces the live text. Composer rules and the audio buffer of the worker.
internal static class SecondPassTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Run(){
        var id=Guid.NewGuid();
        TranscriptEvent Window(long segment,double from,double to,string text,bool words=true)=>new(1,id,0,segment,1,"final",from,to,text,timestampQuality:words?"model":"estimated",words:words?text.Split(' ').Select((w,i)=>new WordTime(w,from+i*300,from+i*300+250)).ToArray():null);
        TranscriptEvent Better(long paragraph,string text)=>new(1,id,0,paragraph,1,"refined",0,4000,text,timestampQuality:"model",words:text.Split(' ').Select((w,i)=>new WordTime(w,i*280,i*280+240)).ToArray());
        // asked for, in progress meanwhile, replaced by the better text
        var emitted=new List<TranscriptEvent>();var composer=new ParagraphComposer(emitted.Add);var requests=new List<(long Paragraph,double From,double To)>();bool accept=true;
        composer.RequestRefine=(s,stream,paragraph,from,to)=>{requests.Add((paragraph,from,to));return accept&&s==id&&stream==0;};
        composer.Apply(Window(0,0,2000,"Das ist der erste"));Check(requests.Count==0&&emitted[^1].kind=="partial","A paragraph without a sentence end is not asked for");
        composer.Apply(Window(1,2000,4000,"Teil des Satzes."));
        Check(requests.Count==1&&requests[0].From==0&&requests[0].To>=4000,"A paragraph that would become final is asked for with its time range");
        Check(emitted[^1].kind=="partial"&&emitted[^1].text=="Das ist der erste Teil des Satzes.","Until the better text arrives the paragraph stays in progress with the live text");
        int before=emitted.Count;long paragraphId=requests[0].Paragraph;composer.Refined(Better(paragraphId,"Das ist der erste Teil des Satzes."));
        var final=emitted[^1];Check(emitted.Count==before+1&&final.kind=="final"&&final.segmentId==paragraphId&&final.revision>emitted[^2].revision&&final.words is {Length:7}&&final.words[1].startMs==280,"The better text becomes the final text with its own word times");
        composer.Refined(Better(paragraphId,"Noch einmal."));composer.Apply(Window(0,0,2000,"Das ist der erste"));Check(emitted.Count==before+1,"A paragraph is refined once; later answers and old window events change nothing");
        // better text for another or an unknown paragraph is ignored
        composer.Refined(Better(999,"Fremder Absatz."));Check(emitted.Count==before+1,"The better text of an unknown paragraph is ignored");
        // declined: final at once
        emitted.Clear();requests.Clear();accept=false;var plain=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};
        plain.Apply(Window(10,10000,12000,"Ein ganzer Satz hier."));Check(requests.Count==1&&emitted[^1].kind=="final","When the second pass is declined (recognition is behind, recording ends) the paragraph is final at once");
        // no answer: Expire and Flush finish with the live text
        accept=true;emitted.Clear();requests.Clear();var waiting=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};
        waiting.Apply(Window(20,20000,22000,"Der Satz wartet."));Check(emitted[^1].kind=="partial","The paragraph waits for its better text");
        waiting.Expire(TimeSpan.FromHours(1));Check(emitted[^1].kind=="partial","A paragraph is not given up before the limit");
        waiting.Expire(TimeSpan.Zero);Check(emitted[^1].kind=="final"&&emitted[^1].text=="Der Satz wartet.","A paragraph that waits too long is finished with the live text");
        emitted.Clear();requests.Clear();var stopped=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};stopped.Apply(Window(30,30000,32000,"Letzter Satz hier."));stopped.Flush();
        Check(emitted[^1].kind=="final"&&emitted[^1].text=="Letzter Satz hier.","Stop finishes paragraphs that are still waiting with the live text");
        // implausible answers keep the live text
        foreach(var bad in new[]{"","x","Ein völlig anderer und viel zu langer Text, der mit dem gesprochenen Satz nichts zu tun hat und deshalb nicht übernommen wird."}){
            emitted.Clear();requests.Clear();var guard=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};guard.Apply(Window(40,40000,42000,"Der gesprochene Satz."));
            guard.Refined(new TranscriptEvent(1,id,0,requests[0].Paragraph,1,"refined",0,2000,bad,timestampQuality:"model",words:bad.Length==0?null:[new WordTime(bad,0,100)]));
            Check(emitted[^1].kind=="final"&&emitted[^1].text=="Der gesprochene Satz.","An empty or implausible answer keeps the live text ("+bad.Length+" characters)");
        }
        // only paragraphs with word times are asked for
        emitted.Clear();requests.Clear();var estimated=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};estimated.Apply(Window(50,50000,52000,"Ohne Wortzeiten hier.",false));
        Check(requests.Count==0&&emitted[^1].kind=="final","Paragraphs without word times are final as before");
        // the next paragraph goes on while one waits
        emitted.Clear();requests.Clear();var busy=new ParagraphComposer(emitted.Add){RequestRefine=composer.RequestRefine};busy.Apply(Window(60,60000,62000,"Erster Satz hier."));busy.Apply(Window(61,62500,64500,"Zweiter Satz folgt."));
        Check(requests.Count==2&&emitted.Count(e=>e.kind=="final")==0,"The next paragraph is asked for while the first one waits");
        busy.Refined(Better(requests[0].Paragraph,"Erster Satz hier."));Check(emitted.Count(e=>e.kind=="final")==1&&emitted.Last(e=>e.kind=="final").text=="Erster Satz hier.","Answers are matched to their paragraph");
        // 0.12.9.12 (user request 2026-12-07): one speaker's long turn is cut into blocks of at most three sentences, at a sentence end inside a chunk
        {var blocks=new List<TranscriptEvent>();var c=new ParagraphComposer(blocks.Add);
         c.Apply(Window(100,0,4000,"Erster Satz hier. Zweiter Satz da. Der dritte"));Check(blocks[^1].kind=="partial","Two sentences and a started third stay one block");
         c.Apply(Window(101,4000,8000,"Satz endet jetzt. Und es geht weiter"));
         var done=blocks.Where(x=>x.kind=="final").ToList();
         Check(done.Count==1&&done[0].text=="Erster Satz hier. Zweiter Satz da. Der dritte Satz endet jetzt."&&blocks[^1].kind=="partial"&&blocks[^1].text=="Und es geht weiter"&&blocks[^1].segmentId!=done[0].segmentId,"0.12.9.12: the block ends with its third sentence, the rest of the chunk starts the next block");
         Check(done[0].words is {Length:11}&&done[0].endMs==done[0].words![^1].endMs&&blocks[^1].words is {Length:4}&&blocks[^1].startMs==blocks[^1].words![0].startMs,"0.12.9.12: word times are divided at the cut");
         c.Apply(Window(102,8000,12000,"am 3. Dezember ohne Ende"));Check(blocks.Count(x=>x.kind=="final")==1,"0.12.9.12: an ordinal such as '3.' is no sentence end");
         blocks.Clear();var soft=new ParagraphComposer(blocks.Add);string longSentence=string.Join(" ",Enumerable.Repeat("wort",95))+".";
         soft.Apply(Window(200,0,4000,longSentence[..^1]));soft.Apply(Window(201,4000,8000,"ende. Neuer Anfang"));
         Check(blocks.Count(x=>x.kind=="final")==1&&blocks.First(x=>x.kind=="final").text.EndsWith("ende.")&&blocks[^1].text=="Neuer Anfang","0.12.9.12: after 450 characters the block ends at the next sentence end");
         blocks.Clear();var hard=new ParagraphComposer(blocks.Add);for(int i=0;i<12;i++)hard.Apply(Window(300+i,i*4000,i*4000+4000,string.Join(" ",Enumerable.Repeat("ohne",20))));
         Check(blocks.Where(x=>x.kind=="final").All(x=>x.text.Length<=ParagraphComposer.HardMaxChars+120)&&blocks.Any(x=>x.kind=="final"),"0.12.9.12: without any sentence end a block is closed after 900 characters");}
        // audio buffer of the worker
        var buffer=new RefineAudio();for(int i=0;i<150;i++){var chunk=new float[16000];for(int k=0;k<chunk.Length;k++)chunk[k]=(i*16000+k)/1e6f;buffer.Add(i*1000.0,chunk);}
        Check(buffer.Cut(0,1000)==null&&buffer.Cut(40000,41500) is {Length:24000} cut&&Math.Abs(cut[0]-0.64f)<1e-5&&Math.Abs(cut[16000]-0.656f)<1e-5,"The worker keeps the last two minutes and cuts a range from them");
        var gap=new RefineAudio();gap.Add(0,new float[16000]);gap.Add(3000,new float[16000]);
        Check(gap.Cut(500,3500)==null&&gap.Cut(0,1000) is {Length:16000}&&gap.Cut(0,70000)==null&&gap.Cut(500,400)==null,"A gap in the capture, a range over a minute or an empty range give no audio");
        Console.WriteLine("PASS: second pass (request, wait, replace, give up, plausibility, word times, audio buffer)");
    }
}