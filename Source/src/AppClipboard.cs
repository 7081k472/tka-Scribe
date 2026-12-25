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
    // 0.15.3.1: a copy of what the user had copied, to put it back after a dictation was pasted: text (also formatted), pictures and files. Before, only
    // plain text came back. Other formats of single programs are left out; null when there is nothing of these kinds. Very long texts are kept
    // without their formatting, which the other program would first have to produce.
    const int LongText=200_000;
    internal static DataObject? Snapshot(){
        IDataObject? source=own??Clipboard.GetDataObject();if(source==null)return null;var copy=new DataObject();bool any=false;
        object? Take(string format){
            try{if(!source.GetDataPresent(format,false)||source.GetData(format,false) is not {} value)return null;copy.SetData(format,value,false);any=true;return value;}
            catch(Exception fault) when(fault is System.Runtime.InteropServices.ExternalException or OutOfMemoryException or InvalidOperationException or ArgumentException){return null;}
        }
        string? text=Take(DataFormats.UnicodeText) as string;
        if(text==null||text.Length<=LongText){Take(DataFormats.Html);Take(DataFormats.Rtf);}
        if(Take(DataFormats.FileDrop)!=null)Take("Preferred DropEffect"); // copied or cut
        Take("PNG");if(Take(DataFormats.Dib)==null)Take(DataFormats.Bitmap);
        return any?copy:null;
    }
    internal static void Restore(DataObject copy){if(own!=null)own=copy;else Clipboard.SetDataObject(copy,true);}
    internal static void Unit(){
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        var before=own;
        try{
            own=new();Check(Snapshot()==null,"An empty clipboard needs no copy");
            byte[] dib=Enumerable.Range(0,400).Select(i=>(byte)i).ToArray();
            own.SetData(DataFormats.UnicodeText,"plain");own.SetData(DataFormats.Html,"<b>rich</b>");own.SetData(DataFormats.FileDrop,new[]{@"C:\a b\ä.txt"});own.SetData("Preferred DropEffect",new MemoryStream(new byte[]{2,0,0,0}));own.SetData(DataFormats.Dib,new MemoryStream(dib));
            var kept=Snapshot()!;SetText("dictated");Restore(kept);
            Check(GetText()=="plain"&&GetData(DataFormats.Html) as string=="<b>rich</b>"&&GetFileDropList()[0]==@"C:\a b\ä.txt"&&ContainsData("Preferred DropEffect"),"Formatted text and copied files are back after a dictation was pasted");
            // the way Windows reads the picture from the clipboard object
            var format=new System.Runtime.InteropServices.ComTypes.FORMATETC{cfFormat=8,dwAspect=System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL};
            ((System.Runtime.InteropServices.ComTypes.IDataObject)kept).GetData(ref format,out var medium);
            try{IntPtr data=GlobalLock(medium.unionmember);var read=new byte[dib.Length];System.Runtime.InteropServices.Marshal.Copy(data,read,0,read.Length);GlobalUnlock(medium.unionmember);Check(read.SequenceEqual(dib),"A copied picture is back unchanged");}
            finally{ReleaseStgMedium(ref medium);}
        }finally{own=before;}
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    [System.Runtime.InteropServices.DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref System.Runtime.InteropServices.ComTypes.STGMEDIUM medium);
}
