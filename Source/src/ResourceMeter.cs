using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TkaScribe;

// Windows counters for the small load display: processor, graphics engines, disk transfer and memory. Nothing is stored or sent.
internal sealed class HardwareSampler : IDisposable
{
    IntPtr query,gpuCounter,readCounter,writeCounter;(ulong Idle,ulong Kernel,ulong User)? previous;
    public HardwareSampler(){
        try{
            if(PdhOpenQueryW(null,UIntPtr.Zero,out query)==0){
                PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",UIntPtr.Zero,out gpuCounter);
                PdhAddEnglishCounterW(query,@"\PhysicalDisk(_Total)\Disk Read Bytes/sec",UIntPtr.Zero,out readCounter);
                PdhAddEnglishCounterW(query,@"\PhysicalDisk(_Total)\Disk Write Bytes/sec",UIntPtr.Zero,out writeCounter);
                PdhCollectQueryData(query);
            }
        }catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException){gpuCounter=readCounter=writeCounter=IntPtr.Zero;}
    }
    internal sealed record Sample(double? Cpu,double? Gpu,double? DiskMiBPerSecond,double? Memory,double? MemoryUsedGiB,double? MemoryTotalGiB);
    public Sample Read(){
        double? cpu=null;
        if(GetSystemTimes(out var idle,out var kernel,out var user)){
            if(previous is {} old)cpu=CpuUsage(old.Idle,old.Kernel,old.User,idle.Value,kernel.Value,user.Value);
            previous=(idle.Value,kernel.Value,user.Value);
        }
        bool ready=query!=IntPtr.Zero&&PdhCollectQueryData(query)==0;double? disk=null;
        if(ready&&Counter(readCounter) is {} read&&Counter(writeCounter) is {} write)disk=(read+write)/1048576d;
        var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};double? load=null,used=null,total=null;
        if(GlobalMemoryStatusEx(ref memory)){load=memory.MemoryLoad;total=memory.TotalPhysical/1073741824d;used=(memory.TotalPhysical-memory.AvailablePhysical)/1073741824d;}
        return new(cpu,ready?Gpu():null,disk,load,used,total);
    }
    internal static double? CpuUsage(ulong oldIdle,ulong oldKernel,ulong oldUser,ulong idle,ulong kernel,ulong user){
        if(idle<oldIdle||kernel<oldKernel||user<oldUser)return null;
        double total=(double)(kernel-oldKernel)+(user-oldUser);return total>0?Math.Clamp(100*(1-(idle-oldIdle)/total),0,100):null;
    }
    // Counters are per process and physical engine: processes on the same engine are added, the busiest engine is shown.
    internal static double? GpuUsage(IEnumerable<(string Instance,double Percent)> counters){
        var engines=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        foreach(var (instance,percent) in counters){
            if(!double.IsFinite(percent)||percent<0)continue;var engine=Regex.Match(instance,@"luid_0x[0-9a-f]+_0x[0-9a-f]+_phys_\d+_eng_\d+",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(engine.Success)engines[engine.Value]=engines.GetValueOrDefault(engine.Value)+percent;
        }
        return engines.Count>0?Math.Clamp(engines.Values.Max(),0,100):null;
    }
    double? Gpu(){
        if(gpuCounter==IntPtr.Zero)return null;uint bytes=0,count=0;
        if(PdhGetFormattedCounterArrayW(gpuCounter,0x8200,ref bytes,out count,IntPtr.Zero)!=0x800007D2||bytes==0||bytes>64*1024*1024)return null;
        var buffer=Marshal.AllocHGlobal((int)bytes);
        try{
            if(PdhGetFormattedCounterArrayW(gpuCounter,0x8200,ref bytes,out count,buffer)!=0)return null;
            int stride=Marshal.SizeOf<CounterItem>();if((long)count*stride>bytes)return null;var values=new List<(string,double)>();
            for(int i=0;i<count;i++){var item=Marshal.PtrToStructure<CounterItem>(IntPtr.Add(buffer,i*stride));if(item.Value.Status<=1&&item.Name!=IntPtr.Zero)values.Add((Marshal.PtrToStringUni(item.Name)??"",item.Value.Number));}
            return GpuUsage(values);
        }finally{Marshal.FreeHGlobal(buffer);}
    }
    static double? Counter(IntPtr counter){
        if(counter==IntPtr.Zero||PdhGetFormattedCounterValue(counter,0x8200,out _,out var value)!=0||value.Status>1||!double.IsFinite(value.Number)||value.Number<0)return null;
        return value.Number;
    }
    public void Dispose(){if(query!=IntPtr.Zero){PdhCloseQuery(query);query=gpuCounter=readCounter=writeCounter=IntPtr.Zero;}}
    [StructLayout(LayoutKind.Sequential)]struct FileTime{public uint Low,High;public ulong Value=>((ulong)High<<32)|Low;}
    [StructLayout(LayoutKind.Explicit,Size=16)]struct CounterValue{[FieldOffset(0)]public uint Status;[FieldOffset(8)]public double Number;}
    [StructLayout(LayoutKind.Sequential)]struct CounterItem{public IntPtr Name;public CounterValue Value;}
    [StructLayout(LayoutKind.Sequential)]struct MemoryStatus{public uint Length,MemoryLoad;public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;}
    [DllImport("kernel32.dll")][return:MarshalAs(UnmanagedType.Bool)]static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
    [DllImport("kernel32.dll")][return:MarshalAs(UnmanagedType.Bool)]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint PdhOpenQueryW(string? source,UIntPtr userData,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint PdhAddEnglishCounterW(IntPtr query,string path,UIntPtr userData,out IntPtr counter);
    [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll",ExactSpelling=true)]static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint size,out uint count,IntPtr buffer);
    [DllImport("pdh.dll")]static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,out uint type,out CounterValue value);
    [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr query);
}

// Four tiny curves (last minute): CPU, GPU, disk transfer (SSD) and memory (RAM). Sampled once a second while visible.
// 0.12.9.3 (user decision 2026-12-06, load display variant A): one line per value "CPU ~curve~ 12 %" in the UI font, shown as a tinted tool
// group at the right end of the model chip row; Compact leaves out the curves when the row is short of room.
internal sealed class ResourceMeter : FrameworkElement
{
    readonly List<HardwareSampler.Sample> history=new();readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};HardwareSampler? sampler;
    internal const int Points=60;
    // 0.12.9.7 (user request 2026-12-06): the value follows the curve closely (left-aligned, 3 apart, narrow space before %), 10 between values.
    internal const double LabelWidth=25,CurveWidth=28,CurveGap=3,ValueWidth=29,Gap=10;
    internal static double WidthFor(bool compact)=>4*(LabelWidth+(compact?0:CurveWidth+CurveGap)+ValueWidth)+3*Gap;
    bool compact;
    internal bool Compact {get=>compact;set{compact=value;Width=WidthFor(value);InvalidateVisual();}}
    public ResourceMeter(){
        Width=WidthFor(false);Height=18;
        timer.Tick+=(_,_)=>Tick();
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Start();else Stop();};
        Unloaded+=(_,_)=>Stop();
    }
    internal int Count=>history.Count;
    void Start(){if(timer.IsEnabled)return;try{sampler??=new();}catch(Exception){sampler=null;}timer.Start();}
    void Stop(){timer.Stop();sampler?.Dispose();sampler=null;}
    void Tick(){try{if(sampler!=null)Add(sampler.Read());}catch(Exception){Add(new(null,null,null,null,null,null));}}
    internal void Add(HardwareSampler.Sample sample){
        history.Add(sample);if(history.Count>Points)history.RemoveAt(0);
        string Pct(double? v)=>v.HasValue?v.Value.ToString("F0",CultureInfo.CurrentCulture)+" %":"—";
        ToolTip="Load of this PC, last minute (CPU and GPU: busiest engine; SSD: all disk transfer; RAM: memory in use) · click opens Task Manager\nCPU "+Pct(sample.Cpu)+" · GPU "+Pct(sample.Gpu)+"\nSSD "+(sample.DiskMiBPerSecond.HasValue?sample.DiskMiBPerSecond.Value.ToString("F1",CultureInfo.CurrentCulture)+" MiB/s":"—")+"\nRAM "+Pct(sample.Memory)+(sample.MemoryUsedGiB.HasValue?$" ({sample.MemoryUsedGiB:F1} of {sample.MemoryTotalGiB:F1} GB)":"");
        System.Windows.Automation.AutomationProperties.SetName(this,"CPU "+Pct(sample.Cpu)+"; GPU "+Pct(sample.Gpu)+"; SSD "+(sample.DiskMiBPerSecond.HasValue?sample.DiskMiBPerSecond.Value.ToString("F1",CultureInfo.CurrentCulture)+" MiB per second":"unknown")+"; RAM "+Pct(sample.Memory));
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        var ink=TryFindResource("Secondary") as Brush??MainWindow.Muted;var label=TryFindResource("Muted") as Brush??MainWindow.Muted;var baseline=new Pen(TryFindResource("Line") as Brush??MainWindow.Line,.75);var stroke=new Pen(ink,1.2){LineJoin=PenLineJoin.Round};
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;var face=new Typeface(AppTheme.UiFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);var strong=new Typeface(AppTheme.UiFont,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        var last=history.Count==0?new HardwareSampler.Sample(null,null,null,null,null,null):history[^1];
        double diskScale=Math.Max(10,history.Select(h=>h.DiskMiBPerSecond??0).DefaultIfEmpty(0).Max());
        string[] names=["CPU","GPU","SSD","RAM"];double slot=LabelWidth+(compact?0:CurveWidth+CurveGap)+ValueWidth;
        FormattedText Text(string s,Typeface f,Brush b){return new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,f,11.5,b,dpi);}
        for(int series=0;series<4;series++){
            double left=series*(slot+Gap);double? current=series switch{0=>last.Cpu,1=>last.Gpu,2=>last.DiskMiBPerSecond,_=>last.Memory};
            string value=current.HasValue?series==2?(current.Value>=100?current.Value.ToString("F0",CultureInfo.CurrentCulture):current.Value.ToString("F1",CultureInfo.CurrentCulture)):current.Value.ToString("F0",CultureInfo.CurrentCulture)+"\u202F%":"—";
            var name=Text(names[series],face,label);dc.DrawText(name,new Point(left,(Height-name.Height)/2));
            var number=Text(value,strong,ink);dc.DrawText(number,new Point(left+slot-ValueWidth,(Height-number.Height)/2));
            if(compact)continue;
            double x0=left+LabelWidth,bottom=Height-3,span=Height-6;
            dc.DrawLine(baseline,new Point(x0,bottom+.5),new Point(x0+CurveWidth,bottom+.5));
            var figure=new StreamGeometry();using(var g=figure.Open()){bool open=false;
                for(int i=0;i<history.Count;i++){
                    double? v=series switch{0=>history[i].Cpu,1=>history[i].Gpu,2=>history[i].DiskMiBPerSecond,_=>history[i].Memory};
                    if(!v.HasValue){open=false;continue;}
                    double scale=series==2?diskScale:100;var point=new Point(x0+CurveWidth*(Points-history.Count+i)/(Points-1d),bottom-span*Math.Clamp(v.Value/scale,0,1));
                    if(!open){g.BeginFigure(point,false,false);open=true;}else g.LineTo(point,true,true);
                }}
            figure.Freeze();dc.DrawGeometry(null,stroke,figure);
        }
    }
}
