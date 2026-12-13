using System.Threading.Channels;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace TkaScribe;

// Speaker recognition for the "Computer audio" channel. Each finished transcript segment is cut out of the audio, turned into a
// voice print (WeSpeaker ResNet34, 256 numbers) and assigned to a speaker by cosine similarity. During the meeting the assignment is
// incremental (a speaker is created when no known voice is close enough); after Stop all voice prints are clustered once more with
// the knowledge of the whole meeting. Everything runs locally on the CPU in a low-priority worker.

// Kaldi-compatible 80-bin log mel filter bank (25 ms window, 10 ms shift, Povey window, pre-emphasis 0.97, 20 Hz–8 kHz), the input
// of the WeSpeaker models. Samples are scaled to the 16-bit range like the training pipeline.
internal static class Fbank
{
    const int Rate=16000,FrameLength=400,FrameShift=160,FftSize=512,Bins=80;
    static readonly double[] Window=new double[FrameLength];
    static readonly double[][] Mel=new double[Bins][];
    static Fbank(){
        for(int i=0;i<FrameLength;i++)Window[i]=Math.Pow(.5-.5*Math.Cos(2*Math.PI*i/(FrameLength-1)),.85);
        static double Scale(double f)=>1127*Math.Log(1+f/700);
        double low=Scale(20),high=Scale(Rate/2.0),delta=(high-low)/(Bins+1),width=(double)Rate/FftSize;
        for(int b=0;b<Bins;b++){
            var weights=new double[FftSize/2+1];double left=low+b*delta,center=low+(b+1)*delta,right=low+(b+2)*delta;
            for(int i=0;i<FftSize/2;i++){double mel=Scale(width*i);if(mel>left&&mel<right)weights[i]=mel<=center?(mel-left)/(center-left):(right-mel)/(right-center);}
            Mel[b]=weights;
        }
    }
    internal static float[,] Compute(ReadOnlySpan<float> samples){
        int frames=samples.Length<FrameLength?0:1+(samples.Length-FrameLength)/FrameShift;var result=new float[frames,Bins];
        var re=new double[FftSize];var im=new double[FftSize];var frame=new double[FrameLength];
        for(int f=0;f<frames;f++){
            int start=f*FrameShift;double mean=0;
            for(int i=0;i<FrameLength;i++){frame[i]=samples[start+i]*32768.0;mean+=frame[i];}
            mean/=FrameLength;for(int i=0;i<FrameLength;i++)frame[i]-=mean;
            for(int i=FrameLength-1;i>0;i--)frame[i]-=.97*frame[i-1];frame[0]-=.97*frame[0];
            Array.Clear(re);Array.Clear(im);for(int i=0;i<FrameLength;i++)re[i]=frame[i]*Window[i];
            Fft(re,im);
            for(int b=0;b<Bins;b++){double sum=0;var w=Mel[b];for(int i=0;i<=FftSize/2;i++)if(w[i]!=0)sum+=w[i]*(re[i]*re[i]+im[i]*im[i]);result[f,b]=(float)Math.Log(Math.Max(sum,1.1920929e-7));}
        }
        return result;
    }
    // In-place iterative radix-2 FFT.
    static void Fft(double[] re,double[] im){
        int n=re.Length;
        for(int i=1,j=0;i<n;i++){int bit=n>>1;for(;(j&bit)!=0;bit>>=1)j^=bit;j^=bit;if(i<j){(re[i],re[j])=(re[j],re[i]);(im[i],im[j])=(im[j],im[i]);}}
        for(int length=2;length<=n;length<<=1){
            double angle=-2*Math.PI/length,wr=Math.Cos(angle),wi=Math.Sin(angle);
            for(int i=0;i<n;i+=length){double cr=1,ci=0;for(int k=0;k<length/2;k++){int a=i+k,b=i+k+length/2;double tr=re[b]*cr-im[b]*ci,ti=re[b]*ci+im[b]*cr;re[b]=re[a]-tr;im[b]=im[a]-ti;re[a]+=tr;im[a]+=ti;double next=cr*wr-ci*wi;ci=cr*wi+ci*wr;cr=next;}}
        }
    }
}

