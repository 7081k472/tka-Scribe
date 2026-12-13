using System.Windows;
using System.Windows.Media.Imaging;
namespace TkaScribe;

// The clipboard as the program uses it: the Windows clipboard, or in tests a private one, so that a test neither reads nor changes what
// the user copies meanwhile (a release failed on 2026-12-09 because a copied text arrived in the dictation test).
internal static class AppClipboard
{
    static DataObject? own;
    internal static void UsePrivate()=>own=new();
    internal static bool ContainsText()=>own?.ContainsText()??Clipboard.ContainsText();
    internal static string GetText()=>own!=null?own.GetText():Clipboard.GetText();
    internal static void SetText(string text){if(own!=null){own=new();own.SetText(text);}else Clipboard.SetText(text);}
    // As SetText, and the text stays on the clipboard when the program ends.
    internal static void SetDataObject(string text,bool copy){if(own!=null)SetText(text);else Clipboard.SetDataObject(text,copy);}
    internal static bool ContainsImage()=>own?.ContainsImage()??Clipboard.ContainsImage();
    internal static BitmapSource? GetImage()=>own!=null?own.GetImage():Clipboard.GetImage();
    internal static void SetImage(BitmapSource image){if(own!=null){own=new();own.SetImage(image);}else Clipboard.SetImage(image);}
    internal static bool ContainsData(string format)=>own?.GetDataPresent(format)??Clipboard.ContainsData(format);
    internal static object? GetData(string format)=>own!=null?own.GetData(format):Clipboard.GetData(format);
    internal static bool ContainsFileDropList()=>own?.ContainsFileDropList()??Clipboard.ContainsFileDropList();
    internal static System.Collections.Specialized.StringCollection GetFileDropList()=>own!=null?own.GetFileDropList():Clipboard.GetFileDropList();
    internal static void Clear(){if(own!=null)own=new();else Clipboard.Clear();}
}
