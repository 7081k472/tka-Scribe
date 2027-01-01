using System.Diagnostics;
using NAudio.MediaFoundation;
using NAudio.Wave;
namespace TkaScribe;

// MP3 files are written by the encoder of Windows (Media Foundation). Windows N has none, and some company images leave it out; the recording
// then stayed as a large WAV file. 0.15.6.1: the bundled FFmpeg (Program/Video) takes over, with the same format. The same for reading.
internal static class Mp3
{
    // Tests: behave like a Windows without media features. The value holds for the calling task only.
    internal static readonly AsyncLocal<bool> WithoutWindows=new();
    static int noted;static readonly TimeSpan Limit=TimeSpan.FromMinutes(10);
    static void Windows(){if(WithoutWindows.Value)throw new InvalidOperationException("No media features in this Windows.");MediaFoundationApi.Startup();}
    static void Note(Exception fault){if(Interlocked.Exchange(ref noted,1)==0)Faults.Note("Windows MP3 support; FFmpeg is used instead",fault);}

    internal static void Encode(string wave,string target,int rate,int channels,int bits){
        try{
            Windows();using var input=new WaveFileReader(wave);using var resample=new MediaFoundationResampler(input,new WaveFormat(rate,16,channels));
            MediaFoundationEncoder.EncodeToMp3(resample,target,bits);
        }catch(Exception fault){
            // The first error is the one to report when FFmpeg cannot do it either (a full drive, a missing file).
            if(!Convert(["-i",wave,"-map_metadata","-1","-ac",channels.ToString(),"-ar",rate.ToString(),"-c:a","libmp3lame","-b:a",bits.ToString(),"-f","mp3",target],null)||new FileInfo(target) is not {Exists:true,Length:>0}){
                try{File.Delete(target);}catch(Exception left){Faults.Note("removing an unfinished MP3",left);}
                throw;
            }
            Note(fault);
        }
    }
    // 16-bit audio of a file of ours (MP3 or WAV) for playing or measuring.
    internal static WaveStream Open(string path){
        try{Windows();return new MediaFoundationReader(path);}
        catch(Exception fault){
            var pcm=new MemoryStream();if(!Convert(["-i",path,"-ac","1","-ar","16000","-c:a","pcm_s16le","-f","s16le","pipe:1"],pcm)||pcm.Length==0)throw;
            Note(fault);pcm.Position=0;return new RawSourceWaveStream(pcm,new WaveFormat(16000,16,1));
        }
    }
    static bool Convert(string[] arguments,Stream? output){
        if(ScreenVideo.FindEncoder() is not {} program)return false;
        try{
            var info=new ProcessStartInfo(program){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
            foreach(string a in (string[])["-nostdin","-hide_banner","-loglevel","error","-y",..arguments])info.ArgumentList.Add(a);
            using var process=Process.Start(info);if(process==null)return false;using var job=ScreenVideo.BindToLifetime(process);
            try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(Exception){} // it may have ended already
            var errors=process.StandardError.ReadToEndAsync();var copy=process.StandardOutput.BaseStream.CopyToAsync(output??Stream.Null);
            if(!process.WaitForExit(Limit)){process.Kill(true);return false;}
            copy.GetAwaiter().GetResult();if(process.ExitCode==0)return true;
            Faults.Note("FFmpeg audio",new IOException(errors.GetAwaiter().GetResult().Trim()));return false;
        }catch(Exception fault){Faults.Note("FFmpeg audio",fault);return false;}
    }
}
