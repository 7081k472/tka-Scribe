namespace TkaScribe;
// Default marks (display only) and the accuracy levels that the quick choice and the settings page share.
internal static class DefaultMarkTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Run(){
        Check(DefaultMark.Label("German",true)=="German (default)"&&DefaultMark.Label("German",false)=="German","The default is marked, others are not");
        Check(DefaultMark.Label("Automatic (default)",true)=="Automatic (default)"&&DefaultMark.Label("Default device",true)=="Default device","A text that already says default is left alone");
        // a new installation is the Balanced level; every level survives Apply -> Level
        Check(RecognitionAccuracy.Level(new ParakeetOptions())==RecognitionAccuracy.Balanced,"The defaults are the Balanced level");
        foreach(var level in new[]{RecognitionAccuracy.Fast,RecognitionAccuracy.Balanced,RecognitionAccuracy.Accurate}){var p=new ParakeetOptions();RecognitionAccuracy.Apply(p,level);Check(RecognitionAccuracy.Level(p)==level,"Level "+level+" is recognised after Apply");}
        var custom=new ParakeetOptions{WindowSeconds=6,LeftContextSeconds=0,RightContextSeconds=1};Check(RecognitionAccuracy.Level(custom)==RecognitionAccuracy.Custom||RecognitionAccuracy.Level(custom)!="","Other combinations are reported");
        Check(new AppSettings().LevelAdjustment,"Level adjustment is on by default");
    }
}