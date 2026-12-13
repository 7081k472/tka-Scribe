using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
namespace TkaScribe;

// Screen video: layout/command planning (no encoder needed) and, with --video-test, a real H.265 encode.
internal static class VideoTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Slide(string folder,int display,DateTimeOffset time,int width,int height,string text,ScreenRecorder recorder,out ScreenShot shot){
        using var bitmap=new Bitmap(width,height,PixelFormat.Format24bppRgb);using(var g=Graphics.FromImage(bitmap)){g.Clear(display%2==0?Color.FromArgb(24,28,40):Color.White);using var font=new Font("Segoe UI",11);using var big=new Font("Segoe UI",34,FontStyle.Bold);var ink=display%2==0?Brushes.White:Brushes.Black;g.DrawString("Display "+display+" · "+text,big,ink,40,40);for(int line=0;line<22;line++)g.DrawString($"{text} · line {line} · Quarterly budget 2027 and project plan, small readable 11 pt text",font,ink,40,160+line*28);}
        string? path=recorder.Store(bitmap,display,time,folder);if(path==null)throw new Exception("Slide was treated as unchanged");shot=new ScreenShot(path,time,display);return path;
    }
    // Planning only: deterministic and fast, runs in --test.
    internal static void Unit(){
        string root=Path.Combine(Path.GetTempPath(),"tka-video-"+Guid.NewGuid().ToString("N"));string folder=Path.Combine(root,"part");Directory.CreateDirectory(folder);
        try{
            var start=new DateTimeOffset(2026,11,10,9,0,0,TimeSpan.Zero);var shots=new List<ScreenShot>();ScreenShot a2;
            using(var recorder=new ScreenRecorder(new(){Enabled=false},_=>null,_=>{})){
                Slide(folder,1,start.AddSeconds(1),1920,1080,"A",recorder,out var a1);Slide(folder,2,start.AddSeconds(1),1280,1024,"B",recorder,out var b1);Slide(folder,3,start.AddSeconds(1),2560,1440,"C",recorder,out var c1);
                Slide(folder,1,start.AddSeconds(31),1920,1080,"A2",recorder,out a2);shots.AddRange([a1,b1,c1,a2]);
                var unchanged=new Bitmap(1280,1024,PixelFormat.Format24bppRgb);using(var g=Graphics.FromImage(unchanged))g.Clear(Color.Black);recorder.Store(unchanged,2,start.AddSeconds(2),folder);
                string other=Path.Combine(root,"next-part");Check(recorder.Store(unchanged,2,start.AddSeconds(3),other)!=null,"A new part folder starts with an image of every display again (dedupe is reset per folder)");unchanged.Dispose();
            }
            var plan=ScreenVideo.Plan(shots,folder,Path.Combine(root,"part.mp4"),start,start.AddSeconds(61),26,2);
            Check(plan!=null&&plan.Displays==3&&plan.Images==4,"Plan covers three displays and four images");
            Check(plan!.Width==1920+1280+2560&&plan.Height==1440,$"Displays sit side by side at full resolution: {plan.Width}x{plan.Height}");
            string joined=string.Join(" ",plan.Arguments);Check(joined.Contains("hstack=inputs=3")&&joined.Contains("libx265")&&joined.Contains("-crf 26")&&joined.Contains("hvc1")&&!joined.Contains("scale="),"Command uses H.265, no scaling, and joins the displays with hstack");
            string list=File.ReadAllText(plan.Lists[0]);var lines=list.Split('\n',StringSplitOptions.RemoveEmptyEntries);
            Check(lines[0]=="ffconcat version 1.0"&&lines[2]=="duration 31"&&lines[4]=="duration 30"&&lines[^1].StartsWith("file ")&&lines[^2]!=lines[^1],$"Display 1 list: first image shown from the part start (31 s), second for the rest (30 s), last entry repeated: {string.Join('|',lines)}");
            Check(ScreenVideo.Qualities.Contains(new ScreenshotOptions().VideoQuality)&&new ScreenshotOptions().Video,"Video is on by default at the balanced quality");
            foreach(var l in plan.Lists)File.Delete(l);
            Check(ScreenVideo.Plan(shots,Path.Combine(root,"empty"),Path.Combine(root,"x.mp4"),start,start.AddSeconds(5),26,1)==null,"A folder without images produces no video");
            // 0.12.7.2: all parts share the meeting folder, so an unchanged display is not saved again at a part boundary; the video of the
            // next part starts with the last earlier image of every display.
            var parts=new[]{("m_part1",start),("m_part2",start.AddSeconds(30))};
            var second=ScreenVideo.PartShots(shots,parts,1);var firstPart=ScreenVideo.PartShots(shots,parts,0);
            Check(firstPart.Count==3&&firstPart.All(s=>s.Time<start.AddSeconds(30)),"The first part has the images of its own time");
            Check(second.Count==3&&second.Count(s=>s.Display==1)==1&&second.Single(s=>s.Display==1).Path==a2.Path&&second.Where(s=>s.Display!=1).All(s=>s.Time==start.AddSeconds(30)&&shots.Any(o=>o.Path==s.Path)),"The second part carries the last image of the displays that did not change, from its start: "+string.Join(", ",second.Select(s=>s.Display+"@"+(s.Time-start).TotalSeconds)));
            // Wide arrangements are stacked, impossible ones are skipped (the screenshots stay).
            var wide=new List<ScreenShot>();string wideFolder=Path.Combine(root,"wide");Directory.CreateDirectory(wideFolder);using(var recorder=new ScreenRecorder(new(){Enabled=false},_=>null,_=>{})){for(int d=1;d<=3;d++){Slide(wideFolder,d,start.AddSeconds(1),6000,1000,"W",recorder,out var w);wide.Add(w);}}
            var stacked=ScreenVideo.Plan(wide,wideFolder,Path.Combine(root,"wide.mp4"),start,start.AddSeconds(10),26,1);Check(stacked!=null&&stacked.Width==6000&&stacked.Height==3000&&string.Join(" ",stacked.Arguments).Contains("vstack=inputs=3"),$"Displays too wide for one row are stacked: {stacked?.Width}x{stacked?.Height}");foreach(var l in stacked!.Lists)File.Delete(l);
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        // Optional clean-up: only after a real video exists, only the listed images, never other files.
        string cleanRoot=Path.Combine(Path.GetTempPath(),"tka-clean-"+Guid.NewGuid().ToString("N"));
        try{
            string part=Path.Combine(cleanRoot,"part0001");Directory.CreateDirectory(part);var kept=new List<ScreenShot>();var when=DateTimeOffset.UtcNow;
            ScreenShot Make(string name){string p=Path.Combine(part,name);File.WriteAllBytes(p,[1,2,3]);return new ScreenShot(p,when,1);}
            var images=new[]{Make("a_display1.jpg"),Make("b_display1.jpg")};string video=Path.Combine(cleanRoot,"part0001.mp4");
            Check(ScreenVideo.DeleteScreenshots(images,part,video,_=>{})==0&&images.All(i=>File.Exists(i.Path)),"Screenshots are kept when the video is missing");
            File.WriteAllBytes(video,[]);Check(ScreenVideo.DeleteScreenshots(images,part,video,_=>{})==0&&images.All(i=>File.Exists(i.Path)),"Screenshots are kept when the video is empty");
            File.WriteAllBytes(video,[1]);File.WriteAllText(Path.Combine(part,"notes.txt"),"keep me");
            Check(ScreenVideo.DeleteScreenshots(images,part,video,_=>{})==2&&images.All(i=>!File.Exists(i.Path))&&File.Exists(Path.Combine(part,"notes.txt"))&&Directory.Exists(part),"Only the listed screenshots are deleted; other files and their folder stay");
            File.Delete(Path.Combine(part,"notes.txt"));var more=new[]{Make("c_display1.jpg")};ScreenVideo.DeleteScreenshots(more,part,video,_=>{});Check(!Directory.Exists(part)&&File.Exists(video),"An emptied screenshot folder is removed, the video stays");
            Check(!new ScreenshotOptions().DeleteAfterVideo,"Deleting screenshots after the video is off by default");
        }finally{if(Directory.Exists(cleanRoot))Directory.Delete(cleanRoot,true);}
        Console.WriteLine("PASS: screen video plan: displays side by side at full resolution, stacked when too wide, durations from real capture times, per-folder dedupe reset, unchanged displays carried into the next part");
    }
    // Real encode with the bundled (or LIVE_TRANSCRIPT_FFMPEG) encoder; prints measurements as JSON.
    internal static async Task<int> Run(string folder){
        string? encoder=ScreenVideo.FindEncoder();if(encoder==null){Console.Error.WriteLine("No video encoder found");return 3;}
        if(Directory.Exists(folder))Directory.Delete(folder,true);string part=Path.Combine(folder,"2026-11-10_09-00-00-000_abcd1234_Test");Directory.CreateDirectory(part);
        var start=DateTimeOffset.UtcNow.AddMinutes(-3);var shots=new List<ScreenShot>();var sizes=new[]{(1920,1080),(2560,1440),(1366,768)};
        using(var recorder=new ScreenRecorder(new(){Enabled=false,JpegQuality=50},_=>null,_=>{})){
            for(int tick=0;tick<12;tick++){for(int d=1;d<=3;d++)if(tick==0||(tick+d)%3==0){Slide(part,d,start.AddSeconds(tick*10),sizes[d-1].Item1,sizes[d-1].Item2,"slide "+tick,recorder,out var s);shots.Add(s);}}
        }
        var end=start.AddSeconds(130);var messages=new List<string>();var watch=Stopwatch.StartNew();
        string[] made=await ScreenVideo.Export(shots,[(Path.GetFileName(part)+"_part1",start)],part,end,26,m=>{messages.Add(m);Console.Error.WriteLine(m);},CancellationToken.None);
        Check(made.Length==1&&File.Exists(made[0]),"The video file was created: "+string.Join(" | ",messages));
        // Verify codec, canvas size and duration by decoding the container header.
        var probe=new ProcessStartInfo(encoder,["-hide_banner","-i",made[0],"-f","null","-"]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};using var process=Process.Start(probe)!;string log=await process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();
        Check(log.Contains("Video: hevc")&&log.Contains("hvc1")&&log.Contains("5846x1440"),"Video is H.265 with all three displays at full resolution (canvas width 1920+2560+1366): "+log[..Math.Min(600,log.Length)]);
        Check(!Directory.EnumerateFiles(part,".video-*").Any()&&!File.Exists(made[0]+".partial"),"Work files are removed");
        long jpgBytes=shots.Sum(s=>new FileInfo(s.Path).Length),videoBytes=new FileInfo(made[0]).Length;
        Check(videoBytes>0&&videoBytes<jpgBytes,$"Video ({videoBytes}) is smaller than the screenshots ({jpgBytes})");
        Console.WriteLine(JsonSerializer.Serialize(new{video=Path.GetFileName(made[0]),videoBytes,screenshotBytes=jpgBytes,screenshots=shots.Count,encodeSeconds=Math.Round(watch.Elapsed.TotalSeconds,1),ratio=Math.Round((double)videoBytes/jpgBytes,3),summary=messages.LastOrDefault()}));
        return 0;
    }
}
