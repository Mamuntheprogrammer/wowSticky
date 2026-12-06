; Inno Setup Script for WowSticky (small / online installer)
; Md. Abdullah Al Mamun
;
; This installer ships only the framework-dependent build (about 3 MB).
; On a PC without the .NET 10 Desktop Runtime it downloads Microsoft's
; runtime zip (about 76 MB) and extracts a private copy into {app}\runtime.
; No administrator rights and no separate .NET install are needed.

#define MyAppName "WowSticky"
#define MyAppVersion "2.2"
#define MyAppVersionFull "2.2.0"
#define MyAppIcon "app.ico"
#define MyAppPublisher "Md. Abdullah Al Mamun"
#define MyAppURL "https://github.com/Mamuntheprogrammer"
#define MyAppExeName "WowSticky.exe"
#define MyAppLauncherName "WowStickyLauncher.exe"

[Setup]
AppId={{B8F4C3A7-2D1E-4F6B-9A5C-8E7D3F1A2B4C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
OutputDir=installer
OutputBaseFilename=WowSticky-Setup-{#MyAppVersion}
Compression=lzma2/ultra
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
SetupIconFile={#MyAppIcon}
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppVersionFull}
VersionInfoDescription={#MyAppName} Setup
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersionFull}
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
CloseApplications=force
RestartApplications=no
; Needed to extract Microsoft's .zip runtime archives without PowerShell.
ArchiveExtraction=full

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: checkedonce
Name: autostart; Description: "Launch on Windows startup"; GroupDescription: "Startup options:"; Flags: checkedonce

[Files]
; The app itself is framework-dependent and stays tiny.
Source: "publish-fd\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "installer\launcher\{#MyAppLauncherName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion

; Private .NET 10 runtime. The Check function skips the download when a
; machine-wide Desktop Runtime (or an earlier private copy) is already present.
Source: "https://aka.ms/dotnet/10.0/dotnet-runtime-win-x64.zip"; DestName: "dotnet-runtime.zip"; DestDir: "{app}\runtime"; ExternalSize: 36980907; Flags: external download extractarchive recursesubdirs createallsubdirs ignoreversion; Check: NeedsPrivateRuntime
Source: "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.zip"; DestName: "windowsdesktop-runtime.zip"; DestDir: "{app}\runtime"; ExternalSize: 39170881; Flags: external download extractarchive recursesubdirs createallsubdirs ignoreversion; Check: NeedsPrivateRuntime

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppLauncherName}"; WorkingDir: "{app}"; IconFilename: "{app}\app.ico"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppLauncherName}"; WorkingDir: "{app}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppLauncherName}"; Description: "Launch WowSticky"; Flags: postinstall nowait skipifsilent

[Registry]
; Add to startup if task is selected. Go through the launcher so the private
; runtime is found before the apphost starts.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WowSticky"; ValueData: """{app}\{#MyAppLauncherName}"""; Tasks: autostart

[UninstallDelete]
Type: filesandordirs; Name: "{app}\runtime"

[Code]
function HasDotNet10Desktop: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;

  // The installed runtime versions are values (e.g. "10.0.15"), not subkeys.
  // Check both registry views because a 32-bit setup may see only one of them.
  if RegGetValueNames(HKLM64,
      'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App',
      Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
      if Pos('10.', Names[I]) = 1 then
        Result := True;
  end;

  if not Result and RegGetValueNames(HKLM32,
      'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App',
      Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
      if Pos('10.', Names[I]) = 1 then
        Result := True;
  end;
end;

function PrivateRuntimeReady: Boolean;
begin
  Result :=
    FileExists(ExpandConstant('{app}\runtime\dotnet.exe')) and
    DirExists(ExpandConstant('{app}\runtime\shared\Microsoft.NETCore.App')) and
    DirExists(ExpandConstant('{app}\runtime\shared\Microsoft.WindowsDesktop.App'));
end;

function NeedsPrivateRuntime: Boolean;
begin
  Result := (not HasDotNet10Desktop) and (not PrivateRuntimeReady);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if not WizardIsTaskSelected('autostart') then
    begin
      // Remove startup entry if user unselected the task
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WowSticky');
    end;
  end;
end;
