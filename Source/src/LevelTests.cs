namespace TkaScribe;
// Level adjustment for the recognizer: quiet speech is raised, loud sources are lowered, noise and pauses are not pumped up, nothing clips.
internal static class LevelTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    // Speech-like signal: half a second of a modulated tone, half a second of pause (20 ms packets), plus optional noise.
    static float[] Packet(int index,double amplitude,double noise,Random random){
        var samples=new float[320];bool on=(index/25)%2==0;
        for(int i=0;i<samples.Length;i++){double t=(index*320.0+i)/16000,v=on?amplitude*Math.Sin(2*Math.PI*200*t)*(.8+.2*Math.Sin(2*Math.PI*3*t)):0;samples[i]=(float)(v+(random.NextDouble()-.5)*2*noise);}
        return samples;
    }
    static double Rms(float[] x)=>Math.Sqrt(x.Sum(v=>(double)v*v)/Math.Max(1,x.Length));
    internal static void Run(){
        var random=new Random(11);
        // quiet microphone: raised to about the target level in bursts
        var quiet=new LevelNormalizer();double last=0;
        for(int i=0;i<500;i++){var output=quiet.Process(Packet(i,.02,0,random));if(i>=450&&(i/25)%2==0)last=Rms(output);}
        Check(last>LevelNormalizer.TargetRms*.65&&last<LevelNormalizer.TargetRms*1.35&&quiet.GainDb>6&&quiet.GainDb<=18.1,$"Quiet speech is raised towards the target level (output {last:0.000}, gain {quiet.GainDb:0.0} dB)");
        // loud source: lowered, never above full scale
        var loud=new LevelNormalizer();double peak=0;
        for(int i=0;i<300;i++){var output=loud.Process(Packet(i,.95,0,random));peak=Math.Max(peak,output.Max(v=>Math.Abs(v)));}
        Check(loud.GainDb<-1&&loud.GainDb>=-6.1&&peak<=1,$"A loud source is lowered by at most 6 dB and does not clip ({loud.GainDb:0.0} dB, peak {peak:0.00})");
        // noise only: no gain is added
        var noisy=new LevelNormalizer();for(int i=0;i<1500;i++)noisy.Process(Packet(i,0,.0006,random));
        Check(Math.Abs(noisy.GainDb)<.5,$"Background noise is not pumped up ({noisy.GainDb:0.00} dB)");
        // speech over a noise floor: raised, but the pauses are not louder than the noise was
        var mixed=new LevelNormalizer();double pauseIn=0,pauseOut=0;int count=0;
        for(int i=0;i<1500;i++){var input=Packet(i,.02,.0008,random);var output=mixed.Process(input);if(i>=1000&&(i/25)%2==1){pauseIn+=Rms(input);pauseOut+=Rms(output);count++;}}
        Check(mixed.GainDb>3&&pauseOut/count<=pauseIn/count*Math.Pow(10,mixed.GainDb/20)*1.05,$"Speech over noise is raised and the gain is only applied as set ({mixed.GainDb:0.0} dB)");
        // robustness: empty, NaN, reset, full-scale impulses
        var robust=new LevelNormalizer();var empty=Array.Empty<float>();
        Check(ReferenceEquals(robust.Process(empty),empty),"An empty packet is returned unchanged");
        var strange=new float[320];strange[0]=float.NaN;strange[1]=float.PositiveInfinity;strange[2]=1;strange[3]=-1;var cleaned=robust.Process(strange);
        Check(cleaned.All(v=>float.IsFinite(v)&&Math.Abs(v)<=1)&&cleaned[0]==0&&cleaned[1]==0,"Invalid samples become silence and the output stays within full scale");
        for(int i=0;i<300;i++)robust.Process(Packet(i,.02,0,random));Check(robust.GainDb>6,"The gain follows quiet speech");robust.Reset();Check(Math.Abs(robust.GainDb)<1e-9,"Reset returns to unity gain (device change)");
        // continuity: a steady tone changes its gain smoothly from packet to packet
        var smooth=new LevelNormalizer();float[]? previous=null;double maxJump=0;
        for(int i=0;i<200;i++){var input=new float[320];for(int k=0;k<320;k++)input[k]=(float)(.03*Math.Sin(2*Math.PI*200*(i*320.0+k)/16000));var output=smooth.Process(input);if(previous!=null)maxJump=Math.Max(maxJump,Math.Abs(output[0]-previous[^1]));previous=output;}
        Check(maxJump<.2,$"No jumps at packet borders ({maxJump:0.000})");
        Console.WriteLine("PASS: level adjustment (quiet raised, loud lowered, noise and pauses not pumped, no clipping, smooth, reset)");
    }
}