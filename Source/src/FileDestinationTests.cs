namespace TkaScribe;

internal static class FileDestinationTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    // Part of --test: where "Transcribe files" saves, and the fallback when that folder cannot be written.
    internal static void Unit(){
        string root=Path.Combine(Path.GetTempPath(),"tka-destination-"+Guid.NewGuid().ToString("N"));string transcripts=Path.Combine(root,"Transcripts"),originals=Path.Combine(root,"Originals"),chosen=Path.Combine(root,"Chosen");
        Directory.CreateDirectory(originals);string file=Path.Combine(originals,"meeting.mp3");File.WriteAllBytes(file,[0]);
        try{
            var settings=new AppSettings{DataFolder=transcripts};
            Check(new FileTranscriptionOptions(false,false).RootFor(file,settings)==settings.ArchiveFolder,"By default the results go to the transcript folder");
            Check(new FileTranscriptionOptions(false,false,FileDestination.BesideOriginal).RootFor(file,settings)==originals,"Results can go next to the original file");
            Check(new FileTranscriptionOptions(false,false,FileDestination.Chosen,chosen).RootFor(file,settings)==chosen&&new FileTranscriptionOptions(false,false,FileDestination.Chosen,null).RootFor(file,settings)==settings.ArchiveFolder,"A chosen folder is used; without one the transcript folder");
            var transcriber=new FileTranscriber(settings,_=>{});
            string beside=transcriber.CreateFolder(originals,"2026-11-24_10-00-00_meeting",out bool moved);
            Check(!moved&&Path.GetDirectoryName(beside)==originals&&Directory.Exists(beside)&&!Directory.EnumerateFileSystemEntries(beside).Any(),"The folder of a file is created next to the original, empty");
            string again=transcriber.CreateFolder(originals,"2026-11-24_10-00-00_meeting",out _);Check(again!=beside&&again.EndsWith("_2"),"A second job gets a folder of its own");
            // A folder below an existing file cannot be created: the transcript folder is used instead.
            string blocked=Path.Combine(file,"not-a-folder");string fallback=transcriber.CreateFolder(blocked,"2026-11-24_10-00-00_meeting",out bool fell);
            Check(fell&&Path.GetDirectoryName(fallback)==settings.ArchiveFolder&&Directory.Exists(fallback),"If the chosen folder cannot be written, the transcript folder is used");
            var json=System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!;json.Normalize();Check(json.FileDestination=="Transcripts"&&json.FileChosenFolder==null,"Earlier settings files keep the transcript folder");
        }finally{try{Directory.Delete(root,true);}catch(IOException){}}
        Console.WriteLine("PASS: transcribe files saves in the transcript folder, next to the original or in a chosen folder, and falls back when it cannot write");
    }
}
