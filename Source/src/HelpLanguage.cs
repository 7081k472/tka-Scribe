using System.Text.RegularExpressions;
namespace TkaScribe;

// 0.15.6.3 (user request 2026-12-31): Scribe Helper always answers in the language of the question. Until then it knew only German and English
// and took an English question with "was" or "die" for a German one. A question is short, so everything counts that tells languages apart:
// the script, letters of one language, frequent words (words of several languages count less) and words of the help notes in German or English.
internal static class HelpLanguage
{
    static readonly Dictionary<string,HashSet<string>> Words=new(){
        ["German"]=Set("wie wo warum wieso weshalb was wer wen wem wann womit wofür woher ich du er wir ihr euch uns ist sind bin bist war das der die den dem des und oder aber nicht kein keine keinen kann kannst können muss soll sollte darf will mein meine meinen dein deine ein eine einen einem einer bei mit auf für von vom zum zur im am ab aus nach über unter vor geht gibt man bitte welche welches welcher welchen sich mir mich dir dich wenn weil dann auch noch nur mal hat habe haben hast wird werden macht machen mache mehr viel viele heute morgen sag erzähl schreib hier jetzt ohne"),
        ["English"]=Set("how what where why who when which is are was were the a an and or but not no can could do does did i you he she we they my your his her its it this that these those with for from to of in on at by as be been will would should have has had me us if then also only there here now tell give make write please today tomorrow without about into out up"),
        ["French"]=Set("comment où pourquoi quoi qui quand quel quelle quels quelles est sont suis le la les l un une des du de d et ou pas ne je j tu il elle nous vous mon ma mes ton ta votre ce cette ces c avec pour dans sur puis peux peut faire fait combien plaît aujourd au aux en que qu se sans dis"),
        ["Spanish"]=Set("cómo como dónde donde qué que por quién cuándo cuál cuáles es son soy el la los las un una unos y o no yo tú mi mis tu su con para en de del se me puedo puede puedes hacer hay está están cuánto cuántos hoy al lo sin dime"),
        ["Italian"]=Set("come dove perché cosa che chi quando quale quali è sono il lo la i gli le un uno una e o non io tu mio mia miei con per di del della dei nel si mi posso può puoi fare c quanto oggi al senza dimmi"),
        ["Portuguese"]=Set("como onde porque quê que quem quando qual quais é são sou o a os as um uma e ou não eu meu minha meus com para em de do da dos no na se posso pode fazer há quanto hoje ao sem me"),
        ["Dutch"]=Set("hoe waar waarom wat wie wanneer welke is zijn ben de het een en of niet geen ik jij je mijn jouw met voor van op te kan kun moet doe doet heeft heb er dat dit naar aan bij om zonder vandaag"),
        ["Polish"]=Set("jak gdzie dlaczego co kto kiedy który która które jest są i lub nie ja ty mój moja moje z dla na do w o się mi mogę można zrobić czy ten ta to dzisiaj bez"),
        ["Swedish"]=Set("hur var varför vad vem när vilken vilket är en ett och eller inte jag du min mitt mina med för på av till kan ska att det den i om utan idag"),
        ["Danish"]=Set("hvordan hvor hvorfor hvad hvem hvornår hvilken er en et og eller ikke jeg du min mit mine med for på af til kan skal at det den i om uden"),
        ["Czech"]=Set("jak kde proč co kdo kdy který která které je jsou a nebo ne já ty můj moje s pro na do v se mi mohu můžu udělat to dnes bez"),
        ["Turkish"]=Set("nasıl nerede neden ne kim hangi bir ve veya değil ben sen benim ile için mi mı mu mü var yok bu şu bana bugün nedir")
    };
    static readonly Dictionary<string,int> Shared=Words.Values.SelectMany(w=>w).GroupBy(w=>w).ToDictionary(g=>g.Key,g=>g.Count());
    static readonly (string Letters,string Language,double Weight)[] Letters=[("ß","German",3),("ä","German",1.2),("ö","German",.8),("ü","German",.8),("ñ¿¡","Spanish",3),("ãõ","Portuguese",3),("èêâîûœ","French",1.2),("ç","French",.8),("ąęłśźżćń","Polish",3),("åä","Swedish",1),("æø","Danish",2),("ěřůčšž","Czech",2),("ğış","Turkish",2),("ìò","Italian",1.5)];
    static readonly (string Name,string Pattern)[] Names=[("German","deutsch|german|allemand|alemán|aleman|tedesco"),("English","englisch|english|anglais|inglés|ingles|inglese"),("French","französisch|french|français|francais"),("Spanish","spanisch|spanish|español|espanol"),("Italian","italienisch|italian|italiano"),("Portuguese","portugiesisch|portuguese|português"),("Dutch","niederländisch|holländisch|dutch|nederlands"),("Polish","polnisch|polish|polski|polsku"),("Swedish","schwedisch|swedish|svenska"),("Danish","dänisch|danish|dansk"),("Czech","tschechisch|czech|česky"),("Turkish","türkisch|turkish|türkçe"),("Russian","russisch|russian"),("Ukrainian","ukrainisch|ukrainian"),("Chinese","chinesisch|chinese"),("Japanese","japanisch|japanese"),("Korean","koreanisch|korean"),("Arabic","arabisch|arabic")];
    static readonly HashSet<string> Filler=Set("und and et y e jetzt now bitte please aber but das that the same gleiche nochmal again auf in en auch also what about how wie geht es it ok okay noch mal once more s il vous plaît te plait por favor answer antwort");
    // What the model is told at the very end of a prompt, in the language itself: small models follow that far better than an English order.
    static readonly Dictionary<string,string> Order=new(){["German"]="Antworte auf Deutsch.",["English"]="Answer in English.",["French"]="Réponds en français.",["Spanish"]="Responde en español.",["Italian"]="Rispondi in italiano.",["Portuguese"]="Responde em português.",["Dutch"]="Antwoord in het Nederlands.",["Polish"]="Odpowiedz po polsku.",["Swedish"]="Svara på svenska.",["Danish"]="Svar på dansk.",["Czech"]="Odpověz česky.",["Turkish"]="Türkçe cevap ver.",["Russian"]="Ответь по-русски.",["Ukrainian"]="Відповідай українською.",["Chinese"]="请用中文回答。",["Japanese"]="日本語で答えてください。",["Korean"]="한국어로 대답해 주세요."};
    static HashSet<string> Set(string words)=>new(words.Split(' '),StringComparer.Ordinal);
    static string[] Tokens(string text)=>Regex.Matches(text.ToLowerInvariant(),@"\p{L}+").Select(m=>m.Value).ToArray();
    internal static string OrderFor(string language)=>Order.TryGetValue(language,out var own)?own+(language is "German" or "English"?"":$" Write the whole answer in {language}."):$"Write the whole answer in {language}.";

