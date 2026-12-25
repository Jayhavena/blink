; Inno Setup 6.3+ (Unicode). Compile with build.ps1 against a fresh,
; self-contained win-x64 publish of windows/Trial, never a user's data folder.
#ifndef BlinkVersion
  #error BlinkVersion is missing. Run build.ps1.
#endif
#ifndef PublishDir
  #error PublishDir is missing. Run build.ps1.
#endif
#ifndef InstallerOutputDir
  #error InstallerOutputDir is missing. Run build.ps1.
#endif

#define BlinkAppId "Jayhavena.Blink.Workbench"
#define BlinkExe "BlinkTrial.exe"

[Setup]
AppId={#BlinkAppId}
AppName=Blink
AppVersion={#BlinkVersion}
AppPublisher=Jayhavena
DefaultDirName={localappdata}\Programs\Blink
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
UsePreviousAppDir=yes
UsePreviousTasks=yes
AppMutex=Local\Blink.Workbench.Running
CloseApplications=no
RestartApplications=no
UninstallDisplayName=Blink
UninstallDisplayIcon={app}\{#BlinkExe}
SetupIconFile=..\Trial\Blink.ico
InfoAfterFile=Pin-guide.txt
OutputDir={#InstallerOutputDir}
OutputBaseFilename=Blink-{#BlinkVersion}-Setup-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut / 创建桌面快捷方式"; GroupDescription: "Shortcuts / 快捷入口"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Blink"; Filename: "{app}\{#BlinkExe}"; WorkingDir: "{app}"; AppUserModelID: "{#BlinkAppId}"
Name: "{userdesktop}\Blink"; Filename: "{app}\{#BlinkExe}"; WorkingDir: "{app}"; AppUserModelID: "{#BlinkAppId}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#BlinkExe}"; Description: "Launch Blink / 打开 Blink"; Flags: nowait postinstall skipifsilent

[Code]
// 0.3.0 portable builds already use the wake event but do not have the
// installer mutex. Never force-exit a running capture window or lose its draft.
function OpenEventW(DesiredAccess: LongWord; InheritHandle: LongWord; Name: String): LongWord;
  external 'OpenEventW@kernel32.dll stdcall';
function CloseHandle(Handle: LongWord): LongWord;
  external 'CloseHandle@kernel32.dll stdcall';

function TrialRunning: Boolean;
var
  Wake: LongWord;
begin
  Wake := OpenEventW($00100000, 0, 'Local\Blink.QuickTrial.Wake');
  if Wake = 0 then
  begin
    // Missing event (ERROR_FILE_NOT_FOUND) is the only safe negative.
    Result := DLLGetLastError <> 2;
  end
  else
  begin
    CloseHandle(Wake);
    Result := True;
  end;
end;

function RunningMessage: String;
begin
  Result := 'Blink is still running. Save your work and use the tray menu to exit Blink, then retry.' + #13#10 +
    'Blink 仍在运行，请保存内容并从托盘菜单退出 Blink 后重试。';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if TrialRunning then
    Result := RunningMessage;
end;

function InitializeUninstall: Boolean;
begin
  Result := not TrialRunning;
  if not Result then
    MsgBox(RunningMessage, mbError, MB_OK);
end;
