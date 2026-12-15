#requires -Version 7
# GitHub build of a published version, steps 2 and 3 (tka Build & Release Spec 5.8; workflow .github/workflows/release.yml).
#   -Step installer: put the signed program files (from SignPath, -Signed <folder>) into the Portable tree, check them and compile the
#                    installer into <ci>/to-sign/installer.
#   -Step finish:    take the signed installer (-Signed <folder>), pack the Portable ZIP and check both files; result in <ci>/release.
# -Unsigned is only for a trial build before the SignPath project exists: the files are left unsigned and the signature checks are skipped.
param([Parameter(Mandatory)][ValidateSet('installer','finish')][string]$Step,[string]$Signed='',[string]$Work='',[switch]$Unsigned,[string]$Publisher='SignPath Foundation')
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$ci=if($Work){[IO.Path]::GetFullPath($Work)}else{Join-Path $root '.ci'}
$meta=Get-Content "$root/release/release.json" -Raw|ConvertFrom-Json;$version=$meta.version
$stage=Join-Path $ci 'stage/Portable';$release=Join-Path $ci 'release'
$setupName="tka-Scribe-v$version-Setup-x64.exe";$zipName="tka-Scribe-v$version-Portable-x64.zip"
if(!$Unsigned -and !$Signed){throw 'Pass -Signed <folder with the files SignPath returned> (or -Unsigned for a trial build).'}

# Authenticode check: valid, timestamped, publisher as expected.
function Assert-Signed([string]$file){
    if($Unsigned){return}
    $signature=Get-AuthenticodeSignature -LiteralPath $file
    if($signature.Status -ne 'Valid'){throw "Not validly signed ($($signature.Status)): $file"}
    if($signature.SignerCertificate.Subject -notmatch [regex]::Escape($Publisher)){throw "Unexpected publisher '$($signature.SignerCertificate.Subject)': $file"}
    if(!$signature.TimeStamperCertificate){throw "Signature without timestamp: $file"}
}
# The program files we sign ourselves; every other PE file is third-party and keeps its own (or no) signature.
$own=@('tka-Scribe.exe','Program/tka-Scribe.exe','Program/tka-Scribe.dll')

if($Step -eq 'installer'){
    if(!$Unsigned){
        foreach($name in $own){
            $from=Join-Path $Signed $name
            if(!(Test-Path -LiteralPath $from)){throw "SignPath returned no $name"}
            Assert-Signed $from
            # the signed file must be the file we sent, plus the signature: same size class and same version resource
            if((Get-Item $from).VersionInfo.FileVersion -ne (Get-Item (Join-Path $stage $name)).VersionInfo.FileVersion){throw "Signed $name has another version"}
            Copy-Item -LiteralPath $from -Destination (Join-Path $stage $name) -Force
        }
    }
    $lock=(Get-Content "$PSScriptRoot/ci-lock.json" -Raw|ConvertFrom-Json).innoSetup
    $iscc=if(Test-Path "$root/.tools/innosetup/ISCC.exe"){"$root/.tools/innosetup/ISCC.exe"}else{Join-Path $ci 'innosetup/ISCC.exe'}
    if(!(Test-Path $iscc)){
        if(!$lock.sha256){throw "No SHA-256 pinned for Inno Setup $($lock.version) (ci/ci-lock.json)."}
        New-Item -ItemType Directory -Force "$ci/downloads"|Out-Null;$installer="$ci/downloads/innosetup.exe"
        if(!(Test-Path $installer)){& curl.exe -L --fail --retry 3 -o $installer $lock.url;if($LASTEXITCODE){throw 'Inno Setup download failed'}}
        if((Get-FileHash $installer).Hash.ToLowerInvariant() -ne $lock.sha256){throw 'Inno Setup checksum mismatch'}
        $p=Start-Process $installer -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/CURRENTUSER',"/DIR=$(Split-Path $iscc)" -Wait -PassThru
        if($p.ExitCode -or !(Test-Path $iscc)){throw 'Inno Setup installation failed'}
    }
    $out=Join-Path $ci 'to-sign/installer';if(Test-Path $out){Remove-Item $out -Recurse -Force};New-Item -ItemType Directory -Force $out|Out-Null
    & $iscc /Q "/DAppVersion=$version" "/DPortableDir=$stage" "/DOutputDir=$out" "/DOutputName=$([IO.Path]::GetFileNameWithoutExtension($setupName))" (Join-Path $root 'installer/tka-Scribe.iss')
    if($LASTEXITCODE -or !(Test-Path "$out/$setupName")){throw 'Installer build failed (ISCC).'}
    Write-Host "Installer ready for signing: $out/$setupName"
    return
}

