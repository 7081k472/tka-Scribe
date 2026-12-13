using NAudio.CoreAudioApi;
using NAudio.Dsp;
namespace TkaScribe;
internal record AudioDevice(string Name,string? Id)
{
    public override string ToString()=>Name;
    public static AudioDevice[] List(bool playback)
    {
        using var e=new MMDeviceEnumerator();var flow=playback?DataFlow.Render:DataFlow.Capture;
        var result=new List<AudioDevice>{new("Windows default device",null)};
        foreach(var d in e.EnumerateAudioEndPoints(flow,DeviceState.Active)){using(d)result.Add(new(d.FriendlyName,d.ID));}
        return result.ToArray();
    }
}
internal static class Spectrum
{
    public static float[] Measure(float[] samples)
    {
        var bins=new Complex[256];for(int i=0;i<Math.Min(256,samples.Length);i++)bins[i].X=samples[i]*(float)(0.5-0.5*Math.Cos(2*Math.PI*i/255));
        FastFourierTransform.FFT(true,8,bins);int[] edges=[1,3,5,9,17,33,65,128];var levels=new float[7];
        for(int band=0;band<7;band++){double power=0;for(int i=edges[band];i<edges[band+1];i++)power+=bins[i].X*bins[i].X+bins[i].Y*bins[i].Y;levels[band]=(float)Math.Clamp((20*Math.Log10(Math.Sqrt(power)+1e-8)+65)/65,0,1);}
        return levels;
    }
}
