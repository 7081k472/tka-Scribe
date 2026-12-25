using NAudio.Wave;
using System.Text.Json;
namespace TkaScribe;
internal static class Benchmark
{
    // Developer-only replay of externally supplied reference WAVs. Capture is
    // tested separately; this must not be mistaken for a live microphone test.
    public static async Task<int> Run(string[] args)
    {
        var paths=new List<string>();var annotations=new List<string>();double? duration=null;bool noText=false;int cpuThreads=0;
        try {
            for(int i=0;i<args.Length;i++)switch(args[i]) {
                case "--annotations":annotations.Add(args[++i]);break;
                case "--duration-seconds":duration=double.Parse(args[++i],System.Globalization.CultureInfo.InvariantCulture);break;
                case "--no-text":noText=true;break;
                case "--cpu-threads":cpuThreads=int.Parse(args[++i]);break;
                default:if(args[i].StartsWith("--"))throw new ArgumentException("Unbekannte Benchmarkoption");paths.Add(args[i]);break;
            }
            if(paths.Count is <1 or >2||duration is <=0 or >7200||annotations.Count>paths.Count||annotations.Count>0&&duration!=null)throw new ArgumentException("--benchmark [--no-text] [--duration-seconds 1800] [--annotations words.json] <reference.wav> [second.wav]");
            return await Replay(paths,annotations,duration,noText,cpuThreads);
        }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
    }
    static async Task<int> Replay(List<string> paths,List<string> annotations,double? duration,bool noText,int cpuThreads)
    {
        var probes=annotations.Select(p=>new LatencyProbe(p)).ToArray();
        var finals=new List<TranscriptEvent>();int partials=0,finalCount=0,gaps=0;long origin=0;
        var engine=new Engine(e=> {
            lock(finals){if(e.kind=="final"){finalCount++;if(!noText)finals.Add(e);}if(e.kind=="partial")partials++;if(e.kind=="gap")gaps++;
                if(e.streamId<probes.Length)probes[e.streamId].Observe(e,(Clock.Ns-origin)/1e6);}
        },Console.Error.WriteLine);
        try {
            // The model chosen in the settings (default Parakeet Ultra) with its saved parameters, like a live recording; it used to be fixed to
            // Nemotron, an optional model that is usually not installed. LIVE_TRANSCRIPT_BENCHMARK_MODEL names another catalog model.
            var settings=AppSettings.Load();string id=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_BENCHMARK_MODEL") is {Length:>0} chosen&&Models.Known(chosen)?chosen:settings.Recognition.SelectedModel;
            Console.Error.WriteLine("Benchmark model: "+Models.Name(id));
            await engine.Start(Models.PathFor(id),false,false,true,cpuThreads,language:"auto",drafts:true,levelAdjustment:settings.LevelAdjustment,glossary:settings.ActiveGlossary,configuration:settings.Recognition);
            origin=engine.OriginNs;
            await Task.WhenAll(paths.Select((path,stream)=>Task.Run(async()=> {
                var pending=new List<float>();long sequence=0,sample=0;long? limit=duration.HasValue?(long)(duration.Value*16000):null;
                async Task Send(float[] samples){
                    long start=origin+(long)(sample/16000.0*1e9);double delay=(start+(long)(samples.Length/16000.0*1e9)-Clock.Ns)/1e6;
                    if(delay>0)await Task.Delay(TimeSpan.FromMilliseconds(delay));
                    if(engine.Failed)throw new IOException("Worker or finalization failure");
                    engine.Enqueue(new(stream,sequence++,start,samples));sample+=samples.Length;
                }
                do {
                    using var reader=new WaveFileReader(path);if(reader.Length==0)throw new InvalidDataException("Empty WAV file");
                    var resampler=new Resampler(reader.WaveFormat.SampleRate);var bytes=new byte[reader.WaveFormat.BlockAlign*(reader.WaveFormat.SampleRate/50)];int count;
                    while((count=reader.Read(bytes,0,bytes.Length))>0) {
                        pending.AddRange(resampler.Push(Capture.Decode(bytes,count,reader.WaveFormat)));
                        while(pending.Count>=5120 && (!limit.HasValue||sample<limit)) {
                            int n=(int)Math.Min(5120,limit.HasValue?limit.Value-sample:5120);
                            var chunk=pending.GetRange(0,n).ToArray();pending.RemoveRange(0,n);await Send(chunk);
                        }
                        if(limit.HasValue&&sample>=limit.Value)return;
                    }
                    pending.AddRange(resampler.Finish());
                }while(limit.HasValue&&sample+pending.Count<limit.Value);
                while(pending.Count>0&&(!limit.HasValue||sample<limit.Value)) {
                    int n=(int)Math.Min(Math.Min(5120,pending.Count),limit.HasValue?limit.Value-sample:5120);
                    var tail=pending.GetRange(0,n).ToArray();pending.RemoveRange(0,n);await Send(tail);
                }
            })));
            await engine.DisposeAsync();
            Console.WriteLine(JsonSerializer.Serialize(new{kind="reference_wav_replay",sources=paths.Count,requestedDurationSeconds=duration,partialEvents=partials,finalSegments=finalCount,gaps,failed=engine.Failed,
                latency=probes.Select(p=>p.Summary()),transcript=finals.OrderBy(e=>e.startMs).Select(e=>new{e.streamId,e.startMs,e.endMs,e.text,e.languageTag})}));
            return engine.Failed?1:0;
        }catch(Exception ex){Console.Error.WriteLine(ex.Message);await engine.DisposeAsync();return 1;}
    }
}
