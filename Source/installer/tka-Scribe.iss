; x64 installer for tka-Scribe (user request 2026-12-13, same procedure as tka-AudioSwitcher), built with Inno Setup 7 by
; scripts/publish-github.ps1:
;   ISCC.exe /DAppVersion=<version> /DPortableDir=<Portable folder without model weights> /DOutputDir=<folder> /DOutputName=<file name> tka-Scribe.iss
; - per user, no administrator rights: %LOCALAPPDATA%\Programs\tka-Scribe. The folder stays writable, so it works exactly like the
;   Portable ZIP: settings, glossary, recordings and the models downloaded on the first start live beside the program, and the
;   in-app update (src/Updates.cs) swaps the Program folder there.
; - a reinstall or newer setup replaces the Program folder (Program\diagnostics stays) and the launcher; settings, glossary, voice
;   profiles, recordings and models are never overwritten or removed, not even by the uninstaller.
; - a running tka-Scribe is never closed or killed: Setup asks the user to exit it (AppMutex, see DesktopInstance.RunningMutex).
#ifndef AppVersion
  #error Pass /DAppVersion=<version>
#endif
#ifndef PortableDir
  #error Pass /DPortableDir=<Portable folder>
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef OutputName
  #define OutputName "tka-Scribe-Setup-x64"
#endif

[Setup]
AppId=tka-Scribe
AppName=tka-Scribe
AppVersion={#AppVersion}
AppVerName=tka-Scribe {#AppVersion}
AppPublisher=tka
AppPublisherURL=https://github.com/7081k472/tka-Scribe
AppSupportURL=https://github.com/7081k472/tka-Scribe/issues
AppUpdatesURL=https://github.com/7081k472/tka-Scribe/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription=tka-Scribe Setup
DefaultDirName={localappdata}\Programs\tka-Scribe
DefaultGroupName=tka-Scribe
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
AppMutex=Local\tka-Scribe.Running
CloseApplications=no
RestartApplications=no
SetupIconFile=..\src\assets\tka-Scribe-classic.ico
UninstallDisplayIcon={app}\tka-Scribe.exe
UninstallDisplayName=tka-Scribe
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
UsePreviousLanguage=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Program and launcher: always the files of this version.
Source: "{#PortableDir}\tka-Scribe.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PortableDir}\Program\*"; DestDir: "{app}\Program"; Excludes: "diagnostics,*.partial"; Flags: ignoreversion recursesubdirs createallsubdirs
; Model descriptions and licences (no weights; the app offers the download on the first start).
Source: "{#PortableDir}\models\*"; DestDir: "{app}\models"; Excludes: "*.gguf,*.partial"; Flags: ignoreversion recursesubdirs createallsubdirs uninsneveruninstall
; Factory settings and an empty glossary only on the first installation; the user's own files are never replaced or removed.
Source: "{#PortableDir}\tka-Scribe.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "{#PortableDir}\glossary.txt"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

[Dirs]
Name: "{app}\Transcripts"; Flags: uninsneveruninstall

[Icons]
Name: "{userprograms}\tka-Scribe"; Filename: "{app}\tka-Scribe.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\tka-Scribe"; Filename: "{app}\tka-Scribe.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\tka-Scribe.exe"; Description: "{cm:LaunchProgram,tka-Scribe}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Leftovers of an in-app update (the previous program files); personal files stay.
Type: filesandordirs; Name: "{app}\Program.previous"

[Code]
// Before files are copied: remove the program files of an older installation so nothing stale stays behind; Program\diagnostics
// (calibration and logs, user state) is kept.
procedure ClearProgram(const Folder: String);
var Found: TFindRec; Path: String;
begin
  if FindFirst(Folder + '\*', Found) then
  try
    repeat
      if (Found.Name <> '.') and (Found.Name <> '..') and (CompareText(Found.Name, 'diagnostics') <> 0) then
      begin
        Path := Folder + '\' + Found.Name;
        if Found.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then DelTree(Path, True, True, True) else DeleteFile(Path);
      end;
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then ClearProgram(ExpandConstant('{app}\Program'));
end;

// Remove the "Start with Windows" entry of the app only if it starts THIS installed copy (a portable copy elsewhere keeps its own).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Command: String;
begin
  if CurUninstallStep <> usUninstall then exit;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'tka-Scribe', Command) then
    if CompareText(Command, '"' + ExpandConstant('{app}\tka-Scribe.exe') + '" --startup') = 0 then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'tka-Scribe');
end;
