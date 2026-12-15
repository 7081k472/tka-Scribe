#requires -Version 7
# GitHub build of a published version, step 1 of 3 (tka Build & Release Spec 5.8; workflow .github/workflows/release.yml):
#   fetch the pinned tools and runtimes, build the Portable tree without the large model weights, run the tests on a copy of it and
#   collect the program files that SignPath signs into <ci>/to-sign/program.
# Runs on a GitHub windows runner from a checkout of the public repository, and locally for a trial (-Work <folder>).
# Every download is checked against the SHA-256 in dependencies.lock.json, ci/ci-lock.json or the model manifests.
param([Parameter(Mandatory)][string]$Tag,[string]$Work='',[int]$Jobs=4)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$ci=if($Work){[IO.Path]::GetFullPath($Work)}else{Join-Path $root '.ci'}
$meta=Get-Content "$root/release/release.json" -Raw|ConvertFrom-Json
if($Tag -ne "v$($meta.version)"){throw "Tag $Tag does not match release/release.json (v$($meta.version))."}
$lock=Get-Content "$PSScriptRoot/ci-lock.json" -Raw|ConvertFrom-Json
$deps=Get-Content "$root/dependencies.lock.json" -Raw|ConvertFrom-Json
New-Item -ItemType Directory -Force $ci,"$ci/downloads" | Out-Null
function Get-Pinned($url,$path,$sha256){
    if(!$sha256){throw "No SHA-256 pinned for $url (ci/ci-lock.json). Download it once, check it and enter its SHA-256."}
    if(!(Test-Path -LiteralPath $path)){& curl.exe -L --fail --retry 3 -o "$path.partial" $url;if($LASTEXITCODE){throw "Download failed: $url"};Move-Item -LiteralPath "$path.partial" -Destination $path}
    $actual=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if($actual -ne $sha256){throw "Checksum mismatch for $url (expected $sha256, got $actual)."}
}
function Step($text){Write-Host "::group::$text";Write-Host "[$((Get-Date).ToString('HH:mm:ss'))] $text"}
function EndStep{Write-Host '::endgroup::'}

Step 'runtimes and .NET SDK (bootstrap.ps1)'
if(!(Test-Path "$root/.tools/dotnet/dotnet.exe")){& "$root/scripts/bootstrap.ps1" -Download}
EndStep

Step 'Whisper CPU runtime (official whisper.cpp release)'
if(!(Test-Path "$root/runtime/whisper/Release/whisper-server.exe")){
    Get-Pinned $deps.whisperRuntime.url "$ci/downloads/whisper-bin-x64.zip" $deps.whisperRuntime.sha256
    Expand-Archive "$ci/downloads/whisper-bin-x64.zip" "$root/runtime/whisper" -Force
}
Copy-Item "$root/native/whisper/*" "$root/runtime/whisper" -Force
EndStep

