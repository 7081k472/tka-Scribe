# Capture a minimal, licensed CPython stdlib runtime for the repeatable release scripts.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$target=Join-Path $root '.tools/python'
if(Test-Path "$target/python.exe"){exit 0}
$runtime=Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python'
if(!(Test-Path "$runtime/python.exe")){throw 'Restore Source/.tools/python from the source release (CPython stdlib runtime required).'}
New-Item -ItemType Directory -Force "$target/Lib"|Out-Null
Get-ChildItem $runtime -File|Where-Object {$_.Name -match '^python.*\.(exe|dll)$|^vcruntime.*\.dll$|LICENSE'}|Copy-Item -Destination $target
Copy-Item "$runtime/DLLs" $target -Recurse
Get-ChildItem "$runtime/Lib"|Where-Object Name -notin 'site-packages','__pycache__','test','tkinter','idlelib','turtledemo','ensurepip'|Copy-Item -Destination "$target/Lib" -Recurse
& "$target/python.exe" -I -S -c 'import json,zipfile,hashlib,html,datetime,subprocess; print("Release Python stdlib ready")'
if($LASTEXITCODE -ne 0){throw 'Minimal Python validation failed'}
