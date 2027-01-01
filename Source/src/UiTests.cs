using System.Diagnostics;
using System.Text;
using System.Windows;
namespace TkaScribe;

// --ui-test: every check runs in a process and main window of its own, with the settings file as it was before, so nothing one check
// leaves behind reaches the next. All checks run; the failed ones are named at the end. --ui-test <name> runs one of them.
internal static class UiTests
{
    static readonly (string Name,Func<MainWindow,Task> Check)[] All=[
        ("window",w=>w.CheckScrolling()),
        ("long-transcript",w=>w.CheckLongTranscript()),
        ("translation",w=>w.CheckTranslation()),
        ("topic",w=>w.CheckTopicAfterStop()),
        ("stop",w=>w.CheckAudioFirstOnStop()),
        ("dictation",DictationTests.CheckUi),
        ("help",HelpTests.CheckUi),
        ("additional-info",V14Tests.CheckUi),
        ("transcript",w=>w.CheckTranscriptOutputs()),
        ("robustness",RobustnessTests.CheckUi),
        ("update",UpdateTests.CheckUi),
        ("search",MeetingSearchTests.CheckUi),
        ("design-rules",DesignUiTests.Check),
        ("layout",LayoutTests.Check),
        ("design",PrecisionUiTests.Check)];
    static readonly TimeSpan Limit=TimeSpan.FromMinutes(4);
    internal static int Run(string[] names){
        if(names.Length==1)return One(names[0]);
        return Each(All.Select(c=>c.Name),Start,Console.Out,Console.Error);
    }
    static int One(string name){
        var check=All.FirstOrDefault(c=>c.Name==name).Check;
        if(check==null){Console.Error.WriteLine("Unknown check. Available: "+string.Join(", ",All.Select(c=>c.Name)));return 2;}
        AppClipboard.UsePrivate();int code=0;MainWindow.ModeOverride="Extended";var app=new Application();var window=new MainWindow(){ShowInTaskbar=false,ShowActivated=false,Opacity=0};
        window.Loaded+=async(_,_)=>{try{await check(window);}catch(Exception ex){Console.Error.WriteLine(ex);code=1;}finally{window.Close();}};
        app.Run(window);return code;
    }
    internal sealed record Result(int Code,string Output,string Error);
    static int Each(IEnumerable<string> names,Func<string,Result> start,TextWriter output,TextWriter error){
        var failed=new List<string>();
        foreach(string name in names){
            var watch=Stopwatch.StartNew();Result result;try{result=start(name);}catch(Exception ex){result=new(1,"",ex.ToString());}
            output.Write(result.Output);if(result.Error.Length>0)error.Write(result.Error);
            output.WriteLine($"UI check {name}: {(result.Code==0?"passed":"FAILED")} ({watch.Elapsed.TotalSeconds:0.0} s)");
            if(result.Code!=0)failed.Add(name);
        }
        if(failed.Count>0)error.WriteLine("Failed UI checks: "+string.Join(", ",failed)+" · run one with --ui-test <name>");
        return failed.Count==0?0:1;
    }
    static Result Start(string name){
        string settings=AppSettings.SettingsPath;byte[]? before=File.Exists(settings)?File.ReadAllBytes(settings):null;
        try{
            var info=new ProcessStartInfo(Environment.ProcessPath!,["--ui-test",name]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false)};
            using var process=Process.Start(info)!;var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();
            bool ended=process.WaitForExit(Limit);if(!ended)process.Kill(true);
            string text=output.GetAwaiter().GetResult(),problem=error.GetAwaiter().GetResult();
            return ended?new(process.ExitCode,text,problem):new(1,text,problem+$"Stopped after {Limit.TotalMinutes:0} minutes."+Environment.NewLine);
        }finally{if(before!=null)File.WriteAllBytes(settings,before);else File.Delete(settings);}
    }
    // --test: one failing check neither stops nor hides the others.
    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var ran=new List<string>();using var output=new StringWriter();using var error=new StringWriter();
        int code=Each(["a","b","c"],name=>{ran.Add(name);if(name=="b")throw new InvalidOperationException("broken");return new(0,"PASS: "+name+Environment.NewLine,"");},output,error);
        Check(code==1&&ran.SequenceEqual(["a","b","c"])&&error.ToString().Contains("Failed UI checks: b ")&&output.ToString().Contains("PASS: c"),"A failing UI check is reported and the others still run");
        Check(Each(["a"],_=>new(0,"",""),output,error)==0&&All.Select(c=>c.Name).Distinct().Count()==All.Length,"All checks passed: exit code 0; names are unique");
        AppClipboard.SetText("test");Check(AppClipboard.GetText()=="test"&&AppClipboard.ContainsText()&&!AppClipboard.ContainsImage(),"The private clipboard keeps text");AppClipboard.Clear();Check(!AppClipboard.ContainsText(),"and can be emptied");
        Console.WriteLine("PASS: UI checks run one by one, all failures are reported; private clipboard for tests");
    }
}
