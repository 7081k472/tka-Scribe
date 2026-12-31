# Builds runtime/tinyasr/tinyasr.dll from the pinned source in vendor/tinyasr (no other crates are used) with the Rust toolchain and the
# llvm-mingw linker in .tools. Works offline. Source: see tinyasrRuntime in dependencies.lock.json.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$rust=Join-Path $root '.tools/rust';$compiler=Join-Path $root '.tools/llvm-mingw-20261020-ucrt-x86_64'
foreach($tool in "$rust/bin/cargo.exe","$compiler/bin/x86_64-w64-mingw32-clang.exe"){if(!(Test-Path $tool)){throw "Missing build tool: $tool (restore the Build-Tools ZIP)."}}
$lock=(Get-Content "$root/dependencies.lock.json" -Raw|ConvertFrom-Json).tinyasrRuntime
$work=Join-Path ([IO.Path]::GetTempPath()) ('tka-tinyasr-'+[guid]::NewGuid());New-Item -ItemType Directory $work|Out-Null
$names='PATH','CARGO_HOME','CARGO_TARGET_DIR','CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_LINKER','RUSTFLAGS';$before=@{};foreach($name in $names){$before[$name]=[Environment]::GetEnvironmentVariable($name)}
try{
 $env:PATH="$rust/bin;$compiler/bin;"+$env:PATH;$env:CARGO_HOME="$work/home";$env:CARGO_TARGET_DIR="$work/target";$env:CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_LINKER='x86_64-w64-mingw32-clang'
 # No path of the build PC in the DLL.
 $env:RUSTFLAGS="-C target-feature=+crt-static --remap-path-prefix $root=. --remap-path-prefix $work=."
 & "$rust/bin/cargo.exe" rustc --release --offline --features c-api --crate-type cdylib --manifest-path "$root/vendor/tinyasr/Cargo.toml"
 if($LASTEXITCODE){throw 'TinyASR build failed'}
 $target="$root/runtime/tinyasr";New-Item -ItemType Directory -Force $target|Out-Null
 Copy-Item "$work/target/release/tinyasr.dll" $target -Force
 [ordered]@{name='tinyasr';commit=$lock.commit;repository=$lock.repository;license='Apache-2.0';compiler="Rust $($lock.rust)";linker='llvm-mingw 20261020';localSourceChange='none';buildScript='Source/scripts/build-tinyasr.ps1';sha256=(Get-FileHash "$target/tinyasr.dll").Hash.ToLowerInvariant()}|ConvertTo-Json|Set-Content "$root/native/tinyasr/provenance.json" -Encoding utf8NoBOM
}finally{foreach($name in $names){[Environment]::SetEnvironmentVariable($name,$before[$name])};Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue}
