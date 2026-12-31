#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif

[Setup]
AppName=CrmApp
AppVersion=0.1.0
DefaultDirName={autopf}\CrmApp
DefaultGroupName=CrmApp
UninstallDisplayIcon={app}\CrmApp.exe
OutputDir=..\installer-out
OutputBaseFilename=CrmApp-Setup-win-x64
Compression=lzma
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\CrmApp"; Filename: "{app}\CrmApp.exe"
Name: "{autodesktop}\CrmApp"; Filename: "{app}\CrmApp.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Opret genvej på skrivebordet"; GroupDescription: "Ekstra genveje:"; Flags: unchecked

[Run]
Filename: "{app}\CrmApp.exe"; Description: "Start CrmApp"; Flags: nowait postinstall skipifsilent