    // A language the user asks for: a short follow-up ("und auf Deutsch?", "in English please") or "answer in …". A question that only
    // mentions a language ("Can I dictate in German?") is not such a wish.
    internal static string? Wish(string question){
        string text=question.ToLowerInvariant();
        foreach(var (name,pattern) in Names){
            if(!Regex.IsMatch(text,@"(?<!\p{L})("+pattern+@")(?!\p{L})"))continue;
            if(Regex.IsMatch(text,@"(?<!\p{L})(antworte|antworten sie|answer|reply|respond|réponds|répondez|responde|rispondi)(?!\p{L}).{0,20}(?<!\p{L})("+pattern+@")(?!\p{L})"))return name;
            if(Tokens(text).Where(t=>!Filler.Contains(t)).All(t=>Regex.IsMatch(t,"^("+pattern+")$")))return name;
        }
        return null;
    }
    static string? Script(string text){
        int Count(int from,int to)=>text.Count(c=>c>=from&&c<=to);int letters=text.Count(char.IsLetter);if(letters==0)return null;
        if(Count(0x3040,0x30FF)>0)return "Japanese";if(Count(0xAC00,0xD7AF)*2>letters)return "Korean";if(Count(0x4E00,0x9FFF)*2>letters)return "Chinese";
        if(Count(0x0400,0x04FF)*2>letters)return text.Any("іїєґІЇЄҐ".Contains)?"Ukrainian":"Russian";
        return Count(0x0600,0x06FF)*2>letters?"Arabic":Count(0x0590,0x05FF)*2>letters?"Hebrew":Count(0x0370,0x03FF)*2>letters?"Greek":Count(0x0900,0x097F)*2>letters?"Hindi":Count(0x0E00,0x0E7F)*2>letters?"Thai":null;
    }
    // The language of a question. Without any sign (a single name, "Pizza?") it is the language of the question before, then the program language.
    internal static string Of(string question,string? before=null){
        if(Wish(question) is {} wish)return wish;if(Script(question) is {} script)return script;
        var score=Words.Keys.ToDictionary(k=>k,_=>0.0);string lower=question.ToLowerInvariant();
        foreach(string token in Tokens(question)){
            if(Shared.TryGetValue(token,out int languages))foreach(var (name,words) in Words)if(words.Contains(token))score[name]+=languages==1?1:languages==2?.5:.3;
            if(HelpNotes.OnlyIn("German").Contains(token))score["German"]+=.7;else if(HelpNotes.OnlyIn("English").Contains(token))score["English"]+=.7;
        }
        foreach(var (letters,name,weight) in Letters)if(lower.Any(letters.Contains))score[name]+=weight;
        var ordered=score.OrderByDescending(p=>p.Value).ToArray();
        if(ordered[0].Value<.3||ordered[0].Value-ordered[1].Value<.05)return before??(Localization.IsGerman?"German":"English");
        return ordered[0].Key;
    }
}
