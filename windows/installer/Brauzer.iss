; Brauzer instalētājs (Inno Setup 6). Būvē ..\build-installer.ps1, kas vispirms publicē lietotni uz ..\artifacts\app.
; Uzstāda Program Files\JKapps\Brauzer (dati: %LOCALAPPDATA%\JKapps\Brauzer – atinstalējot paliek); .NET ir iekļauts.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{C469E141-5D1B-4CA3-9491-7C3B49634788}
AppName=Brauzer
AppVersion={#AppVersion}
AppVerName=Brauzer {#AppVersion}
AppPublisher=JKdizains
AppPublisherURL=https://jkdizains.lv/apps/
AppSupportURL=https://github.com/Jazekss/Brauzer
AppUpdatesURL=https://github.com/Jazekss/Brauzer/releases/latest
DefaultDirName={autopf}\JKapps\Brauzer
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\artifacts
OutputBaseFilename=Brauzer-Setup-{#AppVersion}
SetupIconFile=..\Brauzer\Brauzer.ico
UninstallDisplayIcon={app}\Brauzer.exe
UninstallDisplayName=Brauzer
VersionInfoVersion={#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
MinVersion=10.0.17763

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "latvian"; MessagesFile: "Languages\Latvian.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "norwegian"; MessagesFile: "compiler:Languages\Norwegian.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "swedish"; MessagesFile: "compiler:Languages\Swedish.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; iepriekšējās versijas faili, kuru jaunajā vairs nav
Type: filesandordirs; Name: "{app}\i18n"
Type: filesandordirs; Name: "{app}\i18n-win"
Type: filesandordirs; Name: "{app}\scripts"

[Files]
Source: "..\artifacts\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; JKapps: Program Files\JKapps\<App>, %LOCALAPPDATA%\JKapps\<App>, reģistrā Software\JKapps\<App> (pēc InstallPath lietotne zina, ka ir instalēta)
Root: HKA; Subkey: "Software\JKapps"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\JKapps\Brauzer"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\JKapps\Brauzer"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"
Root: HKA; Subkey: "Software\JKapps\Brauzer"; ValueType: string; ValueName: "Version"; ValueData: "{#AppVersion}"

[Icons]
Name: "{autoprograms}\Brauzer"; Filename: "{app}\Brauzer.exe"
Name: "{autodesktop}\Brauzer"; Filename: "{app}\Brauzer.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Brauzer.exe"; Description: "{cm:LaunchProgram,Brauzer}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; atjauninājums no Brauzer (kluss): pēc uzstādīšanas palaiž Brauzer no jauna, ja vien nav /NORUN (uzstādīts pēc aizvēršanas)
Filename: "{app}\Brauzer.exe"; Parameters: "--after-update"; Flags: nowait runasoriginaluser; Check: Relaunch

[Code]
function Relaunch: Boolean;
begin
  Result := WizardSilent and (Pos('/NORUN', UpperCase(GetCmdTail)) = 0);
end;
