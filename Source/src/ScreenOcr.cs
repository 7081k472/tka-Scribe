using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace TkaScribe;

// Text recognition for screenshots, fully local: PP-OCRv5 mobile detection and the Latin (German/English and other
// Latin-script languages) recognizer, run with ONNX Runtime on the CPU. Both models and the character list ship in
// Program/Ocr. The code follows the published PaddleOCR pipeline: DB detection, axis-aligned text boxes (screen text is
// horizontal), CTC greedy decoding.
internal sealed class OcrEngine : IDisposable
{
    internal const int MaxSide=2560;
    static readonly float[] Mean=[0.485f,0.456f,0.406f],Std=[0.229f,0.224f,0.225f];
    readonly InferenceSession detector,recognizer;readonly string[] dictionary;readonly string detInput,recInput;
    // 0.15.3.1: the detector works on whole screens of changing size and kept all memory it ever needed, about 1.3 GB (measured 2026-12-24). Now it gives
    // it back after every image: about 0.3 GB, and 1.5 instead of 1.4 s per image.
    readonly RunOptions tidy=new();readonly string[] detOutput;
    internal static string Folder=>Path.Combine(PortablePaths.ProgramRoot,"Program","Ocr");
    internal static string DetectorPath=>Path.Combine(Folder,"ppocrv5-mobile-det.onnx");
    internal static string RecognizerPath=>Path.Combine(Folder,"latin-ppocrv5-mobile-rec.onnx");
    internal static string DictionaryPath=>Path.Combine(Folder,"latin-ppocrv5-mobile-rec.yml");
    internal static bool Available=>File.Exists(DetectorPath)&&File.Exists(RecognizerPath)&&File.Exists(DictionaryPath);
    internal sealed record Found(Rectangle Box,string Text,float Confidence);
    internal OcrEngine(int threads=2){
        var options=new SessionOptions{IntraOpNumThreads=Math.Max(1,threads),InterOpNumThreads=1,GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL,LogSeverityLevel=OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR};
        detector=new InferenceSession(DetectorPath,options);recognizer=new InferenceSession(RecognizerPath,options);
        detInput=detector.InputMetadata.Keys.First();recInput=recognizer.InputMetadata.Keys.First();dictionary=ReadDictionary(DictionaryPath);
        detOutput=detector.OutputMetadata.Keys.ToArray();tidy.AddRunConfigEntry("memory.enable_memory_arena_shrinkage","cpu:0");
    }
    // The character list is the PostProcess.character_dict of the recognizer's inference.yml: one "  - x" entry per character.
    internal static string[] ReadDictionary(string yml){
        var list=new List<string>();bool inside=false;
        foreach(string raw in File.ReadLines(yml,Encoding.UTF8)){
            if(!inside){if(raw.TrimEnd()=="  character_dict:")inside=true;continue;}
            if(!raw.StartsWith("  - ",StringComparison.Ordinal))break;
            string value=raw[4..];if(value.Length>=2&&value[0]=='\''&&value[^1]=='\'')value=value[1..^1].Replace("''","'");list.Add(value);
        }
        if(list.Count<100)throw new InvalidDataException("OCR character list is incomplete.");return list.ToArray();
    }
    public void Dispose(){detector.Dispose();recognizer.Dispose();tidy.Dispose();}

    // Whole-screenshot recognition: text lines in reading order.
    internal List<Found> Recognize(Bitmap source){
        var boxes=Detect(source);var found=new List<Found>();
        foreach(var box in boxes){var (text,confidence)=Read(source,box);if(text.Trim().Length>0)found.Add(new(box,text.Trim(),confidence));}
        return found;
    }
    // Joins words that sit on one text line and orders lines top to bottom.
    internal static List<string> Lines(IEnumerable<Found> found,float minimumConfidence=.5f){
        var items=found.Where(f=>f.Confidence>=minimumConfidence).OrderBy(f=>f.Box.Top+f.Box.Height/2.0).ToList();var lines=new List<List<Found>>();
        foreach(var item in items){
            double centre=item.Box.Top+item.Box.Height/2.0;var line=lines.LastOrDefault();
            if(line!=null){double lineCentre=line.Average(x=>x.Box.Top+x.Box.Height/2.0),lineHeight=line.Average(x=>x.Box.Height);if(Math.Abs(centre-lineCentre)<=lineHeight*.5){line.Add(item);continue;}}
            lines.Add([item]);
        }
        return lines.Select(l=>string.Join(" ",l.OrderBy(x=>x.Box.Left).Select(x=>x.Text))).ToList();
    }

    List<Rectangle> Detect(Bitmap source){
        double ratio=Math.Min(1.0,(double)MaxSide/Math.Max(source.Width,source.Height));
        int width=Math.Max(32,(int)Math.Round(source.Width*ratio/32)*32),height=Math.Max(32,(int)Math.Round(source.Height*ratio/32)*32);
        using var resized=Resize(source,width,height);var input=new DenseTensor<float>([1,3,height,width]);var data=input.Buffer.Span;int plane=width*height;
        var rect=new Rectangle(0,0,width,height);var bits=resized.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{unsafe{for(int y=0;y<height;y++){byte* row=(byte*)bits.Scan0+y*bits.Stride;for(int x=0;x<width;x++){int p=y*width+x;for(int c=0;c<3;c++)data[c*plane+p]=(row[x*3+c]/255f-Mean[c])/Std[c];}}}}finally{resized.UnlockBits(bits);}
        using var results=detector.Run([NamedOnnxValue.CreateFromTensor(detInput,input)],detOutput,tidy);var map=results.First().AsEnumerable<float>().ToArray();
        // Threshold the probability map, collect connected regions (iterative flood fill) and expand them like DBNet's unclip.
        var seen=new bool[plane];var boxes=new List<Rectangle>();var stack=new Stack<int>();
        for(int start=0;start<plane;start++){
            if(seen[start]||map[start]<=.3f)continue;int minX=width,minY=height,maxX=0,maxY=0,count=0;seen[start]=true;stack.Push(start);
            while(stack.Count>0){
                int p=stack.Pop();int x=p%width,y=p/width;count++;if(x<minX)minX=x;if(x>maxX)maxX=x;if(y<minY)minY=y;if(y>maxY)maxY=y;
                if(x>0&&!seen[p-1]&&map[p-1]>.3f){seen[p-1]=true;stack.Push(p-1);}if(x<width-1&&!seen[p+1]&&map[p+1]>.3f){seen[p+1]=true;stack.Push(p+1);}
                if(y>0&&!seen[p-width]&&map[p-width]>.3f){seen[p-width]=true;stack.Push(p-width);}if(y<height-1&&!seen[p+width]&&map[p+width]>.3f){seen[p+width]=true;stack.Push(p+width);}
            }
            int w=maxX-minX+1,h=maxY-minY+1;if(count<10||w<3||h<3)continue;
            double score=0;for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)score+=map[y*width+x];score/=(double)w*h;if(score<.5)continue;
            double distance=(double)w*h*1.5/(2.0*(w+h));
            int left=(int)Math.Floor((minX-distance)/ratio),top=(int)Math.Floor((minY-distance)/ratio),right=(int)Math.Ceiling((maxX+1+distance)/ratio),bottom=(int)Math.Ceiling((maxY+1+distance)/ratio);
            left=Math.Max(0,left);top=Math.Max(0,top);right=Math.Min(source.Width,right);bottom=Math.Min(source.Height,bottom);
            if(right-left>=4&&bottom-top>=4)boxes.Add(Rectangle.FromLTRB(left,top,right,bottom));
        }
        return boxes;
    }
    (string Text,float Confidence) Read(Bitmap source,Rectangle box){
        int height=48,width=Math.Clamp((int)Math.Ceiling(48.0*box.Width/box.Height),16,1600);
        using var crop=new Bitmap(width,height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(crop)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.DrawImage(source,new Rectangle(0,0,width,height),box,GraphicsUnit.Pixel);}
        var input=new DenseTensor<float>([1,3,height,width]);var data=input.Buffer.Span;int plane=width*height;var bits=crop.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{unsafe{for(int y=0;y<height;y++){byte* row=(byte*)bits.Scan0+y*bits.Stride;for(int x=0;x<width;x++){int p=y*width+x;for(int c=0;c<3;c++)data[c*plane+p]=(row[x*3+c]/255f-.5f)/.5f;}}}}finally{crop.UnlockBits(bits);}
        using var results=recognizer.Run([NamedOnnxValue.CreateFromTensor(recInput,input)]);var output=results.First();var tensor=output.AsTensor<float>();
        int steps=tensor.Dimensions[1],classes=tensor.Dimensions[2];var flat=output.AsEnumerable<float>().ToArray();
        var text=new StringBuilder();int previous=0;double sum=0;int kept=0;
        for(int t=0;t<steps;t++){
            int best=0;float top=float.MinValue;for(int c=0;c<classes;c++){float v=flat[t*classes+c];if(v>top){top=v;best=c;}}
            if(best!=0&&best!=previous){text.Append(best-1<dictionary.Length?dictionary[best-1]:" ");sum+=top;kept++;}
            previous=best;
        }
        return (text.ToString(),kept==0?0:(float)(sum/kept));
    }
    static Bitmap Resize(Bitmap source,int width,int height){
        var result=new Bitmap(width,height,PixelFormat.Format24bppRgb);
        if(width==source.Width&&height==source.Height){using var g0=Graphics.FromImage(result);g0.DrawImageUnscaled(source,0,0);return result;}
        using var g=Graphics.FromImage(result);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.DrawImage(source,new Rectangle(0,0,width,height),new Rectangle(0,0,source.Width,source.Height),GraphicsUnit.Pixel);return result;
    }
}

