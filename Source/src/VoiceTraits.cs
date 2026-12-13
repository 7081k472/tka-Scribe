using NAudio.Dsp;
namespace TkaScribe;

// Audible characteristics of a person, measured from the speech samples and the transcript of the meetings in which the person was named:
// pitch (typical fundamental frequency and its range), timbre brightness (spectral centroid), speaking pace (words per minute) and spoken languages.
// These are rough estimates from a few seconds of speech, meant to help to tell people apart at a glance; they are not used for matching voices.
internal sealed class VoiceTraits
{
    public double PitchHz{get;set;}public double PitchLowHz{get;set;}public double PitchHighHz{get;set;}public double BrightnessHz{get;set;}
    // Seconds of speech behind the pitch and brightness values (old measurements count at most TraitLimit seconds when new ones are added).
    public double MeasuredSeconds{get;set;}
    public double Words{get;set;}public double Minutes{get;set;}
    public Dictionary<string,double> Languages{get;set;}=new();
    // 0.12.2: share of pauses inside speech (0–1) and clarity (harmonics-to-noise ratio in dB) with the seconds of speech behind them;
    // profiles from before 0.12.2 have 0 seconds until they are measured from their stored clips or a new meeting.
    public double PauseShare{get;set;}public double ClarityDb{get;set;}public double ExtraSeconds{get;set;}
    internal bool HasExtras=>ExtraSeconds>0;
    // Melody: how far the pitch moves, in semitones between the low and the high end of the range (10th to 90th percentile).
    internal double MelodySemitones=>PitchLowHz>0&&PitchHighHz>PitchLowHz?12*Math.Log2(PitchHighHz/PitchLowHz):0;
    internal bool HasVoice=>PitchHz>0;
    internal bool HasPace=>Minutes>=.5&&Words>=10;
    internal double WordsPerMinute=>HasPace?Words/Minutes:0;
    internal string? Language=>Languages.Count==0?null:Languages.OrderByDescending(p=>p.Value).First().Key;
    internal const double TraitLimit=120;

    internal static string PitchLabel(double hz)=>hz<125?"low":hz<185?"medium":"high";
    internal static string BrightnessLabel(double hz)=>hz<1500?"warm":hz<2200?"balanced":"bright";
    internal static string PaceLabel(double wpm)=>wpm<110?"slow":wpm<170?"average":"fast";
    internal static string MelodyLabel(double semitones)=>semitones<5?"calm":semitones<10?"moderate":"lively";
    internal static string PauseLabel(double share)=>share<.12?"few pauses":share<.28?"some pauses":"many pauses";
    internal static string ClarityLabel(double db)=>db<7?"breathy or rough":db<13?"normal":"clear";
    // The six traits on fixed scales (0 = left end, 1 = right end) with the usual range as a band; the same scale for everybody, so a new
    // person never moves the others. Start values, to be checked against real profiles.
    internal sealed record Scale(string Name,string Low,string High,double Min,double Max,double BandLow,double BandHigh,bool Logarithmic=false){
        internal double Position(double value)=>Math.Clamp(Logarithmic?Math.Log(value/Min)/Math.Log(Max/Min):(value-Min)/(Max-Min),0,1);
    }
    internal static readonly Scale[] Scales=[
        new("Pitch","low","high",75,300,125,185,true),new("Melody","calm","lively",0,18,5,10),new("Timbre","warm","bright",800,3500,1500,2200),
        new("Pace","slow","fast",60,240,110,170),new("Pauses","few","many",0,.5,.12,.28),new("Clarity","breathy","clear",0,20,7,13)];
    // The values of the six scales, null where nothing has been measured yet.
    internal double?[] Values()=>[HasVoice?PitchHz:null,HasVoice&&MelodySemitones>0?MelodySemitones:null,HasVoice?BrightnessHz:null,HasPace?WordsPerMinute:null,HasExtras?PauseShare:null,HasExtras?ClarityDb:null];
    internal string?[] Texts()=>[HasVoice?$"{PitchHz:0} Hz · {PitchLabel(PitchHz)} · {PitchLowHz:0}–{PitchHighHz:0}":null,HasVoice&&MelodySemitones>0?$"{MelodySemitones:0.0} semitones · {MelodyLabel(MelodySemitones)}":null,
        HasVoice?$"{BrightnessHz:0} Hz · {BrightnessLabel(BrightnessHz)}":null,HasPace?$"{WordsPerMinute:0} words/min · {PaceLabel(WordsPerMinute)}":null,
        HasExtras?$"{PauseShare:P0} of the speech time · {PauseLabel(PauseShare)}":null,HasExtras?$"{ClarityDb:0.0} dB · {ClarityLabel(ClarityDb)}":null];
    // A few words for the row: pitch, melody and timbre (for example "low · calm · warm").
    internal string Description()=>!HasVoice?"":string.Join(" · ",new[]{PitchLabel(PitchHz),MelodySemitones>0?MelodyLabel(MelodySemitones):null,BrightnessLabel(BrightnessHz)}.Where(x=>x!=null));

