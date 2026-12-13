namespace TkaScribe;

// Level adjustment of the signal that goes to the recognizer (saved audio and speaker analysis are not touched). Quiet microphones are raised and loud
// sources are lowered towards a typical speech level, slowly (about a second to rise, a twentieth of a second to fall), so words keep their natural
// loudness differences. The gain only follows speech: in pauses and in noise (signal not clearly above the measured noise floor) it is held, so
// background noise is not pumped up. It is limited to -6 .. +18 dB and never lets a packet clip. State is continuous across packets.
internal sealed class LevelNormalizer
{
    internal const double TargetRms=.05,MinGain=.5,MaxGain=8,PeakLimit=.98,SilenceFloor=.003;
    double gain=1,applied=1,smoothed,floor=.002;
    internal double GainDb=>20*Math.Log10(gain);
    public void Reset(){gain=applied=1;smoothed=0;floor=.002;}
    public float[] Process(float[] source,int rate=16000){
        int n=source.Length;if(n==0)return source;
        double sum=0,peak=0;
        for(int i=0;i<n;i++){double x=float.IsFinite(source[i])?source[i]:0;sum+=x*x;peak=Math.Max(peak,Math.Abs(x));}
        double rms=Math.Sqrt(sum/n),seconds=n/(double)rate;
        // noise floor: falls at once to quieter packets, rises slowly (about two minutes), so pauses between words keep it near the real noise level
        floor=rms<floor?rms:floor+(rms-floor)*Math.Min(1,seconds/120);floor=Math.Clamp(floor,.0005,.01);
        double target=gain;
        if(rms>Math.Max(SilenceFloor,floor*3)){
            smoothed=smoothed==0?rms:smoothed+(rms-smoothed)*Math.Min(1,seconds/.4);
            double wanted=Math.Clamp(TargetRms/Math.Max(smoothed,1e-6),MinGain,MaxGain),tau=wanted<gain?.05:1.5;
            target=gain+(wanted-gain)*(1-Math.Exp(-seconds/tau));
        }
        gain=target;
        // this packet never clips; the gain state itself is not lowered by a single peak
        double now=peak>0?Math.Min(target,PeakLimit/peak):target;
        var output=new float[n];
        for(int i=0;i<n;i++){
            double x=float.IsFinite(source[i])?source[i]:0,g=applied+(now-applied)*(i+1)/n;
            output[i]=(float)Math.Clamp(x*g,-1,1);
        }
        applied=now;return output;
    }
}
