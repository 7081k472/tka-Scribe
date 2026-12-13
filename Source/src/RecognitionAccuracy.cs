namespace TkaScribe;

// Recognition accuracy of the Parakeet models as three levels. The model stays the same; a level sets the window geometry (window, context before and after)
// and the second pass. "Custom" is shown when the values match no level. Balanced is the default.
internal static class RecognitionAccuracy
{
    internal const string Fast="Fast",Balanced="Balanced",Accurate="Accurate",Custom="Custom";
    internal static readonly string[] Levels=[Fast,Balanced,Accurate];
    internal sealed record Preset(int Window,int Left,double Right,bool SecondPass);
    // Fast: short windows, text appears early, more errors at window borders. Balanced: the values used so far. Accurate: long window and a second pass,
    // text appears after about nine seconds and is refined after each pause.
    internal static Preset Of(string level)=>level switch{Fast=>new(2,1,.5,false),Accurate=>new(8,2,1,true),_=>new(4,2,1,false)};
    internal static string Level(ParakeetOptions o){foreach(var level in Levels){var p=Of(level);if(o.WindowSeconds==p.Window&&o.LeftContextSeconds==p.Left&&Math.Abs(o.RightContextSeconds-p.Right)<1e-9&&o.SecondPass==p.SecondPass)return level;}return Custom;}
    internal static void Apply(ParakeetOptions o,string level){var p=Of(level);o.WindowSeconds=p.Window;o.LeftContextSeconds=p.Left;o.RightContextSeconds=p.Right;o.SecondPass=p.SecondPass;}
    internal static string Tip(string level)=>level switch{
        Fast=>"Fast · short windows: text appears early (about 2 s) and the processor load is small; a few more errors at window borders.",
        Accurate=>"Accurate · long window and a second pass: text appears after about 9 s and is refined once the paragraph is complete; the best accuracy of this model.",
        Custom=>"Custom · your own window and context values (Settings › Transcription).",
        _=>"Balanced (default) · the proven middle: text appears after about 5 s."};
}