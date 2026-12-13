param([switch]$Download,[ValidateSet('parakeet-ultra','summary-balanced','summary-medium','summary-fast','summary-high','summary-bonsai25','nemotron','parakeet','summary','whisper','whisper-base','qwen3-asr','qwen3-asr-mmproj','cohere-2','translategemma-4b','translategemma-12b','whisper-vad','speaker')][string]$Model='parakeet-ultra')
$ErrorActionPreference='Stop'
$base=if(Test-Path "$PSScriptRoot/models/manifest.json"){$PSScriptRoot}else{(Resolve-Path "$PSScriptRoot/..").Path}
$manifest=if($Model -eq 'nemotron'){'manifest.json'}else{"$Model.manifest.json"}
$m=Get-Content "$base/models/$manifest" -Raw|ConvertFrom-Json
$free=([System.IO.DriveInfo]::new([System.IO.Path]::GetPathRoot($base))).AvailableFreeSpace
Write-Host "Model: $($m.repository) / $($m.quantization)"
Write-Host "Download: $($m.bytes) bytes; required free space: $($m.bytes + 104857600) bytes; available: $free bytes"
if(!$Download){Write-Host 'Run again with -Download to download. Cancel: Ctrl+C; rerunning resumes the download.';exit 0}
if($free -lt $m.bytes+104857600){throw 'Insufficient free space'}
$target=Join-Path "$base/models" $m.file
if(Test-Path $target){if((Get-FileHash $target).Hash.ToLower() -eq $m.sha256){Write-Host 'Model present and verified';exit 0};throw 'Existing model is damaged'}
& curl.exe -L --fail --retry 3 -C - -o "$target.partial" $m.url
if($LASTEXITCODE -ne 0){throw 'Download interrupted; retain .partial to resume'}
if((Get-FileHash "$target.partial" -Algorithm SHA256).Hash.ToLower() -ne $m.sha256){throw 'Checksum mismatch; file not activated'}
Move-Item -LiteralPath "$target.partial" -Destination $target


