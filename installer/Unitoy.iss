#ifndef Arch
  #define Arch "x64"
#endif

#ifndef AppVersion
  #define AppVersion "1.5.0"
#endif

#if Arch == "arm64"
  #define ArchAllowed "arm64"
  #define ArchInstall64 "arm64"
#else
  #define ArchAllowed "x64compatible"
  #define ArchInstall64 "x64compatible"
#endif

[Setup]
AppId={{8F2A91B4-4E53-4C12-9A77-2026UNITOY01}
AppName=Unitoy
AppVersion={#AppVersion}
AppPublisher=agentech (developed by agentos)
AppCopyright=Copyright © by agentech — Developed by agentos
DefaultDirName={autopf}\Unitoy
DefaultGroupName=Unitoy
SetupIconFile=..\src\Unitoy.App\Assets\Unitoy.ico
UninstallDisplayIcon={app}\Unitoy.App.exe
OutputDir=..\dist
OutputBaseFilename=Unitoy-Setup-{#AppVersion}-win-{#Arch}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#ArchInstall64}
PrivilegesRequiredOverridesAllowed=dialog

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "Run Unitoy automatically at Windows startup"; GroupDescription: "Startup"; Flags: unchecked

[Files]
Source: "..\publish\win-{#Arch}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Unitoy"; Filename: "{app}\Unitoy.App.exe"
Name: "{autodesktop}\Unitoy"; Filename: "{app}\Unitoy.App.exe"; Tasks: desktopicon

[Registry]
; Classic File Explorer right-click fallback for image resizing
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\UnitoyResize"; ValueType: string; ValueData: "Resize with Unitoy"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\UnitoyResize"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\Unitoy.App.exe"",0"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\UnitoyResize\command"; ValueType: string; ValueData: """{app}\Unitoy.App.exe"" --resize ""%1"""; Flags: uninsdeletekey

; Optional Windows Startup registration
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Unitoy"; ValueData: """{app}\Unitoy.App.exe"" --minimized"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Unitoy.App.exe"; Description: "Launch Unitoy"; Flags: nowait postinstall skipifsilent
