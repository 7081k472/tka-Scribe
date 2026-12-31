param([Parameter(Mandatory=$true)][string]$Program,[string[]]$Folders=@('','Whisper','WhisperVulkan','Summary','AsrVulkan','Transcribe','TinyAsr','Video'))
# Import check for every native executable and DLL in the application folders: each imported DLL must be next to the importing
# file, a Windows system file (api-ms-win-*, ext-ms-*, or present in System32) or the optional Vulkan loader. A missing dependency
# would only show up on a PC that lacks it, so the import tables are read here with the pinned llvm-mingw toolchain.
$ErrorActionPreference='Stop'
$program=[IO.Path]::GetFullPath($Program)
$objdump=Get-ChildItem (Join-Path $PSScriptRoot '../.tools') -Directory -Filter 'llvm-mingw-*' -ErrorAction SilentlyContinue|ForEach-Object{Join-Path $_.FullName 'bin/llvm-objdump.exe'}|Where-Object{Test-Path $_}|Select-Object -First 1
if(!$objdump){throw 'llvm-objdump is required for the import check (Source/.tools/llvm-mingw-*)'}
$system32=Join-Path $env:WINDIR 'System32';$optional=@('vulkan-1.dll')
$checked=0;$missing=New-Object System.Collections.Generic.List[string]
foreach($folder in $Folders){
 $directory=if($folder){Join-Path $program $folder}else{$program}
 if(!(Test-Path -LiteralPath $directory -PathType Container)){continue}
 $local=@{};foreach($file in Get-ChildItem -LiteralPath $directory -File){$local[$file.Name.ToLowerInvariant()]=1}
 foreach($binary in Get-ChildItem -LiteralPath $directory -File|Where-Object{$_.Extension -in '.exe','.dll'}){
  $checked++
  $imports=@(& $objdump -p $binary.FullName|ForEach-Object{if($_ -cmatch '^\s*DLL Name:\s*(\S+)'){$Matches[1]}}|Sort-Object -Unique)
  foreach($import in $imports){
   $name=$import.ToLowerInvariant()
   if($local.ContainsKey($name)){continue}
   if($name -like 'api-ms-win-*' -or $name -like 'ext-ms-*'){continue}
   if(Test-Path -LiteralPath (Join-Path $system32 $import)){continue}
   if($optional -contains $name){continue}
   $relative=if($folder){"$folder/$($binary.Name)"}else{$binary.Name}
   $missing.Add("$relative imports $import")
  }
 }
}
if($missing.Count -gt 0){throw ("Unresolved native imports:`n"+($missing -join "`n"))}
Write-Host "PASS: import tables of $checked native files resolve to the same folder, Windows or the optional Vulkan loader"
