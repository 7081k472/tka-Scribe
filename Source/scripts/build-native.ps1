param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$source="$root/vendor/NeMo-Speech.cpp"
$pin=(Get-Content "$root/dependencies.lock.json" -Raw|ConvertFrom-Json).runtime.commit
# The vendored sources are the release archive (no .git): compared by version. cpu-threads.patch was written for 0.2.0 and is not checked with 0.3.1.
$version=(Get-Content "$root/dependencies.lock.json" -Raw|ConvertFrom-Json).runtime.version
$actual=(Get-Content "$source/VERSION" -Raw).Split(':')[-1].Trim()
if($actual -ne $version){throw 'Native Quellrevision stimmt nicht mit dem Lock überein'}
$vswhere='C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe'
$compiler=if(Test-Path $vswhere){& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath}
if(!$compiler){Write-Error 'VC++-Compiler fehlt. Native Thread-ABI bleibt deaktiviert. Entwickler benötigt VS-2022-VC++-Tools, Windows SDK, CMake und Ninja; Zielnutzer benötigt sie nicht.';exit 3}
if($CheckOnly){Write-Host "Compiler: $compiler; Quellrevision: $actual";exit 0}
& git -c "safe.directory=$source" -C $source apply --check "$root/native/cpu-threads.patch"
if($LASTEXITCODE -eq 0){& git -c "safe.directory=$source" -C $source apply "$root/native/cpu-threads.patch"}
else{& git -c "safe.directory=$source" -C $source apply --reverse --check "$root/native/cpu-threads.patch";if($LASTEXITCODE -ne 0){throw 'ABI-Patch passt nicht zum Quellstand'}}
# Marker is added after the verified public header, not by a guessed C++ ABI.
$api="$source/src/asr/c_api.cpp";$text=Get-Content $api -Raw
if($text -notmatch 'nemo_speech_asr_live_cpu_threads_abi\(void\)\s*\{'){
 $text+="`nextern `"C`" NEMO_SPEECH_ASR_API int32_t nemo_speech_asr_live_cpu_threads_abi(void) { return 1; }`n"
 Set-Content -LiteralPath $api -Value $text -Encoding utf8
}
& "$source/scripts/windows/build.ps1" -Backend cpu -Profile asr -BuildDir "$root/native/build" -VcpkgRoot "$root/.tools/vcpkg" -Jobs 4 -CMakeArgs '-DGGML_NATIVE=OFF'
if($LASTEXITCODE -ne 0){throw 'Native Build fehlgeschlagen'}
@{commit=$pin;patchSha256=(Get-FileHash "$root/native/cpu-threads.patch").Hash.ToLower();backend='cpu';cpuThreadAbi=1}|ConvertTo-Json|Set-Content "$root/native/build/BUILD-MANIFEST.json"