# --- finish ---------------------------------------------------------------------------------------------------------------------
if(Test-Path $release){Remove-Item $release -Recurse -Force};New-Item -ItemType Directory -Force $release|Out-Null
$setupFrom=if($Unsigned){Join-Path $ci "to-sign/installer/$setupName"}else{Join-Path $Signed $setupName}
if(!(Test-Path -LiteralPath $setupFrom)){throw "Missing installer $setupFrom"}
Assert-Signed $setupFrom
Copy-Item -LiteralPath $setupFrom -Destination (Join-Path $release $setupName)
foreach($name in $own){Assert-Signed (Join-Path $stage $name)}

# Portable ZIP: Portable/... with forward slashes, no *.gguf, no diagnostics, no *.partial (same rules as the local package)
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$zipPath=Join-Path $release $zipName;$parent=Split-Path $stage
$zip=[IO.Compression.ZipFile]::Open($zipPath,'Create')
try{
    foreach($file in Get-ChildItem $stage -Recurse -File|Sort-Object FullName){
        $name=[IO.Path]::GetRelativePath($parent,$file.FullName).Replace('\','/')
        if($name -match '\.(gguf|partial)$' -or $name -match '/diagnostics/'){continue}
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name,[IO.Compression.CompressionLevel]::Optimal)
    }
}finally{$zip.Dispose()}

# Checks of both files (the publish script repeats them after downloading the draft): allow-list, factory settings, empty glossary,
# version, size limit, signatures of our program files inside the ZIP.
$allowed='^Portable/(tka-Scribe\.exe|tka-Scribe\.json|glossary\.txt|Program/.+|Manual/.+|models/[A-Za-z0-9._-]+\.(json|md|txt|bin|onnx))$'
$archive=[IO.Compression.ZipFile]::OpenRead($zipPath)
try{
    $names=@($archive.Entries|ForEach-Object FullName)
    $bad=@($names|Where-Object {$_ -notmatch $allowed -or $_ -match '/diagnostics/|\.gguf$|\.partial$|voice-|Backups/|Transcripts/.'})
    if($bad){throw "Unexpected entries in the Portable ZIP: $(($bad|Select-Object -First 5) -join ', ')"}
    foreach($need in 'Portable/tka-Scribe.exe','Portable/Program/tka-Scribe.dll','Portable/Program/version.json','Portable/Manual/index.html','Portable/glossary.txt'){if($need -notin $names){throw "Portable ZIP lacks $need"}}
    $read={param($n)$r=[IO.StreamReader]::new($archive.GetEntry($n).Open());try{$r.ReadToEnd()}finally{$r.Dispose()}}
    if((& $read 'Portable/glossary.txt').Length){throw 'The glossary is not empty.'}
    if((& $read 'Portable/Program/version.json'|ConvertFrom-Json).version -ne $version){throw 'version.json holds another version.'}
    $factory=Get-Content "$root/release/factory-settings.json" -Raw|ConvertFrom-Json|ConvertTo-Json -Compress -Depth 10
    if((& $read 'Portable/tka-Scribe.json'|ConvertFrom-Json|ConvertTo-Json -Compress -Depth 10) -ne $factory){throw 'tka-Scribe.json differs from the factory settings.'}
}finally{$archive.Dispose()}
if(!$Unsigned){
    $check=Join-Path $ci 'zip-check';if(Test-Path $check){Remove-Item $check -Recurse -Force}
    Expand-Archive $zipPath $check;foreach($name in $own){Assert-Signed (Join-Path $check "Portable/$name")};Remove-Item $check -Recurse -Force
}
foreach($file in Get-ChildItem $release -File){
    if($file.Length -ge 2GB){throw "$($file.Name) exceeds GitHub's 2 GiB limit"}
    Write-Host ("{0}  {1,12:N0} bytes  sha256 {2}" -f $file.Name,$file.Length,(Get-FileHash $file.FullName).Hash.ToLowerInvariant())
}