    // Pitch and brightness of voiced speech in the clips: 40 ms frames every 20 ms; a frame is voiced when it is loud enough and its autocorrelation
    // has a clear peak between 70 and 400 Hz (the smallest lag that is nearly as good as the best one, so a doubled period is not taken for the pitch).
    // PauseShare and ClarityDb are -1 when they were not measured. Pauses: stretches of 0.2 s or more that are much quieter than the speech
    // around them, between the first and the last spoken frame of a clip. Clarity: harmonics-to-noise ratio from the autocorrelation at the pitch.
    internal sealed record Measurement(double PitchHz,double LowHz,double HighHz,double BrightnessHz,double Seconds,double PauseShare=-1,double ClarityDb=-1);
    internal static Measurement? Measure(IEnumerable<float[]> clips){
        const int Rate=16000,Frame=640,Hop=320,MinLag=Rate/400,MaxLag=Rate/70,Fft=512;
        var pitches=new List<double>();double centroidSum=0;int centroidFrames=0;double seconds=0,hnrSum=0;int hnrFrames=0,pauseFrames=0,spanFrames=0;var hann=new double[Fft];for(int i=0;i<Fft;i++)hann[i]=.5-.5*Math.Cos(2*Math.PI*i/(Fft-1));
        foreach(var clip in clips){
            seconds+=clip.Length/(double)Rate;var lags=new double[MaxLag+1];
            var levels=new List<double>();for(int s=0;s+Frame<=clip.Length;s+=Hop){double e=0;for(int i=0;i<Frame;i++)e+=clip[s+i]*clip[s+i];levels.Add(Math.Sqrt(e/Frame));}
            if(levels.Count>0){
                var sorted=levels.OrderBy(x=>x).ToArray();double quiet=Math.Max(.006,.15*sorted[(int)(.9*(sorted.Length-1))]);
                int first=levels.FindIndex(x=>x>=quiet),last=levels.FindLastIndex(x=>x>=quiet);
                if(first>=0&&last>first){spanFrames+=last-first+1;int run=0;for(int f=first;f<=last+1;f++){if(f<=last&&levels[f]<quiet)run++;else{if(run>=10)pauseFrames+=run;run=0;}}}
            }
            for(int s=0;s+Frame<=clip.Length;s+=Hop){
                double energy=0;for(int i=0;i<Frame;i++)energy+=clip[s+i]*clip[s+i];if(Math.Sqrt(energy/Frame)<.01)continue;
                double best=0;for(int lag=MinLag;lag<=MaxLag;lag++){double sum=0;for(int i=0;i+lag<Frame;i++)sum+=clip[s+i]*clip[s+i+lag];lags[lag]=sum/energy;if(lags[lag]>best)best=lags[lag];}
                if(best<.35)continue;int pick=0;for(int lag=MinLag;lag<=MaxLag;lag++)if(lags[lag]>=.9*best&&lags[lag]>=lags[Math.Max(MinLag,lag-1)]&&lags[lag]>=lags[Math.Min(MaxLag,lag+1)]){pick=lag;break;}
                if(pick==0)continue;pitches.Add((double)Rate/pick);
                double r=Math.Clamp(lags[pick]*Frame/(double)(Frame-pick),.01,.995);hnrSum+=10*Math.Log10(r/(1-r));hnrFrames++;
                var bins=new Complex[Fft];for(int i=0;i<Fft;i++)bins[i].X=(float)(clip[s+i]*hann[i]);FastFourierTransform.FFT(true,9,bins);
                double weighted=0,total=0;for(int k=3;k<=160;k++){double magnitude=Math.Sqrt(bins[k].X*bins[k].X+bins[k].Y*bins[k].Y);weighted+=k*(double)Rate/Fft*magnitude;total+=magnitude;}
                if(total>0){centroidSum+=weighted/total;centroidFrames++;}
            }
        }
        if(pitches.Count<8||centroidFrames==0)return null;pitches.Sort();
        double At(double q)=>pitches[(int)Math.Clamp(Math.Round(q*(pitches.Count-1)),0,pitches.Count-1)];
        return new Measurement(Math.Round(At(.5),1),Math.Round(At(.1),1),Math.Round(At(.9),1),Math.Round(centroidSum/centroidFrames,0),seconds,
            spanFrames>=50?Math.Round(pauseFrames/(double)spanFrames,3):-1,hnrFrames>=8?Math.Round(hnrSum/hnrFrames,1):-1);
    }
    // Running average that never freezes (like the voice print): earlier values count at most as much as TraitLimit seconds.
    internal void Add(Measurement m){
        double old=Math.Min(MeasuredSeconds,TraitLimit),total=old+m.Seconds;
        if(old<=0||PitchHz<=0){PitchHz=m.PitchHz;PitchLowHz=m.LowHz;PitchHighHz=m.HighHz;BrightnessHz=m.BrightnessHz;}
        else{PitchHz=Math.Round((PitchHz*old+m.PitchHz*m.Seconds)/total,1);PitchLowHz=Math.Round((PitchLowHz*old+m.LowHz*m.Seconds)/total,1);PitchHighHz=Math.Round((PitchHighHz*old+m.HighHz*m.Seconds)/total,1);BrightnessHz=Math.Round((BrightnessHz*old+m.BrightnessHz*m.Seconds)/total,0);}
        MeasuredSeconds+=m.Seconds;AddExtras(m);
    }
    // Pauses and clarity alone (also for profiles from before 0.12.2, measured from their stored clips).
    internal void AddExtras(Measurement m){
        if(m.PauseShare<0||m.ClarityDb<0)return;double old=Math.Min(ExtraSeconds,TraitLimit),total=old+m.Seconds;
        if(old<=0){PauseShare=m.PauseShare;ClarityDb=m.ClarityDb;}else{PauseShare=Math.Round((PauseShare*old+m.PauseShare*m.Seconds)/total,3);ClarityDb=Math.Round((ClarityDb*old+m.ClarityDb*m.Seconds)/total,1);}
        ExtraSeconds+=m.Seconds;
    }
    // Pace and language from the transcript of one meeting; the totals are scaled down above one hour so recent meetings keep their weight.
    internal void AddSpeech(double words,double minutes,string? language){
        if(minutes<=0||words<=0)return;Words+=words;Minutes+=minutes;
        if(!string.IsNullOrEmpty(language))Languages[language]=Languages.GetValueOrDefault(language)+words;
        if(Minutes>60){double scale=60/Minutes;Words*=scale;Minutes=60;foreach(var key in Languages.Keys.ToArray())Languages[key]*=scale;}
    }
}
