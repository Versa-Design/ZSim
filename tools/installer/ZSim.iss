; ZSim Windows installer (Inno Setup 6.7 or later).
;
; Packs a Windows player built by tools/build-windows.ps1 into one setup file.
; By default it installs for the current user only, so no administrator rights are needed;
; the first page lets the user choose "all users" instead.
;
; Build (from the repository root, Inno Setup's ISCC.exe on the path or given in full):
;   ISCC.exe /DAppVersion=1.0.1 /DPlayerDir="C:\path\to\Windows" /DOutputDir="C:\path\to\out" tools\installer\ZSim.iss
;
; PlayerDir is the folder that holds ZSim.exe, UnityPlayer.dll and ZSim_Data.

#ifndef AppVersion
  #define AppVersion "1.0.1"
#endif
#ifndef PlayerDir
  #error Pass /DPlayerDir="<folder with ZSim.exe>"
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

#define AppName "ZSim"
#define AppPublisher "Zycle"
#define AppUrl "https://www.zycle.eu"
#define SourceUrl "https://github.com/Versa-Design/ZSim"

[Setup]
; Never change AppId: Windows uses it to find an earlier installation to upgrade.
AppId={{C79F4D0F-6588-449A-9FD6-27A1EB3B2629}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#SourceUrl}/issues
AppUpdatesURL={#SourceUrl}/releases
AppCopyright=Copyright 2026 Zycle (Versa Design S.L.). Apache License 2.0.
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} setup
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
LicenseFile=..\..\LICENSE
SetupIconFile=zsim.ico
UninstallDisplayIcon={app}\ZSim.exe
UninstallDisplayName={#AppName} {#AppVersion}
OutputDir={#OutputDir}
OutputBaseFilename=ZSim-{#AppVersion}-Windows-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; The whole player except Unity's debug symbols, which are not meant to ship.
Source: "{#PlayerDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; \
  Excludes: "ZSim_BurstDebugInformation_DoNotShip,*.pdb,*.log,ZSim.provenance.json"
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\..\NOTICE"; DestDir: "{app}"; DestName: "NOTICE.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\ZSim.exe"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ZSim.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ZSim.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
