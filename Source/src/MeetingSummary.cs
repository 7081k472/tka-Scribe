using System.Text;
namespace TkaScribe;
internal sealed record SummaryEvidence(string Key,DateTimeOffset Start,DateTimeOffset End,string Text);
internal sealed record SummarySection(DateTimeOffset Start,DateTimeOffset End,string Language,string Text,bool Overall=false,bool Snapshot=false)
{
    public string Heading=>Snapshot?"Summary so far":Overall?"Overall summary":"Meeting Summary";
}
internal sealed class MeetingSummary(ISummaryModel model,Action<IReadOnlyList<SummarySection>> changed,Action<string> status,Action<string> save) : IAsyncDisposable
{
    readonly SemaphoreSlim gate=new(1);readonly CancellationTokenSource lifetime=new();CancellationTokenSource? operation;
    int BatchChars=>Math.Max(8500,(model.ContextTokens-4000)*2);
    readonly List<SummarySection> sections=new();readonly Dictionary<string,string> consumed=new();
    string memory="";DateTimeOffset? previousEnd;bool finished,disposed;
    public bool Busy {get;private set;}
    public bool Finished=>finished;
    public bool HasUnprocessed(IReadOnlyList<SummaryEvidence> evidence)=>evidence.Any(e=>!string.IsNullOrWhiteSpace(e.Text)&&consumed.GetValueOrDefault(e.Key,"")!=e.Text);
    public async Task Complete(){await gate.WaitAsync();try{finished=true;await model.Unload();}finally{gate.Release();}}
    public IReadOnlyList<SummarySection> Sections=>sections;
    // Never truncate evidence to fit the context. Long paragraphs are split losslessly.
    internal static IEnumerable<string> Batches(IEnumerable<string> parts,int limit=8500){
        var text=new StringBuilder();foreach(string part in parts){int offset=0;while(offset<part.Length){int take=Math.Min(limit-text.Length,part.Length-offset);text.Append(part,offset,take);offset+=take;if(text.Length>=limit){yield return text.ToString();text.Clear();}}if(text.Length>0)text.Append('\n');}
        if(text.Length>0)yield return text.ToString();
    }
    internal static string Difference(string old,string current){
        if(old==current)return "";if(old.Length>0&&current.StartsWith(old,StringComparison.Ordinal))return "NEW CONTINUATION: "+current[old.Length..];
        return old.Length==0?current:"CORRECTED TRANSCRIPT (replaces previously processed wording): "+current;
    }
    internal static string Label(SummaryEvidence e,string text)=>$"[{e.Start.ToLocalTime():HH:mm:ss}–{e.End.ToLocalTime():HH:mm:ss}] {e.Key.Split(':')[1]}: {text}";
    public async Task Update(IReadOnlyList<SummaryEvidence> evidence,DateTimeOffset end,string language,bool overall=false,bool replace=false,IReadOnlyList<SummaryEvidence>? screenText=null){
        await gate.WaitAsync(lifetime.Token);using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);operation=request;var token=request.Token;Busy=true;
        try{
            if(disposed||finished&&!replace)return;
            var real=evidence.Where(x=>!string.IsNullOrWhiteSpace(x.Text)).OrderBy(x=>x.Start).ToArray();
            if(real.Length==0){status("Waiting for transcript …");return;}
            // Text recognized on the displays only supplements speech: it is used once transcript exists for this meeting.
            var shown=screenText?.Where(x=>!string.IsNullOrWhiteSpace(x.Text)).ToArray()??[];if(shown.Length>0)real=real.Concat(shown).OrderBy(x=>x.Start).ToArray();
            var changes=real.Select(e=>(e,delta:Difference(consumed.GetValueOrDefault(e.Key,""),e.Text))).Where(x=>x.delta.Length>0).ToArray();
            var pending=new List<SummarySection>();string nextMemory=memory;
            if(!overall&&!replace&&changes.Length==0){status("No new speech to summarize");return;}
            var start=previousEnd??real[0].Start;
            if(overall||replace){
                // Re-read the current original transcript, including late ASR corrections.
                // A fresh reduction avoids relying exclusively on summaries of summaries.
                nextMemory="";var chunks=Batches(real.Select(e=>Label(e,e.Text)),BatchChars).ToArray();
                if(chunks.Length==1){var result=await model.Generate(chunks[0],memory,language,true,token);pending.Add(new(real[0].Start,end,language,result.Render(language),overall,!overall));nextMemory=result.Memory;}
                else{
                    var notes=new List<string>();int i=0;foreach(string chunk in chunks){status($"Reviewing transcript {++i}/{chunks.Length} …");var note=await model.Generate(chunk,nextMemory,language,false,token);nextMemory=note.Memory;notes.Add(note.Render(language));}
                    // Reduce all chunk notes in bounded batches; retain a running record at each level.
                    string[] reduction=Batches(notes,Math.Max(10000,BatchChars)).ToArray();while(reduction.Length>1){var reduced=new List<string>();string record="";foreach(string chunk in reduction){var result=await model.Generate(chunk,record,language,true,token);record=result.Memory;reduced.Add(result.Render(language));}reduction=Batches(reduced,Math.Max(10000,BatchChars)).ToArray();}
                    var resultFinal=await model.Generate(reduction.Single(),nextMemory,language,true,token);pending.Add(new(real[0].Start,end,language,resultFinal.Render(language),overall,!overall));nextMemory=resultFinal.Memory;
                }
            }else{
                string overlap=string.Join("\n",real.Where(e=>e.End>=start.AddSeconds(-30)&&consumed.ContainsKey(e.Key)).TakeLast(2).Select(e=>Label(e,e.Text.Length>800?e.Text[^800..]:e.Text)));
                var parts=new List<SummaryContent>();
                foreach(string chunk in Batches(changes.Select(x=>Label(x.e,x.delta)),BatchChars)){
                    string context="OVERLAP (context only, not new):\n"+overlap+"\n\nNEW OR CORRECTED EVIDENCE:\n"+chunk;
                    var result=await model.Generate(context,nextMemory,language,false,token);nextMemory=result.Memory;parts.Add(result);
                }
                var combined=new SummaryContent(string.Join("\n\n",parts.Select(x=>x.Prose)),parts.SelectMany(x=>x.Decisions).Distinct().ToArray(),parts.SelectMany(x=>x.Tasks).Distinct().ToArray(),parts.SelectMany(x=>x.Questions).Distinct().ToArray(),nextMemory);pending.Add(new(start,end,language,combined.Render(language)));
            }
            // Commit an interval atomically: errors/cancellation retain the last complete output.
            if(replace)sections.Clear();sections.AddRange(pending);memory=nextMemory;foreach(var e in real)consumed[e.Key]=e.Text;previousEnd=end;finished=overall;
            changed(sections.ToArray());save(Export());status(overall?"Overall summary complete":replace?"Summary rebuilt from the complete transcript":"Summary updated");if(overall)await model.Unload();
        }catch(OperationCanceledException){status("Summary cancelled · completed sections retained");}
        catch(Exception ex){status("Summary failed: "+ex.Message+" · Retry with Rebuild all");}
        finally{Busy=false;operation=null;gate.Release();}
    }
    public string Export()=>string.Join("\n\n",sections.Select(s=>$"{s.Heading} · {s.Start.ToLocalTime():HH:mm:ss}–{s.End.ToLocalTime():HH:mm:ss} · {s.Language}\n{SummaryFormatting.Plain(s.Text)}"));
    public void Cancel()=>operation?.Cancel();
    public async Task Unload(){await gate.WaitAsync();try{await model.Unload();}finally{gate.Release();}}
    public async ValueTask DisposeAsync(){if(disposed)return;disposed=true;lifetime.Cancel();await gate.WaitAsync();try{await model.DisposeAsync();}finally{gate.Release();lifetime.Dispose();}}
}

