using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
namespace TkaScribe;

internal interface IStartupRegistration {bool Enabled {get;} void Set(bool enabled);}
internal sealed class WindowsStartup : IStartupRegistration
{
    const string KeyPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName="tka-Scribe";
    // Until 0.10.8 the Run value and the launcher were named tka-Live2. RepointAfterMove moves such an entry to the new name once.
    const string FormerValueName=AppSettings.FormerName;const string FormerExecutableName=AppSettings.FormerName+".exe";
    internal static string Executable=>Path.Combine(PortablePaths.ProgramRoot,"tka-Scribe.exe");
    internal static string CommandFor(string executable){if(executable.Contains('"'))throw new IOException("Invalid portable application path.");string command='"'+Path.GetFullPath(executable)+"\" --startup";if(command.Length>260)throw new IOException("The portable application path is too long for Windows startup. Move it to a shorter path.");return command;}
    public bool Enabled {get{using var key=Registry.CurrentUser.OpenSubKey(KeyPath);return string.Equals(key?.GetValue(ValueName) as string,CommandFor(Executable),StringComparison.OrdinalIgnoreCase);}}
    // The Run entry of this PC names the folder the app was in when it was enabled. After the folder was moved the old file
    // is gone and the entry points to nothing: re-point it, but only when it names a tka-Scribe.exe that no longer exists, so a
    // second copy of the app is never taken over. Returns the new command, or null when nothing changes.
    internal static string? Repoint(string? entry,string currentExecutable,Func<string,bool> exists){
        if(string.IsNullOrWhiteSpace(entry)||!entry.StartsWith('"')){return null;}
        int end=entry.IndexOf('"',1);if(end<2)return null;string old=entry[1..end];
        string oldName=Path.GetFileName(old);
        if(!(string.Equals(oldName,"tka-Scribe.exe",StringComparison.OrdinalIgnoreCase)||string.Equals(oldName,FormerExecutableName,StringComparison.OrdinalIgnoreCase))||string.Equals(Path.GetFullPath(old),Path.GetFullPath(currentExecutable),StringComparison.OrdinalIgnoreCase)||exists(old))return null;
        try{string command=CommandFor(currentExecutable);return string.Equals(command,entry,StringComparison.OrdinalIgnoreCase)?null:command;}catch(IOException){return null;}
    }
    internal static void RepointAfterMove(){
        try{using var key=Registry.CurrentUser.OpenSubKey(KeyPath,true);if(key==null)return;string? command=Repoint(key.GetValue(ValueName) as string,Executable,File.Exists);if(command!=null)key.SetValue(ValueName,command,RegistryValueKind.String);
            // Former name: an entry of this portable copy (its old launcher is gone after the update) becomes a tka-Scribe entry.
            string? former=key.GetValue(FormerValueName) as string;string? moved=RenameFormer(former,Executable,File.Exists);
            if(moved!=null){if(key.GetValue(ValueName)==null)key.SetValue(ValueName,moved,RegistryValueKind.String);key.DeleteValue(FormerValueName,false);}
        }catch{}
    }
    // The former entry is taken over only when it named the tka-Live2.exe of this very folder (or a moved copy that no longer
    // exists) and that launcher is gone, so a still-installed second copy of the old version keeps its own registration.
    internal static string? RenameFormer(string? entry,string currentExecutable,Func<string,bool> exists){
        if(string.IsNullOrWhiteSpace(entry)||!entry.StartsWith('"'))return null;int end=entry.IndexOf('"',1);if(end<2)return null;string old=entry[1..end];
        if(!string.Equals(Path.GetFileName(old),FormerExecutableName,StringComparison.OrdinalIgnoreCase)||exists(old))return null;
        try{return CommandFor(currentExecutable);}catch(IOException){return null;}
    }
    public void Set(bool enabled){
        // Registration belongs to this PC and user. Merely reading portable JSON
        // on a different PC never registers an application automatically.
        if(enabled){using var key=Registry.CurrentUser.CreateSubKey(KeyPath,true);key.SetValue(ValueName,CommandFor(Executable),RegistryValueKind.String);}
        else{using var key=Registry.CurrentUser.OpenSubKey(KeyPath,true);if(string.Equals(key?.GetValue(ValueName) as string,CommandFor(Executable),StringComparison.OrdinalIgnoreCase))key!.DeleteValue(ValueName,false);}
    }
}