internal sealed class SpeakerEmbedder : IDisposable
{
    internal const string ModelFile="wespeaker_en_voxceleb_resnet34_LM.onnx";
    // Segments shorter than this carry too little voice to be trusted; longer ones are cut at the maximum.
    internal const double MinSeconds=1.0,MaxSeconds=20;
    internal static string ModelPath=>Path.Combine(ModelStore.Folder,ModelFile);
    internal static bool Available=>File.Exists(ModelPath);
    readonly InferenceSession session;readonly string input;
    internal SpeakerEmbedder(int threads=1){ // the tracker passes 2 threads on machines with many cores: the worker runs at low priority anyway
        var options=new SessionOptions{IntraOpNumThreads=Math.Max(1,threads),InterOpNumThreads=1,GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL,LogSeverityLevel=OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR};
        session=new InferenceSession(ModelPath,options);input=session.InputMetadata.Keys.First();
    }
    // Returns the length-normalised voice print, or null when the audio is too short.
    internal float[]? Embed(ReadOnlySpan<float> samples){
        if(samples.Length<MinSeconds*16000*.9)return null;if(samples.Length>MaxSeconds*16000)samples=samples[..(int)(MaxSeconds*16000)];
        var features=Fbank.Compute(samples);int frames=features.GetLength(0);if(frames<20)return null;
        var tensor=new DenseTensor<float>([1,frames,80]);
        for(int b=0;b<80;b++){double mean=0;for(int f=0;f<frames;f++)mean+=features[f,b];mean/=frames;for(int f=0;f<frames;f++)tensor[0,f,b]=(float)(features[f,b]-mean);}
        using var results=session.Run([NamedOnnxValue.CreateFromTensor(input,tensor)]);
        var embedding=results.First().AsEnumerable<float>().ToArray();return Normalize(embedding);
    }
    internal static float[] Normalize(float[] v){double sum=0;foreach(float x in v)sum+=x*x;double norm=Math.Sqrt(sum);if(norm<1e-9)return v;var result=new float[v.Length];for(int i=0;i<v.Length;i++)result[i]=(float)(v[i]/norm);return result;}
    internal static double Cosine(float[] a,float[] b){double sum=0;for(int i=0;i<a.Length;i++)sum+=a[i]*b[i];return sum;}
    public void Dispose()=>session.Dispose();
}

