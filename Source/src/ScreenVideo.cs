using System.Diagnostics;
using System.Globalization;
using System.Text;
namespace TkaScribe;

// After a recording the screenshots of each part are encoded into one H.265 (HEVC) MP4 that sits beside the
// transcript/MP3 of that part and carries the same name. The screenshot folder stays; the video only adds a
// much smaller, seekable copy. Every display keeps its full resolution: displays are placed side by side
// (or stacked when they would exceed the HEVC width limit) in one picture, and a display that did not change
// simply keeps showing its last image. Encoding runs in a separate ffmpeg process (libx265) at low priority.
internal sealed record VideoPlan(string Output,string[] Lists,string[] Arguments,int Width,int Height,int Displays,int Images);

internal static class ScreenVideo
{
    // HEVC allows at most ~16888 samples per side and 35,651,584 luma samples (level 6.2).
    internal const int MaxSide=16384;internal const long MaxArea=35_000_000;
    internal static string? FindEncoder(){
        string? fixedPath=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_FFMPEG");if(!string.IsNullOrWhiteSpace(fixedPath))return File.Exists(fixedPath)?fixedPath:null;
        string path=Path.Combine(PortablePaths.ProgramRoot,"Program","Video","ffmpeg.exe");return File.Exists(path)?path:null;
    }
    // Shown in the footer while parts are being encoded ("Encoding video 1/2"); null when idle.
    internal static volatile string? Activity;
    internal static string Seconds(double value)=>Math.Max(.001,value).ToString("0.###",CultureInfo.InvariantCulture);
    // ffconcat list for one display: each image stays visible until the next one; the first image is shown from the part start.
    internal static string ConcatList(IReadOnlyList<(string File,DateTimeOffset Time)> frames,DateTimeOffset start,DateTimeOffset end){
        var text=new StringBuilder("ffconcat version 1.0\n");
        for(int i=0;i<frames.Count;i++){
            var from=i==0?start:frames[i].Time;var to=i+1<frames.Count?frames[i+1].Time:end;
            text.Append("file '").Append(frames[i].File.Replace("'","'\\''")).Append("'\n").Append("duration ").Append(Seconds((to-from).TotalSeconds)).Append('\n');
        }
        // The concat demuxer ignores the duration of the final entry unless the file is named once more.
        if(frames.Count>0)text.Append("file '").Append(frames[^1].File.Replace("'","'\\''")).Append("'\n");
        return text.ToString();
    }
    static (int Width,int Height) Size(string path){using var image=System.Drawing.Image.FromFile(path);return (image.Width,image.Height);}
    internal static int[] Qualities=[30,26,22];
    internal static string QualityLabel(int crf)=>crf switch{30=>"30 · smallest file",22=>"22 · sharper, larger file",_=>"26 · balanced (default)"};
    // Builds the lists and the ffmpeg command for the screenshots of one part. Returns null when there is nothing to encode
    // or the displays cannot be combined within the HEVC limits (the screenshots are then simply kept).
    internal static VideoPlan? Plan(IEnumerable<ScreenShot> shots,string folder,string output,DateTimeOffset start,DateTimeOffset end,int crf,int threads){
        var own=shots.Where(s=>string.Equals(System.IO.Path.GetDirectoryName(s.Path),folder,StringComparison.OrdinalIgnoreCase)&&File.Exists(s.Path)).OrderBy(s=>s.Time).ToList();
        if(own.Count==0)return null;
        var slots=own.GroupBy(s=>s.Display).OrderBy(g=>g.Key).Select(g=>g.ToList()).ToList();
        var sizes=slots.Select(slot=>slot.Select(s=>Size(s.Path)).ToList()).ToList();
        var slotWidth=sizes.Select(list=>list.Max(x=>x.Width)).ToArray();var slotHeight=sizes.Select(list=>list.Max(x=>x.Height)).ToArray();
        bool row=slotWidth.Sum()<=MaxSide;int width=row?slotWidth.Sum():slotWidth.Max(),height=row?slotHeight.Max():slotHeight.Sum();
        width+=width%2;height+=height%2;if(width>MaxSide||height>MaxSide||(long)width*height>MaxArea)return null;
        var lists=new List<string>();var arguments=new List<string>{"-hide_banner","-loglevel","error","-nostdin","-y"};
        for(int i=0;i<slots.Count;i++){
            string list=System.IO.Path.Combine(folder,$".video-display{i+1}.txt");
            File.WriteAllText(list,ConcatList(slots[i].Select(s=>(System.IO.Path.GetFileName(s.Path),s.Time)).ToList(),start,end),new UTF8Encoding(false));lists.Add(list);
            arguments.AddRange(["-f","concat","-safe","0","-i",list]);
        }
        var graph=new StringBuilder();
        // Each display is padded (not scaled) to its slot, so every pixel is kept.
        for(int i=0;i<slots.Count;i++)graph.Append($"[{i}:v]pad={(row?slotWidth[i]:width)}:{(row?height:slotHeight[i])}:0:0:color=black,setsar=1[p{i}];");
        if(slots.Count>1){for(int i=0;i<slots.Count;i++)graph.Append($"[p{i}]");graph.Append($"{(row?"hstack":"vstack")}=inputs={slots.Count}[m];");}else graph.Append("[p0]null[m];");
        graph.Append($"[m]pad={width}:{height}:0:0:color=black,format=yuv420p[out]");
        arguments.AddRange(["-filter_complex",graph.ToString(),"-map","[out]","-fps_mode","vfr","-c:v","libx265","-preset","fast","-crf",crf.ToString(CultureInfo.InvariantCulture),"-pix_fmt","yuv420p","-tag:v","hvc1","-x265-params","log-level=error:pools="+Math.Max(1,threads)+":frame-threads=1","-threads",Math.Max(1,threads).ToString(CultureInfo.InvariantCulture),"-movflags","+faststart","-f","mp4",output+".partial"]);
        return new VideoPlan(output,lists.ToArray(),arguments.ToArray(),width,height,slots.Count,own.Count);
    }
    internal static ProcessJob? BindToLifetime(Process process){try{return new ProcessJob(process);}catch{return null;}}
    // Encodes one part. Returns the finished video path or null (reason via status). Never touches the screenshots.
    internal static async Task<string?> Encode(VideoPlan plan,string encoder,Action<string> status,CancellationToken token){
        string partial=plan.Output+".partial";
        try{
            if(File.Exists(partial))File.Delete(partial);
            var info=new ProcessStartInfo(encoder){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,RedirectStandardInput=true};
            foreach(var a in plan.Arguments)info.ArgumentList.Add(a);
            using var process=Process.Start(info)??throw new InvalidOperationException("The video encoder could not be started.");
            try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
            // Bound to the app's lifetime like the other local runtimes: if the app dies, the encoder ends with it. If the job
            // cannot be created, the video is still encoded.
            using var job=BindToLifetime(process);
            process.StandardInput.Close();var errors=new StringBuilder();process.ErrorDataReceived+=(_,e)=>{if(e.Data!=null&&errors.Length<4000)errors.AppendLine(e.Data);};process.BeginErrorReadLine();process.OutputDataReceived+=(_,_)=>{};process.BeginOutputReadLine();
            using(token.Register(()=>{try{process.Kill(true);}catch{}}))await process.WaitForExitAsync(CancellationToken.None);
            token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0||!File.Exists(partial)||new FileInfo(partial).Length==0)throw new IOException("Encoder exit code "+process.ExitCode+(errors.Length>0?": "+errors.ToString().Trim().Split('\n')[^1].Trim():""));
            File.Move(partial,plan.Output,true);return plan.Output;
        }
        catch(OperationCanceledException){status("Screen video cancelled · screen images are kept");return null;}
        catch(Exception ex){status("Screen video skipped · "+ex.Message+" · screen images are kept");return null;}
        finally{try{if(File.Exists(partial))File.Delete(partial);}catch{}foreach(var list in plan.Lists)try{File.Delete(list);}catch{}}
    }
    // Deletes the screenshots of one part after its video was written. Only the listed image files are removed (never
    // other files), only when the video exists and is not empty, and the folder only if nothing else is left in it.
    internal static int DeleteScreenshots(IEnumerable<ScreenShot> shots,string folder,string video,Action<string> status){
        try{
            if(!File.Exists(video)||new FileInfo(video).Length==0){status("Screen images kept · the video is missing");return 0;}
            int deleted=0;foreach(var shot in shots.Where(s=>string.Equals(System.IO.Path.GetDirectoryName(s.Path),folder,StringComparison.OrdinalIgnoreCase))){try{if(File.Exists(shot.Path)){File.Delete(shot.Path);deleted++;}}catch(Exception fault){Faults.Note("deleting a screen image",fault);}}
            if(Directory.Exists(folder)&&!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
            status($"Screen images deleted after the video · {deleted} images");return deleted;
        }catch(Exception ex){status("Screen images kept · "+ex.Message);return 0;}
    }
    // 0.12.7.2: all screen images of a meeting lie in its one folder; a part takes the images of its time. A display that did not change
    // since the part began has no new image in it, so the last earlier image of that display opens the part (shown from its start).
    internal static List<ScreenShot> PartShots(IReadOnlyList<ScreenShot> shots,IReadOnlyList<(string Name,DateTimeOffset Start)> parts,int i){
        bool Inside(ScreenShot s)=>(i==0||s.Time>=parts[i].Start)&&(i+1>=parts.Count||s.Time<parts[i+1].Start);
        var own=shots.Where(Inside).ToList();
        if(i>0)foreach(var carried in shots.Where(s=>s.Time<parts[i].Start).GroupBy(s=>s.Display).Select(g=>g.MaxBy(s=>s.Time)!))if(!own.Any(s=>s.Display==carried.Display&&s.Time<=parts[i].Start.AddSeconds(1)))own.Add(carried with{Time=parts[i].Start});
        return own;
    }
    // Encodes every part that has screen images, one video per part in the meeting folder, named like the transcript of the part.
    internal static async Task<string[]> Export(IReadOnlyList<ScreenShot> shots,IReadOnlyList<(string Name,DateTimeOffset Start)> parts,string meetingFolder,DateTimeOffset end,int crf,Action<string> status,CancellationToken token){
        var done=new List<string>();string? encoder=FindEncoder();
        if(shots.Count==0||parts.Count==0)return [];
        if(encoder==null){status("Screen video skipped · video encoder not found (Program/Video) · screen images are kept");return [];}
        int threads=Math.Max(1,Environment.ProcessorCount/4);
        for(int i=0;i<parts.Count;i++){
            token.ThrowIfCancellationRequested();
            string folder=meetingFolder;var partEnd=i+1<parts.Count?parts[i+1].Start:end;var mine=PartShots(shots,parts,i);
            VideoPlan? plan;try{plan=Plan(mine,folder,System.IO.Path.Combine(meetingFolder,parts[i].Name+".mp4"),parts[i].Start,partEnd,crf,threads);}catch(Exception ex){status("Screen video skipped · "+ex.Message);continue;}
            if(plan==null){if(mine.Count>0)status("Screen video skipped · displays too large for H.265 or no images · screen images are kept");continue;}
            Activity=parts.Count>1?$"Encoding video {i+1}/{parts.Count}":"Encoding video";status($"Encoding screen video (H.265) · {plan.Displays} display{(plan.Displays==1?"":"s")} · {plan.Width}×{plan.Height} · {plan.Images} images …");
            var watch=Stopwatch.StartNew();string? path=await Encode(plan,encoder,status,token);
            if(path!=null){long bytes=new FileInfo(path).Length;long images=mine.Where(s=>File.Exists(s.Path)).DistinctBy(s=>s.Path).Sum(s=>new FileInfo(s.Path).Length);done.Add(path);status($"Screen video saved · {System.IO.Path.GetFileName(path)} · {bytes/1048576.0:0.0} MB instead of {images/1048576.0:0.0} MB of screen images · {watch.Elapsed.TotalSeconds:0} s");}
        }
        return done.ToArray();
    }
}
