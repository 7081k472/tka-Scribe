# 0.12.9.16 (user request 2026-12-07): the EXE files carry both programme icons. The default (first icon group, 32512, written by the
# compiler from ApplicationIcon / /win32icon) is scheme A · blue/orange; scheme B · petrol/amber is added here as the second group 32513,
# so Windows offers it under shortcut Properties › Change Icon. Only Windows' own resource API is used (works offline).
param([Parameter(Mandatory)][string[]]$Exe,[Parameter(Mandatory)][string]$Icon,[int]$Group=32513,[int]$FirstId=101)
$ErrorActionPreference='Stop'
if(-not ('TkaIconResources' -as [type])){
Add-Type -TypeDefinition @'
using System;using System.IO;using System.Runtime.InteropServices;
public static class TkaIconResources{
    [DllImport("kernel32",SetLastError=true,CharSet=CharSet.Unicode)]static extern IntPtr BeginUpdateResource(string file,bool deleteExisting);
    [DllImport("kernel32",SetLastError=true)]static extern bool UpdateResource(IntPtr update,IntPtr type,IntPtr name,ushort language,byte[] data,uint size);
    [DllImport("kernel32",SetLastError=true)]static extern bool EndUpdateResource(IntPtr update,bool discard);
    public static int Add(string exe,string ico,int group,int firstId){
        byte[] file=File.ReadAllBytes(ico);
        if(BitConverter.ToUInt16(file,0)!=0||BitConverter.ToUInt16(file,2)!=1)throw new InvalidDataException("not an icon file: "+ico);
        int count=BitConverter.ToUInt16(file,4);var dir=new MemoryStream();var w=new BinaryWriter(dir);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)count);
        IntPtr h=BeginUpdateResource(exe,false);if(h==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        try{
            for(int i=0;i<count;i++){
                int e=6+16*i;int size=BitConverter.ToInt32(file,e+8),offset=BitConverter.ToInt32(file,e+12);var image=new byte[size];Array.Copy(file,offset,image,0,size);
                if(!UpdateResource(h,(IntPtr)3,(IntPtr)(firstId+i),0,image,(uint)size))throw new System.ComponentModel.Win32Exception();
                w.Write(file,e,12);w.Write((ushort)(firstId+i)); // width, height, colours, reserved, planes, bit count, bytes, then the resource id
            }
            w.Flush();var bytes=dir.ToArray();
            if(!UpdateResource(h,(IntPtr)14,(IntPtr)group,0,bytes,(uint)bytes.Length))throw new System.ComponentModel.Win32Exception();
        }catch{EndUpdateResource(h,true);throw;}
        if(!EndUpdateResource(h,false))throw new System.ComponentModel.Win32Exception();
        return count;
    }
}
'@
}
foreach($file in $Exe){$n=[TkaIconResources]::Add([IO.Path]::GetFullPath($file),[IO.Path]::GetFullPath($Icon),$Group,$FirstId);Write-Host "Icon variant added: $([IO.Path]::GetFileName($file)) group $Group ($n images)"}
