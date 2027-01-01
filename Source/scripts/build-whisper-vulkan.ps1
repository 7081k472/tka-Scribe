# -Cmake and -VulkanSdk: the GitHub build (ci/build-ci.ps1) uses the runner's CMake and the pinned Vulkan SDK installed there.
param([int]$Jobs=4,[string]$Cmake='',[string]$VulkanSdk='')
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$compiler=Join-Path $root '.tools/llvm-mingw-20261020-ucrt-x86_64'
$cmake=if($Cmake){$Cmake}else{Join-Path $root '.tools/cmake-4.4.4-windows-x86_64/bin/cmake.exe'}
if(!$VulkanSdk){$VulkanSdk="$root/.tools/vulkan"}
$previousPath=$env:PATH;$previousSdk=$env:VULKAN_SDK
try{
 $env:PATH="$compiler/bin;"+$env:PATH;$env:VULKAN_SDK=$VulkanSdk
 # 0.15.6.1: ggml writes the source file name into its error messages; the folder of the build PC becomes /_/ (checked by scripts/privacy.py).
 $map="-ffile-prefix-map=$($root.Replace('\','/'))/=/_/"
 & $cmake "-DCMAKE_C_FLAGS=$map" "-DCMAKE_CXX_FLAGS=$map" -S "$root/vendor/whisper/ggml-org-whisper.cpp-5eaee0c" -B "$root/native/whisper-vulkan-build" -G 'MinGW Makefiles' '-DCMAKE_C_COMPILER=x86_64-w64-mingw32-clang.exe' '-DCMAKE_CXX_COMPILER=x86_64-w64-mingw32-clang++.exe' -DCMAKE_BUILD_TYPE=Release -DGGML_NATIVE=OFF -DGGML_VULKAN=ON -DWHISPER_BUILD_TESTS=OFF -DWHISPER_SDL2=OFF -DGGML_OPENMP=OFF -DBUILD_SHARED_LIBS=ON -DWHISPER_BUILD_SERVER=ON '-DCMAKE_POLICY_VERSION_MINIMUM=3.5'
 if($LASTEXITCODE -ne 0){throw 'Whisper Vulkan configuration failed'}
 & $cmake --build "$root/native/whisper-vulkan-build" --target whisper-server whisper-cli -j $Jobs
 if($LASTEXITCODE -ne 0){throw 'Whisper Vulkan build failed'}
 New-Item -ItemType Directory -Force "$root/runtime/whisper-vulkan"|Out-Null
 Copy-Item "$root/native/whisper-vulkan-build/bin/*" "$root/runtime/whisper-vulkan" -Force
 Copy-Item "$compiler/x86_64-w64-mingw32/bin/libc++.dll","$compiler/x86_64-w64-mingw32/bin/libunwind.dll" "$root/runtime/whisper-vulkan" -Force
}finally{$env:PATH=$previousPath;$env:VULKAN_SDK=$previousSdk}
