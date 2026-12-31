# -WithoutLargeWeights (GitHub build, tka Build & Release Spec 5.8): the *.gguf weights are not bundled; the two GitHub downloads never
# contain them (the app offers them on the first start). The small bundled models (Silero VAD, speaker voice prints) stay.
param([string]$Destination,[string]$Dotnet="$PSScriptRoot/../.tools/dotnet/dotnet.exe",[switch]$SkipTests,[switch]$WithoutLargeWeights)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$workspace=if((Split-Path $root -Leaf) -eq 'Source'){Split-Path $root -Parent}else{$root}
$destination=if($Destination){[IO.Path]::GetFullPath($Destination)}else{Join-Path $workspace 'Portable'}
$program=Join-Path $destination 'Program'
$env:DOTNET_CLI_HOME="$root/.tools/home"
$env:NUGET_PACKAGES="$root/.tools/packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
New-Item -ItemType Directory -Force $program | Out-Null
& "$root/scripts/make-icon.ps1"
& $Dotnet restore "$root/src/TkaScribe.csproj" -r win-x64 -p:SelfContained=true -p:NuGetAudit=false --locked-mode --source "$root/.tools/packages"
if($LASTEXITCODE -ne 0){throw 'Offline restore failed'}
& $Dotnet publish "$root/src/TkaScribe.csproj" -c Release -r win-x64 --self-contained true -o $program --no-restore
if($LASTEXITCODE -ne 0){throw 'Publish failed'}
$csc="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
# The default scheme of the app (blue/orange) is the first icon of both EXE files; ink (static version) and petrol/amber follow as the second and third (add-icon-variant.ps1).
$icon=Join-Path $root 'src\assets\tka-Scribe-classic.ico'
$launcher=Join-Path $root 'launcher\Launcher.cs'
$output=Join-Path $destination 'tka-Scribe.exe'
& $csc /nologo /target:winexe /reference:System.Windows.Forms.dll /optimize+ /platform:x64 "/win32icon:$icon" "/out:$output" $launcher
if($LASTEXITCODE -ne 0){throw 'Launcher build failed'}
& "$root/scripts/add-icon-variant.ps1" -Exe $output,(Join-Path $program 'tka-Scribe.exe') -Icon (Join-Path $root 'src\assets\tka-Scribe-ink-static.ico')
& "$root/scripts/add-icon-variant.ps1" -Exe $output,(Join-Path $program 'tka-Scribe.exe') -Icon (Join-Path $root 'src\assets\tka-Scribe.ico') -Group 32514 -FirstId 201
$native="$root/runtime/nemo/nemo-speech-0.4.0-windows-x86_64-cpu"
# Since NeMo-Speech.cpp 0.3 the C library (nemo_speech_asr_c-3.dll since 0.4.0) imports the speech-LLM and llama DLLs; they must be present although they are not used.
Get-ChildItem "$native/bin/*.dll" | Where-Object Name -NotMatch 'nmt|tts' | Copy-Item -Destination $program -Force
New-Item -ItemType Directory -Force "$program/licenses","$program/docs","$destination/models","$destination/Transcripts" | Out-Null
Copy-Item "$native/share/licenses/*" "$program/licenses" -Recurse -Force
$summaryRuntime=Join-Path $root 'runtime/llama'
if(!(Test-Path "$summaryRuntime/llama-server.exe")){throw 'Restore the pinned summary CPU runtime with bootstrap.ps1 -Download.'}
New-Item -ItemType Directory -Force "$program/Summary" | Out-Null
Get-ChildItem $summaryRuntime -File | Where-Object {$_.Extension -eq '.dll' -and $_.Name -notmatch 'batched|bench|cli-impl|completion|fit-params|perplexity|quantize|imatrix|rpc'} | Copy-Item -Destination "$program/Summary" -Force
Copy-Item "$summaryRuntime/llama-server.exe","$summaryRuntime/LICENSE-LLVM-OpenMP" "$program/Summary" -Force
Copy-Item "$root/native/LLAMA-LICENSE.txt" "$program/Summary/LICENSE.txt" -Force
# The same llama.cpp release with the Vulkan backend: GPU choice for the summary, translation and Qwen3-ASR models (Settings).
$vulkanRuntime=Join-Path $root 'runtime/llama-vulkan'
if(!(Test-Path "$vulkanRuntime/llama-server.exe")){throw 'Restore the pinned Vulkan llama.cpp runtime with bootstrap.ps1 -Download.'}
New-Item -ItemType Directory -Force "$program/SummaryVulkan" | Out-Null
Get-ChildItem $vulkanRuntime -File | Where-Object {$_.Extension -eq '.dll' -and $_.Name -notmatch 'batched|bench|cli-impl|completion|fit-params|perplexity|quantize|imatrix|rpc'} | Copy-Item -Destination "$program/SummaryVulkan" -Force
Copy-Item "$vulkanRuntime/llama-server.exe","$vulkanRuntime/LICENSE-LLVM-OpenMP" "$program/SummaryVulkan" -Force -ErrorAction SilentlyContinue
Copy-Item "$root/native/LLAMA-LICENSE.txt" "$program/SummaryVulkan/LICENSE.txt" -Force
# transcribe.cpp (CPU and Vulkan) for Cohere Transcribe 2; own folder, because its ggml DLLs have the same names as those of the other runtimes.
$transcribeRuntime=Join-Path $root 'runtime/transcribe/transcribe-native-windows-x86_64-cpu-vulkan'
if(!(Test-Path "$transcribeRuntime/transcribe.dll")){throw 'Restore the pinned transcribe.cpp runtime with bootstrap.ps1 -Download.'}
New-Item -ItemType Directory -Force "$program/Transcribe" | Out-Null
Copy-Item "$transcribeRuntime/*.dll","$transcribeRuntime/contract.json" "$program/Transcribe" -Force
Copy-Item "$transcribeRuntime/licenses" "$program/Transcribe" -Recurse -Force
# TinyASR (CPU): one DLL without dependencies of its own, built from vendor/tinyasr (scripts/build-tinyasr.ps1).
if(!(Test-Path "$root/runtime/tinyasr/tinyasr.dll")){throw 'Build the TinyASR runtime with scripts/build-tinyasr.ps1.'}
New-Item -ItemType Directory -Force "$program/TinyAsr" | Out-Null
Copy-Item "$root/runtime/tinyasr/tinyasr.dll","$root/native/tinyasr/LICENSE.txt","$root/native/tinyasr/provenance.json","$root/models/silero-LICENSE.txt" "$program/TinyAsr" -Force
# Screen text (OCR): PP-OCRv5 detection + Latin recognition models (Apache-2.0) for Microsoft.ML.OnnxRuntime.
$ocrDirectory=Join-Path $root 'runtime/ocr'
foreach($ocrFile in 'ppocrv5-mobile-det.onnx','ppocrv5-mobile-det.yml','latin-ppocrv5-mobile-rec.onnx','latin-ppocrv5-mobile-rec.yml'){if(!(Test-Path "$ocrDirectory/$ocrFile")){throw "Restore the pinned OCR models with bootstrap.ps1 -Download: $ocrFile"}}
New-Item -ItemType Directory -Force "$program/Ocr" | Out-Null
foreach($ocrFile in 'ppocrv5-mobile-det.onnx','ppocrv5-mobile-det.yml','latin-ppocrv5-mobile-rec.onnx','latin-ppocrv5-mobile-rec.yml'){Copy-Item "$ocrDirectory/$ocrFile" "$program/Ocr/$ocrFile" -Force}
Copy-Item "$root/native/OCR-NOTICE.txt" "$program/Ocr/NOTICE.txt" -Force
# H.265 encoder for the screen video (separate process, GPL-3.0 FFmpeg build with libx265).
$videoRuntime=Get-ChildItem "$root/runtime/ffmpeg" -Directory -ErrorAction SilentlyContinue|Select-Object -First 1
if(!$videoRuntime -or !(Test-Path "$($videoRuntime.FullName)/bin/ffmpeg.exe")){throw 'Restore the pinned video encoder with bootstrap.ps1 -Download.'}
New-Item -ItemType Directory -Force "$program/Video" | Out-Null
Copy-Item "$($videoRuntime.FullName)/bin/ffmpeg.exe" "$program/Video/ffmpeg.exe" -Force
Copy-Item "$($videoRuntime.FullName)/LICENSE" "$program/Video/LICENSE-GPL-3.0.txt" -Force
Copy-Item "$($videoRuntime.FullName)/README.txt" "$program/Video/FFMPEG-BUILD-README.txt" -Force
Copy-Item "$root/native/FFMPEG-NOTICE.txt" "$program/Video/NOTICE.txt" -Force
Copy-Item "$root/.tools/dotnet/LICENSE.txt" "$program/licenses/DOTNET-LICENSE.txt" -Force
Copy-Item "$root/.tools/dotnet/ThirdPartyNotices.txt" "$program/licenses/DOTNET-THIRD-PARTY.txt" -Force
Copy-Item "$root/native/NAUDIO-LICENSE.txt" "$program/licenses/naudio-LICENSE.txt" -Force
# Model documentation, licences and pinned manifests ship for every catalog model.
# Only the default weights are bundled; all other models are optional in-app downloads.
foreach($doc in 'MODEL-COMPARISON.md','manifest.json','parakeet.manifest.json','parakeet-MODEL-CARD.md','parakeet-ultra.manifest.json','parakeet-ultra-MODEL-CARD.md','parakeet-ultra-LICENSE.txt','summary-balanced.manifest.json','summary-medium.manifest.json','summary-fast.manifest.json','summary-high.manifest.json','summary-bonsai25.manifest.json','summary-MODEL-CARD.md','summary-LICENSE.txt','whisper.manifest.json','whisper-MODEL-CARD.md','whisper-base.manifest.json','whisper-base-MODEL-CARD.md','qwen3-asr-MODEL-CARD.md','qwen3-asr.manifest.json','qwen3-asr-mmproj.manifest.json','cohere-2.manifest.json','cohere-2-MODEL-CARD.md','tinyasr.manifest.json','tinyasr-MODEL-CARD.md','translategemma-4b.manifest.json','translategemma-4b-MODEL-CARD.md','translategemma-12b.manifest.json','whisper-vad.manifest.json','whisper-vad-MODEL-CARD.md','silero-LICENSE.txt','speaker.manifest.json','speaker-MODEL-CARD.md'){Copy-Item "$root/models/$doc" "$destination/models" -Force}
Copy-Item "$root/models/MODEL-CARD-verified.md" "$destination/models/MODEL-CARD.md" -Force
foreach($manifest in 'parakeet-ultra','summary-fast','translategemma-4b','whisper-vad','speaker'){
 $model=Get-Content "$root/models/$manifest.manifest.json" -Raw|ConvertFrom-Json;$target=Join-Path "$destination/models" $model.file
 if($WithoutLargeWeights -and $model.file -like '*.gguf'){continue}
 # A weight file already in Portable is never replaced, so it can be older than the manifest: only a copy that fits is taken (0.15.4.2).
 if((Test-Path -LiteralPath $target) -and (Get-Item -LiteralPath $target).Length -ne $model.bytes){Remove-Item -LiteralPath $target -Force}
 if(!(Test-Path -LiteralPath $target)){
  $existing=@("$workspace/Portable/models/$($model.file)","$root/models/$($model.file)")|Where-Object {(Test-Path -LiteralPath $_) -and (Get-Item -LiteralPath $_).Length -eq $model.bytes}|Select-Object -First 1
  if(!$existing){throw "Bundled model weights are missing or do not fit the manifest: $($model.file). Run scripts/download-model.ps1 -Download -Model $manifest."}
  try{New-Item -ItemType HardLink -Path $target -Target $existing|Out-Null}catch{Copy-Item -LiteralPath $existing -Destination $target}
 }
 if((Get-Item -LiteralPath $target).Length -ne $model.bytes){throw "Bundled model has an unexpected size: $($model.file)"}
}
Copy-Item "$root/CHANGELOG.txt","$root/CHANGELOG.de.txt" "$program/docs" -Force
Copy-Item "$root/PORTABLE-README.md" "$program/docs/README.md" -Force
Copy-Item "$root/DEPENDENCIES.md" "$program/docs/DEPENDENCIES.md" -Force
Copy-Item "$root/scripts/download-model.ps1" $program -Force
New-Item -ItemType Directory -Force "$program/Whisper" | Out-Null
Get-ChildItem "$root/runtime/whisper/Release" -File | Where-Object {$_.Extension -eq '.dll' -or $_.Name -in @('whisper-server.exe','whisper-cli.exe')} | Copy-Item -Destination "$program/Whisper" -Force
Copy-Item "$root/runtime/whisper/LICENSE.txt","$root/runtime/whisper/MODEL-LICENSE.txt","$root/runtime/whisper/HANDY-LICENSE.txt","$root/runtime/whisper/provenance.json" "$program/Whisper" -Force
foreach($pair in @(@('whisper-vulkan','WhisperVulkan'),@('nemo-vulkan/nemo-speech-0.4.0-windows-x86_64-vulkan/bin','AsrVulkan'))){
 $target=Join-Path $program $pair[1];New-Item -ItemType Directory -Force $target|Out-Null
 Get-ChildItem (Join-Path "$root/runtime" $pair[0]) -File | Where-Object {$_.Extension -eq '.dll' -or $_.Name -in @('whisper-server.exe','whisper-cli.exe','LICENSE.txt','LLVM-LICENSE.txt','provenance.json')} | Copy-Item -Destination $target -Force
}
Copy-Item "$root/runtime/whisper-vulkan/licenses" "$program/WhisperVulkan/licenses" -Recurse -Force
Copy-Item "$root/runtime/nemo-vulkan/nemo-speech-0.4.0-windows-x86_64-vulkan/share/licenses" "$program/AsrVulkan/licenses" -Recurse -Force
$factory='{"Language":"auto","Theme":"system","Recognition":{"SelectedModel":"parakeet-ultra","Nemotron":{"RightContextFrames":1,"EndpointSilenceMs":800},"Parakeet":{"WindowSeconds":4,"LeftContextSeconds":2,"RightContextSeconds":1},"Acceleration":"automatic","Whisper":{"SpeechDetection":"Silero VAD v6.2.0 (automatic)","WindowSeconds":6,"EndpointSilenceMs":1000,"CpuThreads":0},"WhisperBase":{"SpeechDetection":"Silero VAD v6.2.0 (automatic)","WindowSeconds":4,"EndpointSilenceMs":600,"CpuThreads":0}},"Summary":{"Enabled":false,"Instructions":"","OverallOnStop":false,"Language":"German","IntervalMinutes":2,"Model":"Qwen3.5-2B-Q4_K_M.gguf","ContextTokens":8192,"CpuThreads":4,"ReasoningTokens":384},"SaveText":true,"SaveAudio":true,"RecordingSegmentSeconds":1800,"StartWithWindows":false,"MicrophoneFilter":false,"FontSize":16,"DataFolder":"Transcripts","Screenshots":{"Enabled":false,"IntervalSeconds":15,"JpegQuality":50,"Video":true,"VideoQuality":26,"Ocr":true,"SummaryText":true,"SummaryTextChars":3000},"ColorScheme":"classic","UiMode":"Simple","DefaultsVersion":2,"FirstStart":true}'
if(!(Test-Path "$destination/tka-Scribe.json")){
 if(Test-Path "$destination/settings.json"){Copy-Item "$destination/settings.json" "$destination/tka-Scribe.json"}else{$factory|Set-Content "$destination/tka-Scribe.json" -Encoding utf8}
}
if(!(Test-Path "$destination/glossary.txt")){[IO.File]::WriteAllText("$destination/glossary.txt",'')}
$factory|Set-Content "$root/release/factory-settings.json" -Encoding utf8
# Child processes do not search their parent's Program directory for VC runtimes.
# Reuse the licensed app-local redistributables from the pinned NeMo distribution.
foreach($folder in 'Whisper','Summary','Transcribe'){
 Get-ChildItem "$native/bin" -File | Where-Object Name -Match '^(msvcp140.*|vcruntime140.*|concrt140|vcomp140)\.dll$' | Copy-Item -Destination (Join-Path $program $folder) -Force
}
# 0.12.9.10: the first (test-free) release build skips this check; the final build into the same folder runs it.
if(!$SkipTests){& "$PSScriptRoot/test-native-dependencies.ps1" -Portable $destination}
# The release builds twice (the second time with the final manual embedded); the first build skips the tests, the second runs them.
foreach($argument in $(if($SkipTests){@()}else{@('--test','--ui-test','--closing-test')})){
 New-Item -ItemType Directory -Force "$root/reports" | Out-Null
$test=Start-Process -FilePath $output -ArgumentList $argument -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput "$root/reports/build-test.stdout.txt" -RedirectStandardError "$root/reports/build-test.stderr.txt"
 Get-Content "$root/reports/build-test.stdout.txt","$root/reports/build-test.stderr.txt"
 if($test.ExitCode -ne 0){throw "Test failed: $argument"}
}
