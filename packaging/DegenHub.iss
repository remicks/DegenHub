#ifndef AppVersion
  #define AppVersion "0.1.2-beta.1"
#endif
#ifndef NumericVersion
  #define NumericVersion "0.1.2"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\beta\app"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\beta"
#endif
[Setup]
AppId={{AEAF7B1C-4E20-4999-AF36-8982E24C8AA8}
AppName=DegenHub
AppVersion={#AppVersion}
AppVerName=DegenHub {#AppVersion} Beta
AppPublisher=Degenerates Inc.
AppPublisherURL=https://github.com/remicks/DegenHub
AppSupportURL=https://github.com/remicks/DegenHub/issues
AppUpdatesURL=https://github.com/remicks/DegenHub/releases
DefaultDirName={localappdata}\Programs\DegenHub
DefaultGroupName=DegenHub
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DisableProgramGroupPage=yes
WizardStyle=modern
SetupLogging=yes
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=DegenHub-Setup-{#AppVersion}-x64
VersionInfoVersion={#NumericVersion}.0
UninstallDisplayIcon={app}\DegenHub.App.exe
CloseApplications=yes
RestartApplications=no
InfoBeforeFile=Beta-Notice.txt
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{autoprograms}\DegenHub"; Filename: "{app}\DegenHub.App.exe"
Name: "{autodesktop}\DegenHub"; Filename: "{app}\DegenHub.App.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\DegenHub.App.exe"; Description: "Open DegenHub"; Flags: nowait postinstall skipifsilent unchecked
[Messages]
SetupWindowTitle=DegenHub Beta Setup
WelcomeLabel2=Bad Decisions. Great Software.%n%nA Degenerates Inc. Project.%n%nThis is an unsigned beta for manual testing.
