using System.Runtime.InteropServices;
namespace TkaScribe;

internal sealed record VulkanDevice(int Index,string Name,uint Driver,uint Vendor,uint Device,bool Separate=false);
internal static class VulkanDevices
{
    [StructLayout(LayoutKind.Sequential)]struct InstanceInfo{public int Type;public IntPtr Next;public uint Flags;public IntPtr App;public uint LayerCount;public IntPtr Layers;public uint ExtensionCount;public IntPtr Extensions;}
    [DllImport("vulkan-1",CallingConvention=CallingConvention.Winapi)]static extern int vkCreateInstance(ref InstanceInfo info,IntPtr allocator,out IntPtr instance);
    [DllImport("vulkan-1",CallingConvention=CallingConvention.Winapi)]static extern int vkEnumeratePhysicalDevices(IntPtr instance,ref uint count,IntPtr devices);
    [DllImport("vulkan-1",CallingConvention=CallingConvention.Winapi)]static extern void vkGetPhysicalDeviceProperties(IntPtr device,IntPtr properties);
    [DllImport("vulkan-1",CallingConvention=CallingConvention.Winapi)]static extern void vkDestroyInstance(IntPtr instance,IntPtr allocator);
    internal static IReadOnlyList<VulkanDevice> Read(){
        var found=new List<VulkanDevice>();IntPtr instance=IntPtr.Zero,devices=IntPtr.Zero,properties=IntPtr.Zero;
        try{
            var info=new InstanceInfo{Type=1};if(vkCreateInstance(ref info,IntPtr.Zero,out instance)!=0)return found;
            uint count=0;if(vkEnumeratePhysicalDevices(instance,ref count,IntPtr.Zero)!=0||count==0||count>64)return found;
            devices=Marshal.AllocHGlobal((int)count*IntPtr.Size);properties=Marshal.AllocHGlobal(4096);
            if(vkEnumeratePhysicalDevices(instance,ref count,devices)!=0)return found;
            for(int i=0;i<count;i++){
                vkGetPhysicalDeviceProperties(Marshal.ReadIntPtr(devices,i*IntPtr.Size),properties);
                int type=Marshal.ReadInt32(properties,16);if(type is not (1 or 2))continue;
                var device=new VulkanDevice(i,Marshal.PtrToStringUTF8(properties+20)??"GPU",(uint)Marshal.ReadInt32(properties,4),(uint)Marshal.ReadInt32(properties,8),(uint)Marshal.ReadInt32(properties,12),type==2);
                if(!found.Any(d=>d.Name==device.Name&&d.Vendor==device.Vendor&&d.Device==device.Device&&d.Driver==device.Driver))found.Add(device);
            }
        }catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){}
        finally{if(properties!=IntPtr.Zero)Marshal.FreeHGlobal(properties);if(devices!=IntPtr.Zero)Marshal.FreeHGlobal(devices);if(instance!=IntPtr.Zero)vkDestroyInstance(instance,IntPtr.Zero);}
        return found;
    }
}