internal sealed class DesktopInstance : IDisposable
{
    // Show and control requests of a second process arrive through a named pipe that only the current user can open
    // (PipeOptions.CurrentUserOnly on both ends). Earlier releases broadcast a window message that any program could send.
    internal const int MaximumCommand=7;
    // 0.15.1.0: the installer (Source/installer/tka-Scribe.iss, AppMutex) asks the user to exit a running tka-Scribe; this name only signals that one runs.
    internal const string RunningMutex=@"Local\tka-Scribe.Running";Mutex? running;
    readonly Mutex mutex;readonly string pipeName;readonly CancellationTokenSource stop=new();Task? server;HwndSource? source;HwndSourceHook? hook;
    // Called on a thread-pool thread: 0 = show the window, 1..MaximumCommand = control command.
    internal Action? ShowRequested;internal Action<int>? CommandRequested;
    internal bool First {get;}
    internal DesktopInstance(string? scope=null){string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope??(Environment.UserName+"|"+Path.GetFullPath(PortablePaths.Root).ToUpperInvariant()))))[..24];mutex=new(false,@"Local\tka-Scribe-"+key);try{First=mutex.WaitOne(0);}catch(AbandonedMutexException){First=true;}pipeName="tka-Scribe-control-"+key;if(First)server=Task.Run(Serve);if(First&&scope==null)running=new(false,RunningMutex);}
    async Task Serve(){
        var buffer=new byte[1];
        while(!stop.IsCancellationRequested){
            try{
                await using var pipe=new System.IO.Pipes.NamedPipeServerStream(pipeName,System.IO.Pipes.PipeDirection.In,1,System.IO.Pipes.PipeTransmissionMode.Byte,System.IO.Pipes.PipeOptions.Asynchronous|System.IO.Pipes.PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop.Token);
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);limit.CancelAfter(2000);
                if(await pipe.ReadAsync(buffer.AsMemory(0,1),limit.Token)==1)Dispatch(buffer[0]);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
            catch(Exception ex) when(ex is IOException or OperationCanceledException or UnauthorizedAccessException or ObjectDisposedException){try{await Task.Delay(200,stop.Token);}catch(OperationCanceledException){break;}}
        }
    }
    // Anything but the known small command numbers is ignored.
    void Dispatch(byte value){try{if(value==0)ShowRequested?.Invoke();else if(value<=MaximumCommand)CommandRequested?.Invoke(value);}catch(Exception fault){Faults.Note("control command",fault);}}
    bool Send(byte value){
        try{using var pipe=new System.IO.Pipes.NamedPipeClientStream(".",pipeName,System.IO.Pipes.PipeDirection.Out,System.IO.Pipes.PipeOptions.CurrentUserOnly);pipe.Connect(3000);pipe.WriteByte(value);pipe.Flush();return true;}
        catch(Exception ex) when(ex is IOException or TimeoutException or UnauthorizedAccessException){return false;}
    }
    internal bool ShowExisting()=>Send(0);
    // Taskbar jump-list tasks start a second process that hands its command (1 start, 2 pause/resume, 3 stop) to the running app.
    internal bool SendCommand(int command)=>command is >=1 and <=MaximumCommand&&Send((byte)command);
    internal void Attach(Window window,Action show,Action? sessionCancelled=null,Action<int>? command=null){
        ShowRequested=()=>window.Dispatcher.BeginInvoke(show);CommandRequested=requested=>window.Dispatcher.BeginInvoke(new Action(()=>command?.Invoke(requested)));
        window.SourceInitialized+=(_,_)=>{source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);hook=(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)=>{if(msg==0x16&&w==IntPtr.Zero)window.Dispatcher.BeginInvoke(new Action(()=>sessionCancelled?.Invoke()));return IntPtr.Zero;};source?.AddHook(hook);};
    }
    public void Dispose(){stop.Cancel();try{server?.Wait(2000);}catch{}if(source!=null&&hook!=null)source.RemoveHook(hook);if(First)mutex.ReleaseMutex();mutex.Dispose();running?.Dispose();}
}

