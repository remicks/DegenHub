#ifndef AppVersion
  #define AppVersion "0.2.15"
#endif
#ifndef NumericVersion
  #define NumericVersion "0.2.15"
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
AppVerName=DegenHub {#AppVersion}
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
WizardStyle=modern dark hidebevels
WizardSizePercent=140,135
WizardBackColor=none
WizardImageBackColor=#171522
UsePreviousTasks=no
SetupIconFile=..\src\DegenHub.App\Assets\degenhub.ico
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageStretch=no
DisableWelcomePage=no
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
[LangOptions]
DialogFontName=Segoe UI
DialogFontSize=10
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "DegenHub preferences:"; Flags: unchecked
Name: "app_rmpcs"; Description: "Rusty's PC Toolkit - Windows maintenance and monitoring"; GroupDescription: "Optional apps (review after DegenHub is installed):"; Flags: unchecked
Name: "app_lootdrop"; Description: "LootDrop - free game discovery"; GroupDescription: "Optional apps (review after DegenHub is installed):"; Flags: unchecked
Name: "app_rustyllama"; Description: "RustyLlama - local and cloud AI management"; GroupDescription: "Optional apps (review after DegenHub is installed):"; Flags: unchecked
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[UninstallDelete]
; Created by in-app updates: the rollback copy and swap leftovers.
Type: filesandordirs; Name: "{app}\_previous-version"
Type: filesandordirs; Name: "{app}\_update-trash"
[Icons]
Name: "{autoprograms}\DegenHub"; Filename: "{app}\DegenHub.App.exe"
Name: "{autodesktop}\DegenHub"; Filename: "{app}\DegenHub.App.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\DegenHub.App.exe"; Description: "Open DegenHub"; Flags: nowait postinstall skipifsilent runasoriginaluser unchecked; Check: NoSelectedApps
Filename: "{app}\DegenHub.App.exe"; Parameters: "{code:SetupAppArguments}"; Description: "Review and install my selected apps"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: HasSelectedApps
[Messages]
SetupWindowTitle=DegenHub Beta Setup
WelcomeLabel1=Welcome to DegenHub
WelcomeLabel2=Bad Decisions. Great Software.%n%nYour Degenerates Inc. apps, together.%n%nChoose your preferences and optional apps, review the plan, then set up each selected app with its own confirmation.
SelectTasksDesc=Make it yours
SelectTasksLabel2=Choose shortcuts and optional apps. Nothing is preselected. Selected apps are reviewed in DegenHub after this setup finishes.
ReadyLabel1=Review your DegenHub preferences before installation.
FinishedHeadingLabel=Your hub is ready
FinishedLabel=DegenHub is installed. If you selected other apps, continue below to review their channels and native setup. Already installed apps are left in place.

[Code]
function HasSelectedApps: Boolean;
begin
  Result := (not WizardSilent) and (WizardIsTaskSelected('app_rmpcs') or
    WizardIsTaskSelected('app_lootdrop') or WizardIsTaskSelected('app_rustyllama'));
end;

function NoSelectedApps: Boolean;
begin
  Result := not HasSelectedApps;
end;

function SetupAppArguments(Param: String): String;
var
  Ids: String;
begin
  Ids := '';
  if WizardIsTaskSelected('app_rmpcs') then Ids := 'rmpcs,';
  if WizardIsTaskSelected('app_lootdrop') then Ids := Ids + 'lootdrop,';
  if WizardIsTaskSelected('app_rustyllama') then Ids := Ids + 'rustyllama,';
  if Length(Ids) > 0 then Delete(Ids, Length(Ids), 1);
  Result := '--setup-apps ' + Ids;
end;

procedure InitializeWizard;
begin
  { Let Inno style every control and Uninstall consistently. Never mix manual
    white text with native light fields. Preserve high-contrast and /NOSTYLE. }
  if IsDarkInstallMode then begin
    WizardForm.PageNameLabel.StyleElements := WizardForm.PageNameLabel.StyleElements - [seFont];
    WizardForm.WelcomeLabel1.StyleElements := WizardForm.WelcomeLabel1.StyleElements - [seFont];
    WizardForm.FinishedHeadingLabel.StyleElements := WizardForm.FinishedHeadingLabel.StyleElements - [seFont];
    WizardForm.PageNameLabel.Font.Color := $005FC7EA;
    WizardForm.WelcomeLabel1.Font.Color := $005FC7EA;
    WizardForm.FinishedHeadingLabel.Font.Color := $005FC7EA;
  end;
end;
