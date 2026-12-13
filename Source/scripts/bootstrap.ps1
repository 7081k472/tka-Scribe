param([switch]$Download)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$lock=Get-Content "$root/dependencies.lock.json" -Raw|ConvertFrom-Json
Write-Host 'Entwicklerwerkzeuge: .NET-SDK etwa 287 MiB; NVIDIA-CPU-Release etwa 5,3 MiB. Rund 1 GiB freier Platz für Entpacken/Build erforderlich. Kein Admininstaller.'
if(!$Download){Write-Host 'Mit -Download herunterladen. Modellgewichte separat über download-model.ps1.';exit 0}
New-Item -ItemType Directory -Force "$root/.tools","$root/runtime" | Out-Null
function Fetch($url,$path,$hash,$algorithm){
 if(!(Test-Path $path)) {& curl.exe -L --fail --retry 3 -o "$path.partial" $url;if($LASTEXITCODE -ne 0){throw "Download: $url"};Move-Item -LiteralPath "$path.partial" -Destination $path}
 if((Get-FileHash $path -Algorithm $algorithm).Hash.ToLower() -ne $hash){throw "Prüfsumme falsch: $path"}
}
Fetch $lock.sdk.url "$root/.tools/sdk.zip" $lock.sdk.sha512 SHA512
Fetch $lock.runtime.url "$root/runtime/nemo.zip" $lock.runtime.sha256 SHA256
Fetch $lock.summaryRuntime.url "$root/runtime/llama.zip" $lock.summaryRuntime.sha256 SHA256
Fetch $lock.summaryVulkanRuntime.url "$root/runtime/llama-vulkan.zip" $lock.summaryVulkanRuntime.sha256 SHA256
Fetch $lock.asrVulkanRuntime.url "$root/runtime/nemo-vulkan.zip" $lock.asrVulkanRuntime.sha256 SHA256
Fetch $lock.transcribeRuntime.url "$root/runtime/transcribe.tar.gz" $lock.transcribeRuntime.sha256 SHA256
New-Item -ItemType Directory -Force "$root/runtime/ocr" | Out-Null
foreach($model in $lock.ocrModels.files){Fetch $model.url "$root/runtime/ocr/$($model.name)" $model.sha256 SHA256}
Fetch $lock.videoRuntime.url "$root/runtime/ffmpeg.zip" $lock.videoRuntime.sha256 SHA256
Expand-Archive "$root/.tools/sdk.zip" "$root/.tools/dotnet" -Force
Expand-Archive "$root/runtime/nemo.zip" "$root/runtime/nemo" -Force
if(!(Test-Path "$root/runtime/nemo-vulkan")){Expand-Archive "$root/runtime/nemo-vulkan.zip" "$root/runtime/nemo-vulkan" -Force}
Expand-Archive "$root/runtime/llama.zip" "$root/runtime/llama" -Force
Expand-Archive "$root/runtime/llama-vulkan.zip" "$root/runtime/llama-vulkan" -Force
Expand-Archive "$root/runtime/ffmpeg.zip" "$root/runtime/ffmpeg" -Force
New-Item -ItemType Directory -Force "$root/runtime/transcribe"|Out-Null;& "$env:WINDIR/System32/tar.exe" -xzf "$root/runtime/transcribe.tar.gz" -C "$root/runtime/transcribe";if($LASTEXITCODE -ne 0){throw 'transcribe.cpp extraction failed'}
# Only ffmpeg.exe, its license and README are used; drop the player, probe and documentation to keep the offline source set small.
Get-ChildItem "$root/runtime/ffmpeg" -Directory|ForEach-Object{Remove-Item "$($_.FullName)/bin/ffplay.exe","$($_.FullName)/bin/ffprobe.exe","$($_.FullName)/doc","$($_.FullName)/presets" -Recurse -Force -ErrorAction SilentlyContinue}
$env:DOTNET_CLI_HOME="$root/.tools/home";$env:NUGET_PACKAGES="$root/.tools/packages";$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
& "$root/.tools/dotnet/dotnet.exe" restore "$root/src/TkaScribe.csproj" -r win-x64 -p:SelfContained=true --locked-mode
if($LASTEXITCODE -ne 0){throw 'Restore fehlgeschlagen'}