internal sealed class TrayController : IDisposable
{
    bool disposed;string lastStatus="";readonly Forms.NotifyIcon icon;readonly Forms.ContextMenuStrip menu;readonly Forms.ToolStripMenuItem state;readonly Drawing.Icon image;
    internal IReadOnlyList<string> MenuTexts=>menu.Items.OfType<Forms.ToolStripItem>().Select(i=>i.Text??"").ToArray();
    // 0.15.2.2 (user report 2026-12-23): the tray menu follows the program language; Tag keeps the English text.
    void Translate(){
        if(disposed)return;
        foreach(var item in menu.Items.OfType<Forms.ToolStripMenuItem>()){item.Tag??=item.Text;item.Text=Localization.T(item.Tag as string);if(!string.IsNullOrEmpty(item.ToolTipText)){item.AccessibleDescription??=item.ToolTipText;item.ToolTipText=Localization.T(item.AccessibleDescription);}}
        icon.Text="tka-Scribe · "+state.Text;
    }
    internal Forms.ToolStripItem? Item(string text)=>menu.Items.OfType<Forms.ToolStripItem>().FirstOrDefault(i=>i.Text==text);
    // control: 1 start (switches as they are), 2 pause/resume, 3 stop, 4 transcription only, 5 plus screens, 6 plus screens and summary, 7 toggle screens.
    // available tells whether a command can be used right now; screensOn is the state of the Screens switch (the check mark of "Toggle Screens").
    internal TrayController(Window owner,Action show,Action quit,Action<int>? control=null,Func<int,bool>? available=null,Func<bool>? screensOn=null){
        // 0.12.9.16: the tray shows the icon of the chosen scheme (A blue/orange by default), like the window and the taskbar.
        using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/assets/"+TrayIconFile(AppTheme.Scheme))).Stream;
        using var original=new Drawing.Icon(stream,32,32);image=(Drawing.Icon)original.Clone();
        var open=new Forms.ToolStripMenuItem("Open tka-Scribe");open.Click+=(_,_)=>owner.Dispatcher.BeginInvoke(show);
        var exit=new Forms.ToolStripMenuItem("Fully quit application"){ToolTipText="Finish saving and fully quit. Closing through X only minimizes to tray."};exit.Click+=(_,_)=>owner.Dispatcher.BeginInvoke(quit);
        state=new Forms.ToolStripMenuItem("Ready"){Enabled=false};menu=new(){ShowImageMargin=false,ShowCheckMargin=true,DropShadowEnabled=false};menu.Items.Add(open);menu.Items.Add(state);menu.Items.Add(new Forms.ToolStripSeparator());
        var recording=new List<(Forms.ToolStripMenuItem Item,int Command)>();
        if(control!=null)foreach(var (label,command) in new[]{("Start recording",4),("Start recording with Screens",5),("Start recording with Screens and Summary",6),("Toggle Screens",7),("Pause / resume",2),("Stop recording",3)}){var item=new Forms.ToolStripMenuItem(label);int id=command;item.Click+=(_,_)=>owner.Dispatcher.BeginInvoke(()=>control(id));recording.Add((item,command));menu.Items.Add(item);if(command is 6 or 7)menu.Items.Add(new Forms.ToolStripSeparator());}
        if(recording.Count>0)menu.Items.Add(new Forms.ToolStripSeparator());
        // 8: the dictation history window.
        if(control!=null){var history=new Forms.ToolStripMenuItem("Dictation History …");history.Click+=(_,_)=>owner.Dispatcher.BeginInvoke(()=>control(8));menu.Items.Add(history);menu.Items.Add(new Forms.ToolStripSeparator());}
        menu.Opening+=(_,_)=>{foreach(var (item,command) in recording){if(available!=null)item.Enabled=available(command);if(command==7)item.Checked=screensOn?.Invoke()??false;}};
        menu.Items.Add(exit);
        menu.Opening+=(_,_)=>{Drawing.Color background=Color(owner,"Card"),foreground=Color(owner,"Ink"),hover=Color(owner,"Control"),line=Color(owner,"Line");menu.BackColor=background;menu.ForeColor=foreground;foreach(Forms.ToolStripItem item in menu.Items){item.ForeColor=foreground;item.BackColor=background;}menu.Renderer=new Forms.ToolStripProfessionalRenderer(new FlatColors(background,hover,line)){RoundedEdges=false};};
        icon=new(){Icon=image,Text="tka-Scribe · Ready",ContextMenuStrip=menu,Visible=true};icon.DoubleClick+=(_,_)=>owner.Dispatcher.BeginInvoke(show);Translate();Localization.Changed+=Translate;
    }
    static Drawing.Color Color(Window window,string name){var color=((System.Windows.Media.SolidColorBrush)window.FindResource(name)).Color;return Drawing.Color.FromArgb(color.R,color.G,color.B);}
    // A dot in the accent colour at the lower right of the tray icon while a recording runs.
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr handle);
    Drawing.Icon? dotted;
    internal void Recording(bool on,Drawing.Color color){
        if(disposed)return;
        if(!on){icon.Icon=image;dotted?.Dispose();dotted=null;return;}
        using var bitmap=image.ToBitmap();
        using(var g=Drawing.Graphics.FromImage(bitmap)){g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;float s=bitmap.Width;var area=new Drawing.RectangleF(s*.5f,s*.5f,s*.46f,s*.46f);using var brush=new Drawing.SolidBrush(color);using var pen=new Drawing.Pen(Drawing.Color.White,s*.07f);g.FillEllipse(brush,area);g.DrawEllipse(pen,area);}
        IntPtr handle=bitmap.GetHicon();using var created=Drawing.Icon.FromHandle(handle);var copy=(Drawing.Icon)created.Clone();DestroyIcon(handle);icon.Icon=copy;dotted?.Dispose();dotted=copy;
    }
    // While a dictation runs the whole tray icon is shown in the focus colour (bitmap from Iconography.Logo(dictating:true)); null restores it.
    Drawing.Icon? dictating;
    internal bool Dictating=>dictating!=null;
    internal void ShowDictation(System.Windows.Media.Imaging.BitmapSource? picture){
        if(disposed)return;
        if(picture==null){icon.Icon=dotted??image;dictating?.Dispose();dictating=null;return;}
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));using var memory=new MemoryStream();encoder.Save(memory);memory.Position=0;
        using var bitmap=new Drawing.Bitmap(memory);IntPtr handle=bitmap.GetHicon();using var created=Drawing.Icon.FromHandle(handle);var copy=(Drawing.Icon)created.Clone();DestroyIcon(handle);icon.Icon=copy;dictating?.Dispose();dictating=copy;
    }
    internal void Status(string text){if(disposed||lastStatus==text)return;lastStatus=text;state.Tag=text;Translate();}
    internal static string TrayIconFile(string scheme,bool? dark=null)=>AppTheme.LogoFile(scheme,dark??AppTheme.TaskbarDark)+".ico";
    public void Dispose(){if(disposed)return;disposed=true;Localization.Changed-=Translate;icon.Visible=false;icon.Dispose();menu.Dispose();image.Dispose();dotted?.Dispose();}
    sealed class FlatColors(Drawing.Color surface,Drawing.Color hover,Drawing.Color line):Forms.ProfessionalColorTable
    {
        public override Drawing.Color ToolStripDropDownBackground=>surface;public override Drawing.Color ImageMarginGradientBegin=>surface;public override Drawing.Color ImageMarginGradientMiddle=>surface;public override Drawing.Color ImageMarginGradientEnd=>surface;
        public override Drawing.Color MenuItemSelected=>hover;public override Drawing.Color MenuItemSelectedGradientBegin=>hover;public override Drawing.Color MenuItemSelectedGradientEnd=>hover;public override Drawing.Color MenuItemPressedGradientBegin=>hover;public override Drawing.Color MenuItemPressedGradientMiddle=>hover;public override Drawing.Color MenuItemPressedGradientEnd=>hover;public override Drawing.Color MenuItemBorder=>line;public override Drawing.Color MenuBorder=>line;public override Drawing.Color SeparatorDark=>line;public override Drawing.Color SeparatorLight=>line;
    }
}
