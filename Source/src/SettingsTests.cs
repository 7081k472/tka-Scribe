namespace TkaScribe;

internal static class SettingsTests
{
    internal static void Run()
    {
        string path=Path.Combine(Path.GetTempPath(),"tka-settings-"+Guid.NewGuid()+".json");
        void Check(bool condition,string message){if(!condition)throw new Exception(message);}
        try{
            const string json="""
            {"FontSize":-1,"Theme":null,"DataFolder":null,"SaveAudio":false,
             "Summary":{"Instructions":"Keep my instructions"},
             "Recognition":{"SelectedModel":"whisper-base","Nemotron":null,"Parakeet":{"WindowSeconds":-100},
             "Whisper":{"CpuThreads":6},"WhisperBase":null}}
            """;
            File.WriteAllText(path,json);
            var settings=AppSettings.Load([path]);settings.Recognition.Validate();
            Check(settings.FontSize==16&&settings.Theme=="system"&&settings.DataFolder=="Transcripts","Invalid UI/path settings repaired");
            Check(!settings.SaveAudio&&settings.Summary.Instructions=="Keep my instructions"&&settings.Recognition.SelectedModel=="whisper-base"&&settings.Recognition.Whisper.CpuThreads==6,"Valid preferences survive partial repair");
            Check(settings.Recognition.WhisperBase.WindowSeconds==4,"Missing Base settings use Base defaults");
            Check(File.ReadAllText(path)==json,"Loading never overwrites the original settings file");
            File.WriteAllText(path,"{\"FontSize\":20,\"DataFolder\":\"Archive ü\\\\Meetings\",\"Recognition\":null}");
            settings=AppSettings.Load([path]);settings.Recognition.Validate();
            Check(settings.FontSize==20&&settings.DataFolder=="Archive ü\\Meetings","Valid Unicode relative archive path and font preserved");
        }finally{File.Delete(path);}
        // An unreadable settings file is kept as a copy before defaults are used; a missing file is the quiet normal case.
        string folder=Path.Combine(Path.GetTempPath(),"tka-corrupt-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            string broken=Path.Combine(folder,"tka-Scribe.json");string damaged="{\"FontSize\":22,\"Summary\":{\"Instructions\":\"my directions\"";File.WriteAllText(broken,damaged);
            AppSettings.LoadWarning=null;var fallback=AppSettings.Load([broken]);
            var copies=Directory.GetFiles(folder,"tka-Scribe.corrupt-*.json");
            Check(copies.Length==1&&File.ReadAllText(copies[0])==damaged&&File.ReadAllText(broken)==damaged,"A damaged settings file is copied unchanged; the original is not touched");
            Check(fallback.FontSize==16&&AppSettings.LoadWarning!=null&&AppSettings.LoadWarning.Contains(Path.GetFileName(copies[0])),"Defaults load and the status warning names the kept copy");
            AppSettings.Load([broken]);Check(Directory.GetFiles(folder,"tka-Scribe.corrupt-*.json").Length>=1&&File.ReadAllText(copies[0])==damaged,"An existing copy is never overwritten");
            AppSettings.LoadWarning=null;AppSettings.Load([Path.Combine(folder,"missing.json")]);Check(AppSettings.LoadWarning==null&&Directory.GetFiles(folder,"*.corrupt-*").Length>=1&&!File.Exists(Path.Combine(folder,"missing.corrupt-x.json")),"A missing file is the normal first start without a warning");
        }finally{AppSettings.LoadWarning=null;if(Directory.Exists(folder))Directory.Delete(folder,true);}
        // Renamed app (tka-Live2 -> tka-Scribe): the former settings file is read when the new one does not exist yet, and stays unchanged.
        string renamed=Path.Combine(Path.GetTempPath(),"tka-rename-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(renamed);
        try{
            var order=AppSettings.Candidates;
            Check(Path.GetFileName(order[0])=="tka-Scribe.json"&&Path.GetFileName(order[1])=="tka-Live2.json"&&order[2].EndsWith("settings.json",StringComparison.Ordinal),"tka-Scribe.json is read first, then the former tka-Live2.json, then the older settings.json");
            string former=Path.Combine(renamed,"tka-Live2.json");string formerJson="{\"FontSize\":21,\"ColorScheme\":\"classic\",\"Summary\":{\"Instructions\":\"keep me\"}}";File.WriteAllText(former,formerJson);
            var adopted=AppSettings.Load([Path.Combine(renamed,"tka-Scribe.json"),former]);
            Check(adopted.FontSize==21&&adopted.ColorScheme=="classic"&&adopted.Summary.Instructions=="keep me"&&File.ReadAllText(former)==formerJson&&!File.Exists(Path.Combine(renamed,"tka-Scribe.json")),"Settings of the former tka-Live2.json are adopted without changing that file");
            Check(SessionFiles.FallbackFor(@"C:\Local",p=>p==@"C:\Local\tka-Live2\Transcripts")==@"C:\Local\tka-Live2\Transcripts"&&SessionFiles.FallbackFor(@"C:\Local",_=>false)==@"C:\Local\tka-Scribe\Transcripts","An existing former fallback transcript folder keeps being used; otherwise the new name is used");
        }finally{Directory.Delete(renamed,true);}
        Console.WriteLine("PASS: malformed settings repaired field by field; valid preferences and original file preserved; damaged file kept as a copy");
    }
}
