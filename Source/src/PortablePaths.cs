namespace TkaScribe;
internal static class PortablePaths
{
    public static string Root {get;}=new[]{"Program","Programm"}.Contains(Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)),StringComparer.OrdinalIgnoreCase)
        ? Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!.FullName : AppContext.BaseDirectory;
    public static string Resolve(string path)=>Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(Root,path));
    public static string Store(string path)=>Path.GetRelativePath(Root,Resolve(path));
    public static string Model=>Path.Combine(Root,"models","nemotron-3.5-asr-streaming-0.6b.q8_0.gguf");
}
