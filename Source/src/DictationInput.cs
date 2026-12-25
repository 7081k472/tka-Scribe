using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
namespace TkaScribe;

// Global shortcuts (RegisterHotKey on a message-only window), key state and pasting into the program that has the focus.
internal sealed class GlobalHotKeys : IDisposable
{
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UnregisterHotKey(IntPtr window,int id);
    const int WmHotKey=0x0312;const uint NoRepeat=0x4000;
    readonly HwndSource source;readonly Dictionary<int,Action> actions=new();readonly Dictionary<int,string> held=new();int next=1;static readonly List<GlobalHotKeys> all=new();
    // A shortcut this program holds itself is not "in use by another program".
    internal static bool Holds(Shortcut s){lock(all)return all.Any(k=>k.held.ContainsValue(s.ToString()));}
    internal GlobalHotKeys(){source=new HwndSource(new HwndSourceParameters("tka-Scribe hotkeys"){ParentWindow=new IntPtr(-3),Width=0,Height=0,WindowStyle=0});source.AddHook(Hook);lock(all)all.Add(this);}
    // Registers a shortcut; returns its id, or 0 when Windows refused it (another program uses the combination).
    internal int Register(Shortcut shortcut,Action action,bool repeat=false){
        int id=next++;uint mods=0;if(shortcut.Modifiers.HasFlag(ModifierKeys.Alt))mods|=1;if(shortcut.Modifiers.HasFlag(ModifierKeys.Control))mods|=2;if(shortcut.Modifiers.HasFlag(ModifierKeys.Shift))mods|=4;if(shortcut.Modifiers.HasFlag(ModifierKeys.Windows))mods|=8;
        if(!repeat)mods|=NoRepeat;
        if(!RegisterHotKey(source.Handle,id,mods,(uint)KeyInterop.VirtualKeyFromKey(shortcut.Key)))return 0;actions[id]=action;held[id]=shortcut.ToString();return id;
    }
    // A single key without modifiers (the digits and Esc while the prompt menu is open); 0 when refused.
    internal int RegisterKey(Key key,Action action){int id=next++;if(!RegisterHotKey(source.Handle,id,NoRepeat,(uint)KeyInterop.VirtualKeyFromKey(key)))return 0;actions[id]=action;return id;}
    internal void Unregister(int id){if(id!=0&&actions.Remove(id)){held.Remove(id);UnregisterHotKey(source.Handle,id);}}
    internal void Clear(){foreach(int id in actions.Keys.ToArray())Unregister(id);}
    IntPtr Hook(IntPtr window,int message,IntPtr w,IntPtr l,ref bool handled){if(message==WmHotKey&&actions.TryGetValue(w.ToInt32(),out var action)){handled=true;action();}return IntPtr.Zero;}
    public void Dispose(){Clear();lock(all)all.Remove(this);source.RemoveHook(Hook);source.Dispose();}
}
// Is a shortcut free? Duplicate (both dictation shortcuts the same), a known Windows shortcut, or registered system-wide by another program
// (RegisterHotKey refuses it). Shortcuts that only work inside one program (for example in Word) cannot be seen from outside.
internal static class ShortcutCheck
{
    internal enum Result{Free,Duplicate,Windows,InUse}
    static readonly string[] WindowsShortcuts=["Ctrl+Alt+Delete","Ctrl+Shift+Escape","Alt+Tab","Alt+F4","Alt+Escape","Ctrl+Escape","Alt+Space","Ctrl+Alt+Tab","Ctrl+Win+D","Ctrl+Win+F4","Ctrl+Win+Left","Ctrl+Win+Right","Ctrl+Win+Return","Ctrl+Win+O","Ctrl+Win+C","Ctrl+Win+S","Ctrl+Win+N","Ctrl+Win+V","Ctrl+Win+Q","Ctrl+Win+F","Ctrl+Shift+Win+B"];
    // Win with a key (and possibly Shift) is reserved by Windows for its own functions (Win+L locks, Win+H dictates, Win+Shift+S cuts, …).
    internal static bool IsWindows(Shortcut s)=>(s.Modifiers&~ModifierKeys.Shift)==ModifierKeys.Windows||WindowsShortcuts.Contains(s.ToString(),StringComparer.OrdinalIgnoreCase);
    // Tests replace the system-wide probe (the running app may hold the defaults).
    internal static Func<Shortcut,bool>? TakenForTest;
    internal static Result Of(Shortcut s,Shortcut? other){
        if(other!=null&&s==other)return Result.Duplicate;
        if(IsWindows(s))return Result.Windows;
        if(TakenForTest!=null)return TakenForTest(s)?Result.InUse:Result.Free;
        if(GlobalHotKeys.Holds(s))return Result.Free;
        try{using var probe=new GlobalHotKeys();return probe.Register(s,()=>{})==0?Result.InUse:Result.Free;}catch(Exception){return Result.Free;}
    }
    internal static string Text(Result r)=>r switch{Result.Duplicate=>"same as the other dictation shortcut",Result.Windows=>"Windows shortcut · choose another",Result.InUse=>"in use by another program",_=>"✓ free"};
}
internal static class KeyboardState
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal static bool Down(Key key)=>(GetAsyncKeyState(KeyInterop.VirtualKeyFromKey(key))&0x8000)!=0;
    internal static bool ModifiersDown=>new[]{Key.LeftCtrl,Key.RightCtrl,Key.LeftAlt,Key.RightAlt,Key.LeftShift,Key.RightShift,Key.LWin,Key.RWin}.Any(Down);
    // Waits until no modifier key is held any more (at most the given time), so a pasted Ctrl+V does not become Ctrl+Alt+V.
    internal static async Task ModifiersReleased(TimeSpan limit){var end=DateTime.UtcNow+limit;while(ModifiersDown&&DateTime.UtcNow<end)await Task.Delay(20);}
}
// Pastes text into the window that has the focus: the text goes to the clipboard, Ctrl+V is sent, and what was on the clipboard before comes back.
internal static class TextPaste
{
    [StructLayout(LayoutKind.Sequential)] struct Input{public uint Type;public KeyboardInput Ki;public long Padding;}
    [StructLayout(LayoutKind.Sequential)] struct KeyboardInput{public ushort Vk;public ushort Scan;public uint Flags;public uint Time;public IntPtr Extra;}
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    const uint KeyUp=2;
    // Tests replace the key presses.
    internal static Action? SendPasteKeys;
    internal static void SendCtrlV(){
        if(SendPasteKeys!=null){SendPasteKeys();return;}
        Input Key(ushort vk,bool up)=>new(){Type=1,Ki=new(){Vk=vk,Flags=up?KeyUp:0}};
        var inputs=new[]{Key(0x11,false),Key(0x56,false),Key(0x56,true),Key(0x11,true)};
        SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<Input>());
    }
    // Enter after the paste (0.12.4: "press Enter after pasting"); tests replace the key press.
    internal static Action? SendSubmitKeys;
    internal static void SendEnter(){
        if(SendSubmitKeys!=null){SendSubmitKeys();return;}
        Input Key(ushort vk,bool up)=>new(){Type=1,Ki=new(){Vk=vk,Flags=up?KeyUp:0}};
        var inputs=new[]{Key(0x0D,false),Key(0x0D,true)};
        SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<Input>());
    }
    // 0.12.9.3: up to about 1.5 s for a clipboard another program holds (was 0.3 s; a release run failed twice with the text not pasted).
    static bool SetClipboard(string text){for(int i=0;i<30;i++){try{AppClipboard.SetDataObject(text,true);return true;}catch(COMException){Thread.Sleep(50);}}return false;}
    static System.Windows.DataObject? Former(){for(int i=0;i<5;i++){try{return AppClipboard.Snapshot();}catch(COMException){Thread.Sleep(30);}}return null;}
    static void PutBack(System.Windows.DataObject former){for(int i=0;i<30;i++){try{AppClipboard.Restore(former);return;}catch(COMException){Thread.Sleep(50);}}}
    // Pastes and restores the clipboard; keepInClipboard leaves the text there (when the paste target is unknown). Returns false when the clipboard could not be used.
    internal static async Task<bool> Paste(string text,IntPtr target,bool restore=true,bool submit=false){
        var before=restore?Former():null;
        if(!SetClipboard(text))return false;
        await KeyboardState.ModifiersReleased(TimeSpan.FromSeconds(3));
        if(target!=IntPtr.Zero&&IsWindow(target)&&GetForegroundWindow()!=target){SetForegroundWindow(target);await Task.Delay(60);}
        SendCtrlV();
        if(submit){await Task.Delay(150);SendEnter();}
        if(before!=null){await Task.Delay(450);PutBack(before);}
        return true;
    }
    internal static bool Copy(string text)=>SetClipboard(text);
}
