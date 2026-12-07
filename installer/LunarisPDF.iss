; Inno Setup Script for Lunaris PDF v1.2.0 — Blue Moon Foundation
#define MyAppName "Lunaris PDF"
#define MyAppVersion "1.2.0"
#define MyAppPublisher "Blue Moon Foundation"
#define MyAppURL "https://github.com/BinoyThomas-dev/LunarisPDF"
#define MyAppExeName "LunarisPDF.exe"

[Setup]
AppId={{7B4E2D90-9A11-4F2A-8C31-0E8B5F112C44}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\LunarisPDF
DefaultGroupName={#MyAppName}
PrivilegesRequiredOverridesAllowed=dialog
SetupIconFile=..\src\LunarisPDF\Assets\lunaris.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\dist\installer
OutputBaseFilename=LunarisPDF-Setup-{#MyAppVersion}-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"
Name: "associatepdf"; Description: "Register Lunaris PDF for .pdf files"; GroupDescription: "File associations:"

[Files]
Source: "..\dist\LunarisPDF-Portable\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "LunarisPDF.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: associatepdf
Root: HKA; Subkey: "Software\Classes\LunarisPDF.Document"; ValueType: string; ValueName: ""; ValueData: "PDF Document (Lunaris PDF)"; Flags: uninsdeletekey; Tasks: associatepdf
Root: HKA; Subkey: "Software\Classes\LunarisPDF.Document\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"",0"; Flags: uninsdeletekey; Tasks: associatepdf
Root: HKA; Subkey: "Software\Classes\LunarisPDF.Document\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Flags: uninsdeletekey; Tasks: associatepdf

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent
