#ifndef ProductVersion
  #error "ProductVersion is required"
#endif
#ifndef PublishDir
  #error "PublishDir is required"
#endif
#ifndef IconFile
  #error "IconFile is required"
#endif

[Setup]
AppId=Shortpad.Anonymity
AppName=Shortpad
AppVersion={#ProductVersion}
AppPublisher=Anonymity
DefaultDirName={localappdata}\Programs\Shortpad
DefaultGroupName=Shortpad
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\Shortpad.exe
OutputBaseFilename=Shortpad-{#ProductVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
; 用户插件和程序旁的数据路径配置由用户管理。
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "\Plugins\*,\settings.ini"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Shortpad"; Filename: "{app}\Shortpad.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall Shortpad"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Shortpad"; Filename: "{app}\Shortpad.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Shortpad.exe"; Description: "Launch Shortpad"; Flags: nowait postinstall skipifsilent

[Code]
function ShortpadRunning: Boolean;
var
  Locator, Service, Processes: Variant;
begin
  { 无法确认进程状态时阻止覆盖，避免替换正在使用的文件。 }
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('', 'root\CIMV2');
    Processes := Service.ExecQuery('SELECT Name FROM Win32_Process WHERE Name = ''Shortpad.exe''');
    Result := Processes.Count > 0;
  except
    Result := True;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if ShortpadRunning then
    Result := 'Please exit all Shortpad instances from the notification area, then retry. If Shortpad is not running, check that Windows Management Instrumentation is available.';
end;

function InitializeUninstall: Boolean;
begin
  Result := not ShortpadRunning;
  if not Result then
    SuppressibleMsgBox('Please exit Shortpad before uninstalling. Windows Management Instrumentation must be available to verify this.', mbError, MB_OK, IDOK);
end;
