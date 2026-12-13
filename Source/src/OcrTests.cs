using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
namespace TkaScribe;

// Screen text recognition: unit checks that need no model files, and a real run (--ocr-test) on synthetic slides that
// are stored exactly like screenshots (JPEG, default quality).
internal static class OcrTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        Check(ScreenOcr.Key("  Quarterly   BUDGET\t2027 ")=="quarterly budget 2027","Line keys ignore case and spacing");
        Check(ScreenOcr.TextFile(@"C:\x\2026-11-10_09-00-00-000_abcd1234_part0001_Test")==@"C:\x\2026-11-10_09-00-00-000_abcd1234_part0001_Test\2026-11-10_09-00-00-000_abcd1234_part0001_Test.screen-ocr.txt","Screen text file lies in the folder of the transcript part and is named like it");
        var found=new List<OcrEngine.Found>{new(new Rectangle(300,10,100,20),"world",.9f),new(new Rectangle(10,12,100,20),"Hello",.9f),new(new Rectangle(10,60,200,20),"Second line",.95f),new(new Rectangle(10,100,50,20),"noise",.2f)};
        var lines=OcrEngine.Lines(found);Check(lines.Count==2&&lines[0]=="Hello world"&&lines[1]=="Second line","Words on one row are joined left to right, rows follow top to bottom, low-confidence text is dropped");
        string yml=Path.Combine(Path.GetTempPath(),"tka-dict-"+Guid.NewGuid()+".yml");
        try{File.WriteAllLines(yml,new[]{"PostProcess:","  name: CTCLabelDecode","  character_dict:","  - A","  - ''''","  - '0'","  - ä","  - ß","  - \\"}.Concat(Enumerable.Range(0,120).Select(i=>"  - "+(char)('a'+i%26))).Append("  use_space_char: true"));
            var dictionary=OcrEngine.ReadDictionary(yml);Check(dictionary[0]=="A"&&dictionary[1]=="'"&&dictionary[2]=="0"&&dictionary[3]=="ä"&&dictionary[4]=="ß"&&dictionary[5]=="\\"&&dictionary.Length==126,"Character list parser handles plain and quoted entries");}finally{File.Delete(yml);}
        Console.WriteLine("PASS: screen text unit checks (line keys, file name, line grouping, character list)");
    }
    static void Slide(string path,bool dark){
        using var image=new Bitmap(1920,1080,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(image)){
            g.Clear(dark?Color.FromArgb(30,30,30):Color.White);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;var ink=dark?Brushes.White:Brushes.Black;
            using var title=new Font("Segoe UI",40,FontStyle.Bold);using var body=new Font("Segoe UI",20);using var normal=new Font("Segoe UI",12);using var small=new Font("Segoe UI",9);
            g.DrawString("Project Atlas · Budget 2027",title,ink,80,60);g.DrawString("Release date: 14 March",body,ink,80,180);g.DrawString("Verantwortlich: Qualitätsprüfung, Müller & Söhne",body,ink,80,240);
            for(int i=0;i<8;i++)g.DrawString($"Zeile {i+1}: Der Zeitplan für das Projekt wurde angepasst. Meeting notes and action items.",normal,ink,80,340+i*26);
            g.DrawString("Reference number 48213 · synthetic test slide, small 9 pt text",small,ink,80,620);
        }
        ScreenRecorder.Save(image,path,new ScreenshotOptions().JpegQuality);
    }
    // Statistics for any screenshot files (no text is printed): lines, characters, mean confidence, seconds.
    internal static int Images(IEnumerable<string> paths){
        if(!OcrEngine.Available){Console.Error.WriteLine("OCR models missing: "+OcrEngine.Folder);return 3;}
        using var engine=new OcrEngine(4);var rows=new List<object>();
        foreach(string path in paths){using var bitmap=new Bitmap(path);var watch=Stopwatch.StartNew();var found=engine.Recognize(bitmap);watch.Stop();var lines=OcrEngine.Lines(found);
            rows.Add(new{file=Path.GetFileName(path),pixels=$"{bitmap.Width}x{bitmap.Height}",boxes=found.Count,lines=lines.Count,characters=lines.Sum(l=>l.Length),meanConfidence=found.Count==0?0:Math.Round(found.Average(f=>f.Confidence),3),seconds=Math.Round(watch.Elapsed.TotalSeconds,2)});}
        Console.WriteLine(JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));return 0;
    }
    // Real inference with the packaged engine. Prints measurements (this PC only).
    internal static int Run(string folder){
        if(!OcrEngine.Available){Console.Error.WriteLine("OCR models missing: "+OcrEngine.Folder);return 3;}
        if(Directory.Exists(folder))Directory.Delete(folder,true);string part=Path.Combine(folder,"2026-11-10_09-00-00-000_abcd1234_part0001_Test");Directory.CreateDirectory(part);
        var results=new List<(int Display,string Expected,bool Found)>();bool allFound=true;var texts=new List<ScreenText>();
        var messages=new List<string>();using var ocr=new ScreenOcr(m=>{messages.Add(m);Console.Error.WriteLine(m);});var start=DateTimeOffset.UtcNow;int index=0;
        foreach(bool dark in new[]{false,true}){
            string path=Path.Combine(part,$"{start.AddSeconds(index*15).ToLocalTime():yyyy-MM-dd_HH-mm-ss}_display{index+1}.jpg");Slide(path,dark);ocr.Enqueue(new ScreenShot(path,start.AddSeconds(index*15),index+1));index++;
        }
        // The same slide again on display 1 must add no new lines (only changed lines are written).
        string again=Path.Combine(part,"again_display1.jpg");Slide(again,false);var watch=Stopwatch.StartNew();ocr.Enqueue(new ScreenShot(again,start.AddSeconds(45),1));
        Check(ocr.Complete(TimeSpan.FromMinutes(3)),"OCR finished in time");watch.Stop();
        texts=ocr.Texts.ToList();string file=ScreenOcr.TextFile(part);Check(File.Exists(file),"Screen text file exists: "+string.Join(" | ",messages));string all=File.ReadAllText(file);
        string[] expected=["Project Atlas","Budget 2027","14 March","Qualitätsprüfung","Müller","Söhne","Zeitplan für das Projekt","action items","48213"];
        foreach(var text in texts){foreach(string e in expected){bool hit=text.Text.Contains(e,StringComparison.OrdinalIgnoreCase);results.Add((text.Display,e,hit));if(!hit)allFound=false;}}
        Check(texts.Count==2,$"Two images produced text; the identical repeat added nothing (entries={texts.Count})");
        Console.WriteLine(JsonSerializer.Serialize(new{version=BuildInfo.Version,synthetic=true,test="screen_text_ocr",images=3,entriesWritten=texts.Count,fileBytes=new FileInfo(file).Length,expectedPhrasesFoundPercent=Math.Round(100.0*results.Count(r=>r.Found)/Math.Max(1,results.Count)),lastImageSeconds=Math.Round(watch.Elapsed.TotalSeconds,1),results=results.Select(r=>new{r.Display,r.Expected,r.Found}),sample=all.Length>400?all[..400]:all}));
        return allFound?0:1;
    }
}