// Incremental clustering of voice prints by cosine similarity to the centroids of the speakers found so far.
internal sealed class SpeakerClusterer(double threshold=SpeakerClusterer.Threshold,int maxSpeakers=SpeakerClusterer.MaxSpeakers)
{
    // Same voice: cosine similarity of about 0.5 to 0.9 with this model; different voices lie mostly below 0.35.
    internal const double Threshold=.5,MergeThreshold=.62;internal const int MaxSpeakers=8;
    readonly List<double[]> sums=new();readonly List<float[]> centroids=new();
    internal int Count=>centroids.Count;
    internal int Assign(float[] embedding,double seconds){
        int best=-1;double bestSimilarity=double.MinValue;
        for(int i=0;i<centroids.Count;i++){double s=SpeakerEmbedder.Cosine(centroids[i],embedding);if(s>bestSimilarity){bestSimilarity=s;best=i;}}
        if(best<0||bestSimilarity<threshold&&centroids.Count<maxSpeakers){sums.Add(new double[embedding.Length]);centroids.Add(embedding);best=centroids.Count-1;}
        var sum=sums[best];for(int k=0;k<embedding.Length;k++)sum[k]+=embedding[k]*seconds;
        centroids[best]=SpeakerEmbedder.Normalize(sum.Select(x=>(float)x).ToArray());
        return best;
    }
    // Final pass over all voice prints of a meeting (in time order): start from the incremental result, re-assign every print to the
    // nearest centroid, recompute the centroids, and merge speakers whose centroids are almost identical. Speakers are numbered by first appearance.
    internal static int[] Refine(IReadOnlyList<(float[] Embedding,double Seconds)> items,double threshold=Threshold,double merge=MergeThreshold,int maxSpeakers=MaxSpeakers){
        if(items.Count==0)return [];
        var online=new SpeakerClusterer(threshold,maxSpeakers);int[] labels=items.Select(i=>online.Assign(i.Embedding,i.Seconds)).ToArray();
        for(int round=0;round<4;round++){
            int count=labels.Max()+1;var sums=new double[count][];var weights=new double[count];
            for(int c=0;c<count;c++)sums[c]=new double[items[0].Embedding.Length];
            for(int i=0;i<items.Count;i++){for(int k=0;k<sums[labels[i]].Length;k++)sums[labels[i]][k]+=items[i].Embedding[k]*items[i].Seconds;weights[labels[i]]+=items[i].Seconds;}
            var centroids=sums.Select(s=>SpeakerEmbedder.Normalize(s.Select(x=>(float)x).ToArray())).ToArray();
            // merge the closest pair of speakers while they are almost the same voice
            bool merged;do{
                merged=false;double top=merge;int a=-1,b=-1;
                for(int i=0;i<count;i++)for(int j=i+1;j<count;j++){if(weights[i]==0||weights[j]==0)continue;double s=SpeakerEmbedder.Cosine(centroids[i],centroids[j]);if(s>=top){top=s;a=i;b=j;}}
                if(a>=0){for(int i=0;i<labels.Length;i++)if(labels[i]==b)labels[i]=a;for(int k=0;k<sums[a].Length;k++)sums[a][k]+=sums[b][k];weights[a]+=weights[b];weights[b]=0;Array.Clear(sums[b]);centroids[a]=SpeakerEmbedder.Normalize(sums[a].Select(x=>(float)x).ToArray());merged=true;}
            }while(merged);
            bool changed=false;
            for(int i=0;i<items.Count;i++){int best=labels[i];double bestSimilarity=double.MinValue;for(int c=0;c<count;c++){if(weights[c]==0)continue;double s=SpeakerEmbedder.Cosine(centroids[c],items[i].Embedding);if(s>bestSimilarity){bestSimilarity=s;best=c;}}if(best!=labels[i]){labels[i]=best;changed=true;}}
            if(!changed)break;
        }
        var order=new Dictionary<int,int>();foreach(int label in labels)if(!order.ContainsKey(label))order[label]=order.Count;
        return labels.Select(l=>order[l]).ToArray();
    }
}

