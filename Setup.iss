#define Title "私人定制"
#define AppVersion "1.6.0"
#ifndef Target
#define Target "publish"
#endif
#ifndef Out
#define Out "installer"
#endif
[Setup]
AppId={{B9A721A9-B9C2-47CD-9F28-26F1E2C19168}
AppName={#Title}
AppVersion={#AppVersion}
AppPublisher={#Title}
AppVerName={#Title} {#AppVersion}
VersionInfoVersion={#AppVersion}.0
Uninstallable=yes
UninstallDisplayName={#Title}
UninstallDisplayIcon={app}\QingTime.exe
DefaultDirName=E:\关机软件
DisableDirPage=no
DirExistsWarning=no
DefaultGroupName={#Title}
UsePreviousGroup=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
UsePreviousTasks=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=QingTime.ico
OutputDir={#Out}
OutputBaseFilename=私人定制-{#AppVersion}-x64
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=QingTime.exe,QingTime.dll
RestartApplications=no
UsePreviousAppDir=no
ChangesAssociations=no
[Languages]
Name: "zhcn"; MessagesFile: "ChineseSimplified.isl"
[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"
[Files]
Source: "{#Target}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[InstallDelete]
Type: files; Name: "{userdesktop}\轻时助手.lnk"; Check: WasInstalled
Type: files; Name: "{userprograms}\轻时助手\轻时助手.lnk"; Check: WasInstalled
Type: files; Name: "{userprograms}\轻时助手\卸载轻时助手.lnk"; Check: WasInstalled
Type: dirifempty; Name: "{userprograms}\轻时助手"; Check: WasInstalled
[Icons]
Name: "{group}\{#Title}"; Filename: "{app}\QingTime.exe"
Name: "{group}\卸载{#Title}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#Title}"; Filename: "{app}\QingTime.exe"; Tasks: desktopicon
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "QingTime"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "QingTime"; ValueData: """{app}\QingTime.exe"" --tray"; Check: EnableTrayStartup
[Run]
Filename: "{app}\QingTime.exe"; Description: "启动私人定制"; Flags: postinstall nowait skipifsilent
[UninstallRun]
Filename: "{app}\QingTime.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "QuitQingTime"
[UninstallDelete]
Type: files; Name: "{localappdata}\QingTime\profile.json"
Type: files; Name: "{localappdata}\QingTime\profile.json.tmp"
Type: files; Name: "{localappdata}\QingTime\power-*.audit"
Type: files; Name: "{localappdata}\QingTime\power-*.pending"
Type: files; Name: "{localappdata}\QingTime\power-*.audit.tmp"
Type: dirifempty; Name: "{localappdata}\QingTime"
[Code]
var
  StartInTray: Boolean;

function WasInstalled: Boolean;
begin
  Result := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B9A721A9-B9C2-47CD-9F28-26F1E2C19168}_is1');
end;
function InitializeSetup: Boolean;
begin
  { Read the previous choice before Setup writes the uninstall key. }
  StartInTray := (not WasInstalled) or
    RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'QingTime');
  Result := True;
end;
function EnableTrayStartup: Boolean;
begin
  Result := StartInTray;
end;
procedure InitializeWizard;
begin
  if not DirExists('E:\') then
    WizardForm.SelectDirLabel.Caption := '此电脑没有可用的 E 盘。请点“浏览”选择安装目录。';
end;
