; Built by CI:  ISCC /DAppVersion=1.0.0 /DSource=<publish folder> installer\setup.iss
#define AppName "PC Health Booster"
#define Exe "PCHealthBooster.exe"

[Setup]
AppId={{5E0B6B0C-6C1B-4E0E-9B1A-6D2A7E3C9F41}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Sayvtech Solutions
DefaultDirName={autopf}\{#AppName}
AppCopyright=Copyright (c) 2026 Sayvtech Solutions
LicenseFile=..\LICENSE.txt
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\artifacts\release
OutputBaseFilename=PCHealthBooster-{#AppVersion}-setup
SetupIconFile=..\src\PCHealthBooster\Resources\app.ico
UninstallDisplayIcon={app}\{#Exe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Exe}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent shellexec

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\PCHealthBooster"
