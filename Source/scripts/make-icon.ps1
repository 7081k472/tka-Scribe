$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){
 & "$env:WINDIR/System32/WindowsPowerShell/v1.0/powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath
 if($LASTEXITCODE -ne 0){throw 'Icon generation failed'}
 return
}
$output=Join-Path $PSScriptRoot '../src/assets'
New-Item -ItemType Directory -Force $output|Out-Null
Add-Type -AssemblyName PresentationCore,WindowsBase,PresentationFramework,System.Xml.Linq
Add-Type -ReferencedAssemblies PresentationCore,WindowsBase,System.Xaml,System.Xml.Linq,System.Xml -TypeDefinition @'
using System;
using System.IO;
using System.Xml.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
public static class LiveIcon {
 static double N(XElement e,string name){return double.Parse((string)e.Attribute(name)??"0",CultureInfo.InvariantCulture);}
 static Brush B(XElement e,string name){return new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)e.Attribute(name)));}
 public static void Write(string svg,string path) {
  var document=XDocument.Load(svg);int[] sizes={16,20,24,32,40,48,64,128,256};byte[][] images=new byte[sizes.Length][];
  for(int j=0;j<sizes.Length;j++) {
   var v=new DrawingVisual();using(var d=v.RenderOpen()) {
    d.PushTransform(new ScaleTransform(sizes[j]/256.0,sizes[j]/256.0));
    foreach(var e in document.Root.Elements()){
     var pen=e.Attribute("stroke")==null?null:new Pen(B(e,"stroke"),N(e,"stroke-width"));
     if(e.Name.LocalName=="rect")d.DrawRoundedRectangle(B(e,"fill"),pen,new Rect(N(e,"x"),N(e,"y"),N(e,"width"),N(e,"height")),N(e,"rx"),N(e,"rx"));
     else if(e.Name.LocalName=="circle")d.DrawEllipse(B(e,"fill"),pen,new Point(N(e,"cx"),N(e,"cy")),N(e,"r"),N(e,"r"));
    }
    d.Pop();
   }
   var bitmap=new RenderTargetBitmap(sizes[j],sizes[j],96,96,PixelFormats.Pbgra32);bitmap.Render(v);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var m=new MemoryStream()){png.Save(m);images[j]=m.ToArray();}
  }
  using(var w=new BinaryWriter(File.Create(path))){w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);int offset=6+sizes.Length*16;
   for(int j=0;j<sizes.Length;j++){w.Write((byte)(sizes[j]==256?0:sizes[j]));w.Write((byte)(sizes[j]==256?0:sizes[j]));w.Write((byte)0);w.Write((byte)0);w.Write((short)1);w.Write((short)32);w.Write(images[j].Length);w.Write(offset);offset+=images[j].Length;}
   foreach(var image in images)w.Write(image);
  }
 }
}
'@
[LiveIcon]::Write([IO.Path]::GetFullPath((Join-Path $output 'tka-Scribe.svg')),[IO.Path]::GetFullPath((Join-Path $output 'tka-Scribe.ico')))
# Ink (scheme A of the design spec 1.9.0) has a light, a dark and a static version, because ink is only visible on the opposite surface.
foreach($ink in 'tka-Scribe-ink','tka-Scribe-ink-dark','tka-Scribe-ink-static'){[LiveIcon]::Write([IO.Path]::GetFullPath((Join-Path $output "$ink.svg")),[IO.Path]::GetFullPath((Join-Path $output "$ink.ico")))}
[LiveIcon]::Write([IO.Path]::GetFullPath((Join-Path $output 'tka-Scribe-classic.svg')),[IO.Path]::GetFullPath((Join-Path $output 'tka-Scribe-classic.ico')))

