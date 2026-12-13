param([Parameter(Mandatory=$true)][string]$Portable)
$ErrorActionPreference='Stop'
$program=Join-Path ([IO.Path]::GetFullPath($Portable)) 'Program'
# VC14 is not guaranteed to be installed on a fresh Windows PC. Each native
# executable must find these redistributables in its own application directory.
foreach($folder in 'Whisper','Summary','Transcribe'){
 foreach($name in 'msvcp140.dll','msvcp140_1.dll','msvcp140_2.dll','msvcp140_atomic_wait.dll','msvcp140_codecvt_ids.dll','vcruntime140.dll','vcruntime140_1.dll','concrt140.dll','vcomp140.dll'){
  $reference=Join-Path $program $name;$candidate=Join-Path (Join-Path $program $folder) $name
  if(!(Test-Path -LiteralPath $candidate -PathType Leaf)){throw "Missing app-local VC runtime: $folder/$name"}
  if((Get-FileHash -LiteralPath $reference).Hash -ne (Get-FileHash -LiteralPath $candidate).Hash){throw "VC runtime differs from the pinned redistribution: $folder/$name"}
 }
}
Write-Host 'PASS: Whisper and Summary have the complete pinned app-local VC14 redistributables'
& "$PSScriptRoot/test-native-imports.ps1" -Program $program
