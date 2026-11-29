; AirBridge installer, built with Inno Setup 6 (build.ps1 -Package runs this).
;
; Installs for the current user only, so it never asks for admin rights: the app goes to
; %LOCALAPPDATA%\Programs\AirBridge, with a Start Menu entry and a proper uninstaller.

#ifndef AppVersion
  #define AppVersion "1.0.2"
#endif
#define AppName "AirBridge"
#define AppPublisher "sPRITCS"
#define AppURL "https://github.com/sPRITCS/airbridge"
#define AppExe "AirBridge.exe"

[Setup]
AppId={{2DF48AA8-E43D-4B77-A0D7-0B5AA3D8FF09}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
AppCopyright=Copyright (c) 2026 {#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} Setup
VersionInfoProductName={#AppName}
VersionInfoCopyright=Copyright (c) 2026 {#AppPublisher}

PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
MinVersion=10.0.19041

; Close a running AirBridge before replacing it (it lives in the tray, so it can't be
; asked to close by its window).
CloseApplications=force
RestartApplications=no

OutputDir=..\dist
OutputBaseFilename=AirBridge-Setup
SetupIconFile=..\src\AirBridge.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
WizardSmallImageFile=small-55.bmp,small-110.bmp
WizardImageFile=panel-164.bmp,panel-328.bmp
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Start AirBridge when I sign in to Windows"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The same startup entry the app's own "Start with Windows" switch uses, so either one
; can turn it off later.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AirBridge"; ValueData: """{app}\{#AppExe}"" --tray"; Tasks: startup
; Remove that entry on uninstall, even if it was switched on from inside the app.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "AirBridge"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Ask a running AirBridge to quit (and wait for it) so its files can be removed.
Filename: "{app}\{#AppExe}"; Parameters: "--quit"; Flags: runhidden waituntilterminated; RunOnceId: "QuitAirBridge"

[UninstallDelete]
; The app's saved settings.
Type: filesandordirs; Name: "{userappdata}\AirBridge"