internal sealed record ScreenText(DateTimeOffset Time,int Display,string Text,string? Image=null);

// Background worker: reads every saved screenshot, keeps only lines that were not already on that display, appends them
// to "<transcript part name>.screen-ocr.txt" in the shared folder and offers them to the summary.
// It runs on one low-priority thread and never blocks capture, audio or recognition.
internal sealed class ScreenOcr : IDisposable
{
    readonly BlockingCollection<ScreenShot> queue=new();readonly Thread thread;readonly Action<string> status;readonly object gate=new();readonly List<ScreenText> texts=new();
    readonly Dictionary<int,HashSet<string>> previous=new();string lastFolder="";OcrEngine? engine;bool reported;int pending;
    internal ScreenOcr(Action<string> status){this.status=status;thread=new Thread(Loop){IsBackground=true,Name="Screen OCR",Priority=ThreadPriority.BelowNormal};thread.Start();}
    internal ScreenText[] Texts {get{lock(gate)return texts.ToArray();}}
    internal Action<ScreenText>? Read;   // each new text, on the OCR thread (0.15.1.4: it goes into the transcript)
    internal int Pending=>Volatile.Read(ref pending);
    internal void Enqueue(ScreenShot shot){Interlocked.Increment(ref pending);try{queue.Add(shot);}catch(InvalidOperationException){Interlocked.Decrement(ref pending);}}
    // Stops accepting images and waits until everything queued is read (or the time limit passes).
    internal bool Complete(TimeSpan limit){try{queue.CompleteAdding();}catch(ObjectDisposedException){}return thread.Join(limit);}
    internal static string TextFile(string partFolder){string trimmed=partFolder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);return Path.Combine(trimmed,Path.GetFileName(trimmed)+".screen-ocr.txt");}
    internal static string Key(string line)=>string.Join(' ',line.ToLowerInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
    void Loop(){
        foreach(var shot in queue.GetConsumingEnumerable()){
            try{Process(shot);}catch(Exception ex){if(!reported){reported=true;status("Screen text skipped · "+ex.Message);}}
            finally{Interlocked.Decrement(ref pending);}
        }
        engine?.Dispose();engine=null;
    }
    void Process(ScreenShot shot){
        if(!File.Exists(shot.Path))return;
        if(engine==null){if(!OcrEngine.Available)throw new FileNotFoundException("OCR models not found (Program/Ocr)");engine=new OcrEngine(Math.Max(1,Math.Min(4,Environment.ProcessorCount/4)));}
        string folder=System.IO.Path.GetDirectoryName(shot.Path)!;if(!string.Equals(folder,lastFolder,StringComparison.OrdinalIgnoreCase)){previous.Clear();lastFolder=folder;}
        List<string> lines;using(var bitmap=new Bitmap(shot.Path))lines=OcrEngine.Lines(engine.Recognize(bitmap)).Where(l=>l.Trim().Length>=3).ToList();
        var known=previous.GetValueOrDefault(shot.Display)??[];var fresh=lines.Where(l=>!known.Contains(Key(l))).ToList();previous[shot.Display]=lines.Select(Key).ToHashSet();
        if(fresh.Count==0)return;
        string text=string.Join("\n",fresh);var read=new ScreenText(shot.Time,shot.Display,text,shot.Path);lock(gate)texts.Add(read);
        try{Read?.Invoke(read);}catch(Exception ex){Faults.Note("screen text in the transcript",ex);}
        var header=$"[{shot.Time.ToLocalTime():yyyy-MM-dd HH:mm:ss}] Display {shot.Display}";
        File.AppendAllText(TextFile(folder),header+"\n"+text+"\n\n",new UTF8Encoding(false));
    }
    public void Dispose(){Complete(TimeSpan.FromSeconds(1));}
}
