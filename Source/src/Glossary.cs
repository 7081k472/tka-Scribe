namespace TkaScribe;
internal static class Glossary
{
    public static string FilePath=>Path.Combine(PortablePaths.Root,"glossary.txt");
    public static string[] Load(string[] legacy){
        if(File.Exists(FilePath))return Parse(File.ReadAllText(FilePath));
        Save(legacy);return legacy;
    }
    public static void Save(string[] terms){File.WriteAllText(FilePath+".tmp",string.Join(Environment.NewLine,terms),new System.Text.UTF8Encoding(false));File.Move(FilePath+".tmp",FilePath,true);}
    public static string[] Parse(string text){
        if(text.Length>2_000_000)throw new InvalidDataException("Glossary is too large (maximum 2 MB of text).");
        var phrases=text.Split(['\r','\n',';','|'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(phrases.Length>10_000)throw new InvalidDataException("Maximum 10,000 distinct glossary terms.");
        if(phrases.Any(x=>x.Length>200||x.Contains('\0')))throw new InvalidDataException("Each glossary term must be at most 200 characters and contain no null characters.");
        return phrases;
    }
}