Step 'Whisper Vulkan runtime (built from the pinned whisper.cpp commit)'
$source="$root/vendor/whisper/ggml-org-whisper.cpp-$($lock.whisperSource.commit.Substring(0,7))"
$built=$false
if(!(Test-Path "$root/runtime/whisper-vulkan/whisper-server.exe")){
if(!(Test-Path "$source/CMakeLists.txt")){throw "Missing whisper.cpp source at $source (the workflow checks out $($lock.whisperSource.repository) $($lock.whisperSource.commit) there)."}
if(Test-Path "$source/.git"){$head=& git -C $source rev-parse HEAD;if($head -ne $lock.whisperSource.commit){throw "whisper.cpp checkout is $head, ci-lock.json pins $($lock.whisperSource.commit)"}}
if(!(Test-Path "$root/.tools/$($lock.llvmMingw.folder)")){
    Get-Pinned $lock.llvmMingw.url "$ci/downloads/llvm-mingw.zip" $lock.llvmMingw.sha256
    Expand-Archive "$ci/downloads/llvm-mingw.zip" "$root/.tools" -Force
}
$vulkan=if(Test-Path "$root/.tools/vulkan/Bin/glslc.exe"){"$root/.tools/vulkan"}else{Join-Path $ci 'vulkan-sdk'}
if(!(Test-Path "$vulkan/Bin/glslc.exe")){
    Get-Pinned $lock.vulkanSdk.url "$ci/downloads/vulkansdk.exe" $lock.vulkanSdk.sha256
    $setup=Start-Process "$ci/downloads/vulkansdk.exe" -ArgumentList '--root',$vulkan,'--accept-licenses','--default-answer','--confirm-command','install' -Wait -PassThru
    if($setup.ExitCode -or !(Test-Path "$vulkan/Bin/glslc.exe")){throw 'Vulkan SDK installation failed'}
}
$cmake=if(Test-Path "$root/.tools/cmake-4.4.4-windows-x86_64/bin/cmake.exe"){"$root/.tools/cmake-4.4.4-windows-x86_64/bin/cmake.exe"}else{(Get-Command cmake -ErrorAction Stop).Source}
Write-Host "CMake: $(& $cmake --version|Select-Object -First 1)"
& "$root/scripts/build-whisper-vulkan.ps1" -Jobs $Jobs -Cmake $cmake -VulkanSdk $vulkan;$built=$true
}else{Write-Host 'Whisper Vulkan runtime present (build PC); not rebuilt.'}
Copy-Item "$root/native/whisper-vulkan/LICENSE.txt","$root/native/whisper-vulkan/LLVM-LICENSE.txt" "$root/runtime/whisper-vulkan" -Force
New-Item -ItemType Directory -Force "$root/runtime/whisper-vulkan/licenses"|Out-Null;Copy-Item "$root/native/whisper-vulkan/licenses/*" "$root/runtime/whisper-vulkan/licenses" -Force
# provenance of THIS build; differences to the build PC's binaries are reported, not fatal (the compiler output need not be byte-identical)
if($built){
$reference=Get-Content "$root/native/whisper-vulkan/provenance.json" -Raw|ConvertFrom-Json;$outputs=[ordered]@{}
foreach($name in $reference.outputs.PSObject.Properties.Name){$outputs[$name]=(Get-FileHash "$root/runtime/whisper-vulkan/$name").Hash.ToLowerInvariant();if($outputs[$name] -ne $reference.outputs.$name){Write-Host "NOTE: $name differs from the build PC's binary"}}
[ordered]@{tag=$lock.whisperSource.tag;commit=$lock.whisperSource.commit;compiler="$($lock.llvmMingw.folder)";compilerArchiveSha256=$lock.llvmMingw.sha256;vulkanSdk=$lock.vulkanSdk.version;vulkanSdkArchiveSha256=$lock.vulkanSdk.sha256;cmake="$(& $cmake --version|Select-Object -First 1)";localSourceChange='none';buildScript='Source/scripts/build-whisper-vulkan.ps1';builtBy='GitHub Actions (Source/ci/build-ci.ps1)';outputs=$outputs}|ConvertTo-Json -Depth 4|Set-Content "$root/runtime/whisper-vulkan/provenance.json" -Encoding utf8NoBOM
}
EndStep

Step 'bundled small models (Silero VAD, speaker voice prints)'
foreach($model in 'whisper-vad','speaker'){& "$root/scripts/download-model.ps1" -Download -Model $model}
EndStep

Step 'build the Portable tree (without *.gguf weights)'
$stage=Join-Path $ci 'stage/Portable'
if(Test-Path $stage){Remove-Item $stage -Recurse -Force}
& "$root/scripts/build-app.ps1" -Destination $stage -SkipTests -WithoutLargeWeights
# the manual in the repository is the final one of this version (rendered on the build PC and embedded in the program)
New-Item -ItemType Directory -Force "$stage/Manual"|Out-Null;Copy-Item "$root/src/assets/manual/*" "$stage/Manual" -Recurse -Force
[ordered]@{version=$meta.version;display=$meta.display}|ConvertTo-Json|Set-Content "$stage/Program/version.json" -Encoding utf8NoBOM
Copy-Item "$root/release/factory-settings.json" "$stage/tka-Scribe.json" -Force
EndStep

Step 'tests (on a copy, so the shipped tree keeps factory settings and no diagnostics)'
$testCopy=Join-Path $ci 'test/Portable';if(Test-Path $testCopy){Remove-Item $testCopy -Recurse -Force}
New-Item -ItemType Directory -Force (Split-Path $testCopy)|Out-Null;Copy-Item $stage (Split-Path $testCopy) -Recurse
& "$root/scripts/test-native-dependencies.ps1" -Portable $testCopy
New-Item -ItemType Directory -Force "$ci/reports"|Out-Null
$test=Start-Process "$testCopy/tka-Scribe.exe" -ArgumentList '--test' -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput "$ci/reports/test.stdout.txt" -RedirectStandardError "$ci/reports/test.stderr.txt"
Get-Content "$ci/reports/test.stdout.txt","$ci/reports/test.stderr.txt"
if($test.ExitCode){throw "Unit tests failed (exit code $($test.ExitCode))"}
EndStep

Step 'program files for SignPath'
$sign=Join-Path $ci 'to-sign/program';if(Test-Path $sign){Remove-Item $sign -Recurse -Force}
New-Item -ItemType Directory -Force "$sign/Program"|Out-Null
Copy-Item "$stage/tka-Scribe.exe" "$sign/tka-Scribe.exe";Copy-Item "$stage/Program/tka-Scribe.exe","$stage/Program/tka-Scribe.dll" "$sign/Program"
Get-ChildItem $sign -Recurse -File|ForEach-Object {Write-Host "  to sign: $($_.FullName.Substring($sign.Length+1)) $((Get-FileHash $_.FullName).Hash)"}
EndStep
