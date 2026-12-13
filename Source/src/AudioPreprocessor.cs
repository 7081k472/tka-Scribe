namespace TkaScribe;
// Two cascaded first-order high-pass sections, 60 Hz at 16 kHz. No gain,
// gating, lookahead or system setting changes. State is continuous across packets.
internal sealed class AudioPreprocessor
{
    readonly double a=Math.Exp(-2*Math.PI*60/16000);
    double x1,y1,x2,y2;
    public void Reset(){x1=y1=x2=y2=0;}
    public float[] Process(float[] source){
        var output=new float[source.Length];
        for(int i=0;i<source.Length;i++){
            double x=float.IsFinite(source[i])?source[i]:0;
            double first=a*(y1+x-x1);x1=x;y1=first;
            double second=a*(y2+first-x2);x2=first;y2=second;
            output[i]=(float)Math.Clamp(second,-1,1);
        }
        return output;
    }
}