// Follows a running meeting: keeps the latest three minutes of both audio channels (microphone 0, computer audio 1), labels every
// finished segment and finally refines all labels. The voices of both channels are clustered together, so the same person gets the same
// speaker on either channel. Results are reported through Labeled (session, stream, segment, 0-based speaker).
internal sealed class SpeakerTracker : IDisposable
{
    const long RingSamples=180L*16000;
    sealed record Entry(Guid Session,int Stream,long Segment,double StartMs,double EndMs,float[]? Embedding,double Seconds,int Speaker);
    readonly SpeakerEmbedder embedder=new(Math.Clamp(Environment.ProcessorCount/8,1,2));readonly SpeakerClusterer live=new();
    readonly object gate=new();readonly Dictionary<Guid,long> origins=new();readonly Dictionary<(Guid,int),SortedList<long,float[]>> audio=new();
    readonly Channel<(TranscriptEvent E,Action<TranscriptEvent>? Emit)> queue=Channel.CreateUnbounded<(TranscriptEvent E,Action<TranscriptEvent>? Emit)>();readonly HashSet<(Guid,int,long)> seen=new();
    readonly List<Entry> entries=new();readonly Task worker;readonly int[] lastSpeaker=[-1,-1];readonly double[] lastEnd=[double.MinValue,double.MinValue];int dropped;
    internal event Action<Guid,int,long,int>? Labeled;
    internal int SpeakerCount{get{lock(gate)return entries.Count==0?0:entries.Max(e=>e.Speaker)+1;}}
    internal int Dropped=>dropped;
    // Average voice print and amount of speech of every speaker on every channel (0 microphone, 1 computer audio) so far; one voice can sound different per channel, so they are kept apart.
    // Speech samples: the clearest clips of every speaker are kept (three per speaker while the meeting runs); Snippets gives the best of the speaker as numbered now.
    readonly List<(Guid Session,int Stream,long Segment,int Speaker,float[] Clip,double Score)> clips=new();
    void Offer(Guid session,int stream,long segment,int speaker,ReadOnlySpan<float> audio){
        if(VoiceSnippet.Choose(audio) is not {} chosen)return;
        lock(gate){clips.Add((session,stream,segment,speaker,chosen.Clip,chosen.Score));foreach(var extra in clips.Where(c=>c.Speaker==speaker).OrderByDescending(c=>c.Score).Skip(3).ToArray())clips.Remove(extra);}
    }
    // The best clips (at most max, clearest first) of the speaker as numbered now.
    internal IReadOnlyList<float[]> Snippets(int speaker,int max=3){
        lock(gate){
            var current=new Dictionary<(Guid,int,long),int>();foreach(var e in entries)current[(e.Session,e.Stream,e.Segment)]=e.Speaker;
            return clips.Where(c=>current.TryGetValue((c.Session,c.Stream,c.Segment),out int s)&&s==speaker).OrderByDescending(c=>c.Score).Take(max).Select(c=>c.Clip).ToList();
        }
    }
    internal IReadOnlyDictionary<int,IReadOnlyList<float[]>> Clips(){
        var result=new Dictionary<int,IReadOnlyList<float[]>>();int count;lock(gate)count=entries.Count==0?0:entries.Max(e=>e.Speaker)+1;
        for(int speaker=0;speaker<count;speaker++){var list=Snippets(speaker);if(list.Count>0)result[speaker]=list;}return result;
    }
    internal IReadOnlyList<(int Speaker,int Stream,float[] Voice,double Seconds)> Voices(){
        lock(gate){
            var result=new List<(int,int,float[],double)>();
            foreach(var group in entries.Where(e=>e.Embedding!=null).GroupBy(e=>(e.Speaker,e.Stream))){
                var sum=new float[256];double seconds=0;foreach(var e in group){double w=Math.Min(e.Seconds,SpeakerEmbedder.MaxSeconds);for(int i=0;i<sum.Length;i++)sum[i]+=e.Embedding![i]*(float)w;seconds+=w;}
                result.Add((group.Key.Speaker,group.Key.Stream,SpeakerEmbedder.Normalize(sum),seconds));
            }
            return result;
        }
    }
    // The worker runs on a thread of its own at low priority, so it never takes the processor from recognition or the window.
    internal SpeakerTracker(){worker=Task.Factory.StartNew(Run,TaskCreationOptions.LongRunning);}
    internal void Register(Guid session,long originNs){lock(gate){origins[session]=originNs;audio.TryAdd((session,0),new());audio.TryAdd((session,1),new());}}
    // Stores audio frames of both channels in the ring buffers.
    internal void Feed(Guid session,Frame frame){
        if(frame.Stream is not (0 or 1)||frame.Samples.Length==0)return;
        lock(gate){
            if(!origins.TryGetValue(session,out long origin))return;long position=(long)((frame.StartNs-origin)/1e9*16000);if(position<0)return;
            var chunks=audio[(session,frame.Stream)];chunks[position]=frame.Samples;long newest=position+frame.Samples.Length;
            while(chunks.Count>0&&chunks.Keys[0]<newest-RingSamples)chunks.RemoveAt(0);
        }
    }
    // Queues a finished segment of either channel for labelling.
    internal void Submit(TranscriptEvent e){
        if(e.kind!="final"||e.streamId is not (0 or 1)||string.IsNullOrWhiteSpace(e.text))return;
        lock(gate)if(!seen.Add((e.sessionId,e.streamId,e.segmentId)))return;
        queue.Writer.TryWrite((e,null));
    }
    // A finished paragraph with word times may contain several speakers. It is taken over here (true): the worker looks for speaker changes,
    // cuts the paragraph into one block per speaker and passes the blocks to emit; nothing is emitted before. Shorter paragraphs and
    // those without word times are not taken over (false): the caller handles them as before.
    internal const double MinSplitMs=6000;
    internal bool TrySplit(TranscriptEvent e,Action<TranscriptEvent> emit){
        if(e.kind!="final"||e.streamId is not (0 or 1)||e.words is not {Length:>=6}||e.endMs-e.startMs<MinSplitMs||string.IsNullOrWhiteSpace(e.text))return false;
        lock(gate)if(!seen.Add((e.sessionId,e.streamId,e.segmentId)))return false;
        if(queue.Writer.TryWrite((e,emit)))return true;
        return false;
    }
    float[]? Cut(Guid session,int stream,double startMs,double endMs){
        lock(gate){
            if(!audio.TryGetValue((session,stream),out var chunks)||chunks.Count==0)return null;
            long from=(long)(startMs*16),to=(long)(endMs*16);if(to<=from)return null;if(from<chunks.Keys[0]-16000)return null; // older than the ring buffer
            var result=new float[to-from];bool any=false;
            foreach(var (start,samples) in chunks){long end=start+samples.Length;if(end<=from)continue;if(start>=to)break;long a=Math.Max(start,from),b=Math.Min(end,to);Array.Copy(samples,a-start,result,a-from,b-a);any=true;}
            return any?result:null;
        }
    }
    void Run(){
        try{Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;}catch{}
        while(queue.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
            while(queue.Reader.TryRead(out var job)){
                var (e,emit)=job;bool delivered=emit==null;
                try{if(emit==null)Label(e);else delivered=Split(e,emit);}
                catch(Exception fault){Faults.Note("speaker recognition",fault);Interlocked.Increment(ref dropped);}
                finally{if(!delivered)try{emit!(e);}catch(Exception fault){Faults.Note("speaker label",fault);}}
            }
    }
    // One voice print for the whole segment (as before).
    void Label(TranscriptEvent e){
        var samples=Cut(e.sessionId,e.streamId,e.startMs,e.endMs);double seconds=(e.endMs-e.startMs)/1000;float[]? embedding=samples==null?null:embedder.Embed(samples);int speaker;
        if(embedding!=null){speaker=live.Assign(embedding,Math.Min(seconds,SpeakerEmbedder.MaxSeconds));lastSpeaker[e.streamId]=speaker;lastEnd[e.streamId]=e.endMs;}
        // A very short remark ("yes", "right") gets the voice of the previous segment when it follows closely.
        else if(lastSpeaker[e.streamId]>=0&&e.startMs-lastEnd[e.streamId]<5000){speaker=lastSpeaker[e.streamId];lastEnd[e.streamId]=e.endMs;}
        else{Interlocked.Increment(ref dropped);return;}
        if(samples!=null&&embedding!=null)Offer(e.sessionId,e.streamId,e.segmentId,speaker,samples);
        Record(e.sessionId,e.streamId,e.segmentId,e.startMs,e.endMs,embedding,seconds,speaker);
    }
    void Record(Guid session,int stream,long segment,double startMs,double endMs,float[]? embedding,double seconds,int speaker){
        lock(gate)entries.Add(new(session,stream,segment,startMs,endMs,embedding,seconds,speaker));
        Labeled?.Invoke(session,stream,segment,speaker);
    }
    // One voice print per 1.5 s of speech (windows next to each other, silence skipped), about as much work as one print of the whole paragraph;
    // the paragraph is not examined twice. A speaker change needs about three seconds on each side to be found; paragraphs shorter than six seconds
    // are never split.
    const int WindowSamples=24000,HopSamples=24000;
    long nextSplitId=2_000_000_000;
    // Returns true when the blocks were emitted.
    bool Split(TranscriptEvent e,Action<TranscriptEvent> emit){
        var words=e.words!;var audio=Cut(e.sessionId,e.streamId,e.startMs,e.endMs);
        if(audio==null||audio.Length<WindowSamples){Label(e);return false;}
        // Pauses are skipped: a window of silence has no voice and would look like a speaker change.
        int last=audio.Length-WindowSamples;var windows=new List<float[]>();var centers=new List<double>();var levels=new List<(int Start,double Rms)>();
        for(int s=0;s<=last;s+=HopSamples){double sum=0;for(int i=s;i<s+WindowSamples;i+=4)sum+=audio[i]*audio[i];levels.Add((s,Math.Sqrt(sum/(WindowSamples/4))));}
        double loud=levels.Select(l=>l.Rms).OrderBy(x=>x).ElementAt(levels.Count*3/4),floor=Math.Max(.002,.2*loud);
        foreach(var (s,rms) in levels){if(rms<floor)continue;var v=embedder.Embed(audio.AsSpan(s,WindowSamples));if(v==null)continue;windows.Add(v);centers.Add((s+WindowSamples/2)/16.0);}
        if(windows.Count==0){Label(e);return false;}
        var labels=SpeakerSplit.LocalLabels(windows);        var blocks=labels==null?null:SpeakerSplit.Blocks(words,e.startMs,centers,labels);
        if(Environment.GetEnvironmentVariable("TKA_SPLIT_DEBUG")=="1")Console.Error.WriteLine($"split windows={windows.Count} labels={(labels==null?"null":string.Join("",labels))} blocks={blocks?.Count}");
        double seconds=(e.endMs-e.startMs)/1000;
        if(blocks==null||blocks.Count<2){
            var mean=SpeakerSplit.Mean(windows);int speaker=live.Assign(mean,Math.Min(seconds,SpeakerEmbedder.MaxSeconds));lastSpeaker[e.streamId]=speaker;lastEnd[e.streamId]=e.endMs;
            Offer(e.sessionId,e.streamId,e.segmentId,speaker,audio);Record(e.sessionId,e.streamId,e.segmentId,e.startMs,e.endMs,mean,seconds,speaker);return false;
        }
        // one speaker per local cluster of voices
        var centroidOf=new Dictionary<int,float[]>();var speakerOf=new Dictionary<int,int>();
        foreach(var group in labels!.Select((l,i)=>(l,i)).GroupBy(p=>p.l))centroidOf[group.Key]=SpeakerSplit.Mean(group.Select(p=>windows[p.i]).ToList());
        // everything is worked out before anything is reported, so a failure leaves the paragraph whole
        var plan=new List<(TranscriptEvent Part,float[] Centroid,int Speaker)>();bool first=true;
        foreach(var block in blocks){
            if(!speakerOf.TryGetValue(block.Label,out int speaker))speakerOf[block.Label]=speaker=live.Assign(centroidOf[block.Label],Math.Min((block.Words[^1].endMs-block.Words[0].startMs)/1000,SpeakerEmbedder.MaxSeconds));
            long id=first?e.segmentId:Interlocked.Increment(ref nextSplitId);
            plan.Add((e with{segmentId=id,revision=first?e.revision+1:1,startMs=block.Words[0].startMs,endMs=block.Words[^1].endMs,text=string.Join(" ",block.Words.Select(w=>w.text)),words=block.Words},centroidOf[block.Label],speaker));first=false;
        }
        foreach(var (part,centroid,speaker) in plan){
            if(part.segmentId!=e.segmentId)lock(gate)seen.Add((e.sessionId,e.streamId,part.segmentId));
            int a0=(int)Math.Clamp((part.startMs-e.startMs)*16,0,audio.Length),a1=(int)Math.Clamp((part.endMs-e.startMs)*16,a0,audio.Length);if(a1>a0)Offer(e.sessionId,e.streamId,part.segmentId,speaker,audio.AsSpan(a0,a1-a0));
            Record(e.sessionId,e.streamId,part.segmentId,part.startMs,part.endMs,centroid,(part.endMs-part.startMs)/1000,speaker);
            lastSpeaker[e.streamId]=speaker;lastEnd[e.streamId]=part.endMs;emit(part);
        }
        return true;
    }    // Waits for the queue, clusters all voice prints once more and returns the labels that changed.
    internal async Task<IReadOnlyList<(Guid Session,int Stream,long Segment,int Speaker)>> RefineAsync(){
        queue.Writer.TryComplete();await worker;
        lock(gate){
            var ordered=entries.OrderBy(e=>e.StartMs).ToList();var withVoice=ordered.Where(e=>e.Embedding!=null).ToList();
            if(withVoice.Count==0)return [];
            var labels=SpeakerClusterer.Refine(withVoice.Select(e=>(e.Embedding!,Math.Min(e.Seconds,SpeakerEmbedder.MaxSeconds))).ToArray());
            var result=new List<(Guid,int,long,int)>();var updated=new List<Entry>();int[] previous=[labels[0],labels[0]];int index=0;
            foreach(var entry in ordered){
                int speaker;if(entry.Embedding!=null)previous[entry.Stream]=speaker=labels[index++];else speaker=previous[entry.Stream]; // short remarks follow the previous voice of their channel
                if(speaker!=entry.Speaker)result.Add((entry.Session,entry.Stream,entry.Segment,speaker));updated.Add(entry with{Speaker=speaker});
            }
            entries.Clear();entries.AddRange(updated);return result;
        }
    }
    public void Dispose(){queue.Writer.TryComplete();try{worker.Wait(TimeSpan.FromSeconds(5));}catch(Exception fault){Faults.Note("closing speaker recognition",fault);}embedder.Dispose();}
}

// Names typed in for the speakers during a meeting (index = 0-based speaker). The final clustering can renumber the speakers; a name
// follows the voice: every new speaker takes the name of the old speaker whose segments it mostly consists of.
internal static class SpeakerNames
{
    // A name that is only a suggestion from a stored voice profile is not used until it is confirmed (2026-11-29): the label stays "Speaker n".
    internal static string Label(int speaker,IReadOnlyDictionary<int,string> names,ISet<int>? suggested=null)=>suggested?.Contains(speaker)!=true&&names.TryGetValue(speaker,out var name)&&!string.IsNullOrWhiteSpace(name)?name.Trim():$"Speaker {speaker+1}";
    internal static Dictionary<int,string> Remap(IEnumerable<(int Old,int New)> segments,IReadOnlyDictionary<int,string> names){
        var counts=new Dictionary<(int,int),int>();foreach(var pair in segments)counts[pair]=counts.GetValueOrDefault(pair)+1;
        var result=new Dictionary<int,string>();
        foreach(var group in counts.GroupBy(p=>p.Key.Item2)){
            var best=group.Where(p=>names.TryGetValue(p.Key.Item1,out var n)&&!string.IsNullOrWhiteSpace(n)).OrderByDescending(p=>p.Value).FirstOrDefault();
            if(best.Value>0)result[group.Key]=names[best.Key.Item1].Trim();
        }
        return result;
    }
}

// Finds speaker changes inside one paragraph from the voice prints of overlapping windows, and cuts the words into one block per speaker.
// It prefers not to split: a change is accepted only when the voices are clearly different and each lasts at least two windows.
internal static class SpeakerSplit
{
    internal const double WindowMs=1500,HopMs=1500;
    internal sealed record Block(int Label,WordTime[] Words);
    internal static float[] Mean(IReadOnlyList<float[]> v){var sum=new float[v[0].Length];foreach(var x in v)for(int i=0;i<sum.Length;i++)sum[i]+=x[i];return SpeakerEmbedder.Normalize(sum);}
    // Speaker changes: at every position the average voice of the two windows before is compared with that of the two windows after; a clear dip
    // (cosine below SplitSimilarity, and the lowest of its neighbourhood) is a change. Regions that sound alike (A ... B ... A) get the same label.
    // Returns the local speaker label of every window, or null when the paragraph is one voice.
    internal const double SplitSimilarity=.5,SameVoice=.6;const int MinSide=2;
    internal static int[]? LocalLabels(IReadOnlyList<float[]> windows){
        bool debug=Environment.GetEnvironmentVariable("TKA_SPLIT_DEBUG")=="1";
        int n=windows.Count;if(n<2*MinSide)return null;int d=windows[0].Length;
        var prefix=new double[n+1][];prefix[0]=new double[d];for(int i=0;i<n;i++){prefix[i+1]=new double[d];for(int k=0;k<d;k++)prefix[i+1][k]=prefix[i][k]+windows[i][k];}
        float[] Average(int from,int to){var v=new float[d];for(int k=0;k<d;k++)v[k]=(float)(prefix[to][k]-prefix[from][k]);return SpeakerEmbedder.Normalize(v);}
        // similarity of the two windows before and the two windows after every position; a clear dip is a speaker change
        var score=new double[n+1];Array.Fill(score,1.0);
        for(int k=MinSide;k<=n-MinSide;k++)score[k]=SpeakerEmbedder.Cosine(Average(k-MinSide,k),Average(k,k+MinSide));
        var candidates=Enumerable.Range(MinSide,Math.Max(0,n-2*MinSide+1)).Where(k=>score[k]<SplitSimilarity&&Enumerable.Range(Math.Max(MinSide,k-2),5).All(j=>j>n-MinSide||score[j]>=score[k])).OrderBy(k=>score[k]).ToList();
        if(debug)Console.Error.WriteLine("  scores "+string.Join(" ",Enumerable.Range(MinSide,Math.Max(0,n-2*MinSide+1)).Select(k=>score[k].ToString("0.0")))+"  cuts at "+string.Join(",",candidates));
        var cuts=new List<int>();foreach(int k in candidates)if(cuts.All(c=>Math.Abs(c-k)>=MinSide))cuts.Add(k);
        if(cuts.Count==0)return null;cuts.Sort();        // regions between the cuts; a region that sounds like an earlier one gets its label
        var bounds=new List<int>{0};bounds.AddRange(cuts);bounds.Add(n);var centroids=new List<float[]>();var labels=new int[n];
        for(int r=0;r+1<bounds.Count;r++){
            var region=Average(bounds[r],bounds[r+1]);int label=-1;double top=SameVoice;
            for(int c=0;c<centroids.Count;c++){double s=SpeakerEmbedder.Cosine(centroids[c],region);if(s>=top){top=s;label=c;}}
            if(label<0){label=centroids.Count;centroids.Add(region);}
            for(int i=bounds[r];i<bounds[r+1];i++)labels[i]=label;
        }
        return centroids.Count<2&&labels.Zip(labels.Skip(1),(x,y)=>x!=y).All(x=>!x)?null:labels;
    }    // Words cut at the changes. A change is placed midway between the centres of the two windows, then moved to the longest pause between two
    // words within one second of it (people change speaker in a pause); blocks of the same voice next to each other are joined and a block of
    // a single word joins its neighbour. Returns null when fewer than two blocks remain.
    internal static List<Block>? Blocks(WordTime[] words,double startMs,IReadOnlyList<double> centers,int[] labels){
        var runs=new List<int>{labels[0]};var cutTimes=new List<double>();
        for(int i=0;i+1<labels.Length;i++)if(labels[i]!=labels[i+1]){cutTimes.Add(startMs+(centers[i]+centers[i+1])/2);runs.Add(labels[i+1]);}
        if(cutTimes.Count==0)return null;
        // index of the last word before each change
        var after=new List<int>();
        foreach(double cut in cutTimes){
            int best=-1;double bestGap=-1,bestDistance=double.MaxValue;
            for(int i=0;i+1<words.Length;i++){
                double gap=words[i+1].startMs-words[i].endMs,at=(words[i].endMs+words[i+1].startMs)/2,distance=Math.Abs(at-cut);if(distance>1000)continue;
                bool better=gap>=60?(bestGap<60||gap>bestGap):bestGap<60&&distance<bestDistance;
                if(better){best=i;bestGap=gap;bestDistance=distance;}
            }
            if(best<0){for(int i=0;i+1<words.Length;i++){double at=(words[i].endMs+words[i+1].startMs)/2,distance=Math.Abs(at-cut);if(distance<bestDistance){bestDistance=distance;best=i;}}}
            after.Add(best);
        }
        var blocks=new List<Block>();int from=0;
        for(int r=0;r<runs.Count;r++){
            int to=r<after.Count?after[r]+1:words.Length;if(to<=from)continue;
            blocks.Add(new(runs[r],words[from..to]));from=to;
        }
        if(from<words.Length&&blocks.Count>0)blocks[^1]=new(blocks[^1].Label,blocks[^1].Words.Concat(words[from..]).ToArray());
        for(int i=1;i<blocks.Count;)if(blocks[i].Words.Length<2||blocks[i].Label==blocks[i-1].Label){blocks[i-1]=new(blocks[i-1].Label,blocks[i-1].Words.Concat(blocks[i].Words).ToArray());blocks.RemoveAt(i);}else i++;
        if(blocks.Count>1&&blocks[0].Words.Length<2){blocks[1]=new(blocks[1].Label,blocks[0].Words.Concat(blocks[1].Words).ToArray());blocks.RemoveAt(0);}
        return blocks.Count<2?null:blocks;
    }}
