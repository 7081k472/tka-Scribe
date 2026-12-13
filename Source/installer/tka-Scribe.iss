; x64 installer for tka-Scribe (tka Build & Release Spec; user decisions 2026-12-13), built with Inno Setup 7 by scripts/publish-github.ps1:
;   ISCC.exe /DAppVersion=<version> /DPortableDir=<Portable folder without model weights> /DOutputDir=<folder> /DOutputName=<file name> tka-Scribe.iss
; - installs by default for all users to C:\Program Files\tka-Scribe (administrator prompt once); the language of Setup can always be
;   chosen among the languages of the app (English, German).
; - only program files: launcher, Program, Manual, factory settings/glossary and the model descriptions as templates, plus the marker
;   tka-Scribe.installed. With the marker the app keeps all user data (settings, glossary, recordings, voice profiles, models,
;   diagnostics) in %LOCALAPPDATA%\tka-Scribe (src/PortablePaths.cs); Setup and the uninstaller never touch that folder.
; - a newer Setup replaces the program files; Program\diagnostics of an older layout is kept.
; - a running tka-Scribe is never closed or killed: Setup asks the user to exit it (AppMutex, see DesktopInstance.RunningMutex).
; - the in-app update of an installed copy runs this Setup silently (/SILENT /ALLUSERS) after the app has ended (src/Updates.cs).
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
AppVerName=tka-Scribe v{#AppVersion}
AppPublisher=tka
AppPublisherURL=https://github.com/7081k472/tka-Scribe
AppSupportURL=https://github.com/7081k472/tka-Scribe/issues
AppUpdatesURL=https://github.com/7081k472/tka-Scribe/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription=tka-Scribe Setup
DefaultDirName={autopf}\tka-Scribe
DefaultGroupName=tka-Scribe
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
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
ShowLanguageDialog=yes
UsePreviousLanguage=no

[Languages]
; exactly the program languages of the app (ProgramLanguage.cs)
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; generated files of the previous version (the manual is rebuilt with every release)
Type: filesandordirs; Name: "{app}\Manual"

[Files]
Source: "{#PortableDir}\tka-Scribe.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PortableDir}\Program\*"; DestDir: "{app}\Program"; Excludes: "diagnostics,*.partial"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PortableDir}\Manual\*"; DestDir: "{app}\Manual"; Flags: ignoreversion recursesubdirs createallsubdirs
; templates the app copies into %LOCALAPPDATA%\tka-Scribe: model descriptions and small bundled models (no weights), factory settings, empty glossary
Source: "{#PortableDir}\models\*"; DestDir: "{app}\models"; Excludes: "*.gguf,*.partial"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PortableDir}\tka-Scribe.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PortableDir}\glossary.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\tka-Scribe"; Filename: "{app}\tka-Scribe.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\tka-Scribe"; Filename: "{app}\tka-Scribe.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; started as the signed-in user, not with the administrator rights of Setup
Filename: "{app}\tka-Scribe.exe"; Description: "{cm:LaunchProgram,tka-Scribe}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallDelete]
Type: files; Name: "{app}\tka-Scribe.installed"

[Code]
// Before files are copied: remove the program files of an older installation so nothing stale stays behind; Program\diagnostics is kept.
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
  // the marker switches the app to the installed layout (data in %LOCALAPPDATA%\tka-Scribe)
  if CurStep = ssPostInstall then SaveStringToFile(ExpandConstant('{app}\tka-Scribe.installed'), 'Installed by Setup {#AppVersion}. User data: %LOCALAPPDATA%\tka-Scribe' + #13#10, False);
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
