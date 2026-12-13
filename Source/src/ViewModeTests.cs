using System.Text.Json;
namespace TkaScribe;
// View setting of the main window: a new installation starts Simple with the translation off; an existing settings file keeps the full window.
internal static class ViewModeTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static void Unit(){
        var fresh=new AppSettings();Check(fresh.UiMode=="Simple"&&!fresh.Translation.Enabled,"A new installation starts in the simple view with the translation off");
        string folder=Path.Combine(Path.GetTempPath(),"tka-view-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            AppSettings Load(string json){string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".json");File.WriteAllText(path,json);return AppSettings.Load([path]);}
            Check(Load("{\"FontSize\":16}").UiMode=="Extended"&&Load("{\"Theme\":\"dark\",\"DefaultsVersion\":2}").UiMode=="Extended","A settings file from before the option existed keeps the extended window");
            Check(Load("{\"UiMode\":\"Simple\"}").UiMode=="Simple"&&Load("{\"UiMode\":\"Extended\"}").UiMode=="Extended","The stored view is restored");
            Check(Load("{\"UiMode\":\"Weird\"}").UiMode=="Simple"&&Load("{\"UiMode\":null}").UiMode=="Simple","An invalid view falls back to the simple view");
            Check(AppSettings.Load([Path.Combine(folder,"missing.json")]).UiMode=="Simple","No settings file at all (first start) means the simple view");
            var saved=new AppSettings{UiMode="Extended"};saved.Translation.Enabled=true;string json=JsonSerializer.Serialize(saved);var back=Load(json);
            Check(back.UiMode=="Extended"&&back.Translation.Enabled,"The view and the translation state survive the settings file");
            Check(Load("{\"Translation\":{\"Language\":\"French\"}}").Translation is {Enabled:false,Language:"French"},"The translation is off in settings of earlier versions");
        }finally{try{Directory.Delete(folder,true);}catch{}}
        Console.WriteLine("PASS: view setting (new installation simple, earlier settings extended, invalid values, translation state)");
    }
}