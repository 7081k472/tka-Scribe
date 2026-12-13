namespace TkaScribe;

// Chooses the summary language when the option is "Recording language": the language in which most of the transcript was
// spoken. Offline heuristic (script ranges plus frequent function words), limited to the languages the summary offers. It is
// computed over the whole transcript so far, so a short remark in another language does not change the result.
internal static class LanguageDetector
{
    internal const string Fallback="English";
    static readonly Dictionary<string,HashSet<string>> Words=new(){
        ["German"]=Set("der die das und ist nicht ein eine zu den mit für auf ich wir sie es auch von dem im wird dass aber noch wie oder haben sind wurde dann mal ja nein bitte"),
        ["English"]=Set("the and is of to in that it for was with as are this be on have not but you we they will can what there so just then okay yes"),
        ["French"]=Set("le la les des est une un et pas pour que qui dans nous vous je ce au sur avec il elle sont mais ça oui non très aussi"),
        ["Spanish"]=Set("el los las es una y no para que por con del se está pero como muy más sí lo nos esto bien"),
        ["Italian"]=Set("il lo gli che di è una e non per con della sono ma come anche più questo sì abbiamo"),
        ["Dutch"]=Set("de het een en is niet van dat ik te zijn met voor maar ook als wij op aan dit wat ja nee jullie"),
        ["Portuguese"]=Set("o os as um uma e não para que com do da em é são mas como também você está isso sim"),
        ["Polish"]=Set("i w nie na to się jest z że do jak ale po tak czy jesteśmy mamy tutaj dobrze")
    };
    static HashSet<string> Set(string words)=>new(words.Split(' '),StringComparer.Ordinal);

    // Returns the detected language and whether the text was long enough to be meaningful.
    internal static (string Language,bool Confident) Detect(IEnumerable<string> texts){
        var scores=Words.Keys.ToDictionary(k=>k,_=>0);int letters=0,han=0,kana=0,cyrillic=0,ukrainian=0,tokens=0;
        foreach(string text in texts){
            var word=new System.Text.StringBuilder();
            foreach(char c in text.Length==0?" ":text+" "){
                if(char.IsLetter(c)){
                    letters++;if(c>=0x4E00&&c<=0x9FFF)han++;else if(c>=0x3040&&c<=0x30FF)kana++;else if(c>=0x0400&&c<=0x04FF){cyrillic++;if("іїєґІЇЄҐ".Contains(c))ukrainian++;}
                    word.Append(char.ToLowerInvariant(c));
                }else if(word.Length>0){
                    string value=word.ToString();word.Clear();tokens++;
                    foreach(var pair in Words)if(pair.Value.Contains(value))scores[pair.Key]++;
                }
            }
        }
        if(letters>=8){
            if(kana*5>letters)return ("Japanese",true);
            if(han*3>letters)return ("Chinese",true);
            if(cyrillic*2>letters)return (ukrainian*100>cyrillic?"Ukrainian":"Russian",true);
        }
        var ordered=scores.OrderByDescending(p=>p.Value).ToArray();
        if(ordered[0].Value==0||tokens<6)return (Fallback,false);
        return (ordered[0].Key,ordered[0].Value>=3&&ordered[0].Value>ordered[1].Value);
    }

    // The language to write the summary in: the chosen one, or for "Recording language" the detected one.
    internal static string Resolve(string setting,IEnumerable<string> texts,string? previous=null){
        if(!string.Equals(setting,SummaryLanguages.Recording,StringComparison.Ordinal))return setting;
        var (language,confident)=Detect(texts);return confident||previous==null?language:previous;
    }
}
