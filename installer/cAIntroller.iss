; Inno Setup 6 script for cAIntroller (per-user Windows x64 installer).
#ifndef AppVersion
  #define AppVersion "local build"
#endif
#ifndef SourceDir
  #define SourceDir "..\pkg\cAIntroller"
#endif
#ifndef OutputDir
  #define OutputDir ".."
#endif

[Setup]
AppId={{E6F4E7B2-7C8A-4D59-9B61-3C41C6D58F12}
AppName=cAIntroller
AppVersion={#AppVersion}
AppPublisher=NathanNeurotic
AppPublisherURL=https://github.com/NathanNeurotic/cAIntroller
AppSupportURL=https://github.com/NathanNeurotic/cAIntroller/issues
DefaultDirName={localappdata}\cAIntroller
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesEnvironment=yes
CloseApplications=yes
RestartApplications=no
SetupIconFile=..\assets\caintroller.ico
UninstallDisplayIcon={app}\cAIntroller-gui.exe
OutputDir={#OutputDir}
OutputBaseFilename=cAIntroller-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\cAIntroller"; Filename: "{app}\cAIntroller-gui.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\cAIntroller"; Filename: "{app}\cAIntroller-gui.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\cAIntroller-gui.exe"; Description: "Launch cAIntroller"; Flags: nowait postinstall skipifsilent
Filename: "{app}\cAIntroller-gui.exe"; Parameters: "{code:RelaunchInTrayParams}"; Flags: nowait postinstall skipifnotsilent; Check: ShouldRelaunchInTray
Filename: "{app}\cAIntroller-gui.exe"; Parameters: "{code:RelaunchNormalParams}"; Flags: nowait postinstall skipifnotsilent; Check: ShouldRelaunchNormal

[Code]
function NormalizePathEntry(S: string): string;
var
  LocalAppData: string;
begin
  Result := Trim(S);
  if (Length(Result) >= 2) and (Result[1] = '"') and (Result[Length(Result)] = '"') then
    Result := Trim(Copy(Result, 2, Length(Result) - 2));
  Result := Lowercase(Result);
  LocalAppData := Lowercase(ExpandConstant('{localappdata}'));
  StringChangeEx(Result, '%localappdata%', LocalAppData, True);
  while (Length(Result) > 3) and (Result[Length(Result)] = '\') do
    Delete(Result, Length(Result), 1);
end;

procedure AddDirToUserPath(Dir: string);
var
  OrigPath, BasePath, Remaining, Entry, NormDir, CleanDir, NewPath: string;
  SemiPos: Integer;
begin
  CleanDir := Trim(Dir);
  while (Length(CleanDir) > 3) and (CleanDir[Length(CleanDir)] = '\') do
    Delete(CleanDir, Length(CleanDir), 1);
  NormDir := NormalizePathEntry(CleanDir);

  if not RegQueryStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', OrigPath) then
    OrigPath := '';

  Remaining := OrigPath;
  while Length(Remaining) > 0 do
  begin
    SemiPos := Pos(';', Remaining);
    if SemiPos > 0 then
    begin
      Entry := Copy(Remaining, 1, SemiPos - 1);
      Delete(Remaining, 1, SemiPos);
    end
    else
    begin
      Entry := Remaining;
      Remaining := '';
    end;
    if NormalizePathEntry(Entry) = NormDir then
      Exit;
  end;

  BasePath := Trim(OrigPath);
  while (Length(BasePath) > 0) and ((BasePath[Length(BasePath)] = ';') or (BasePath[Length(BasePath)] = ' ')) do
    Delete(BasePath, Length(BasePath), 1);

  if Length(BasePath) = 0 then
    NewPath := CleanDir
  else
    NewPath := BasePath + ';' + CleanDir;

  RegWriteExpandStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', NewPath);
end;

procedure RemoveDirFromUserPath(Dir: string);
var
  OrigPath, Remaining, Entry, NormDir, NewPath: string;
  SemiPos: Integer;
  Found: Boolean;
begin
  NormDir := NormalizePathEntry(Dir);
  if not RegQueryStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', OrigPath) then
    Exit;

  Found := False;
  NewPath := '';
  Remaining := OrigPath;
  while Length(Remaining) > 0 do
  begin
    SemiPos := Pos(';', Remaining);
    if SemiPos > 0 then
    begin
      Entry := Copy(Remaining, 1, SemiPos - 1);
      Delete(Remaining, 1, SemiPos);
    end
    else
    begin
      Entry := Remaining;
      Remaining := '';
    end;
    if Length(Trim(Entry)) > 0 then
    begin
      if NormalizePathEntry(Entry) = NormDir then
        Found := True
      else
      begin
        if Length(NewPath) > 0 then
          NewPath := NewPath + ';';
        NewPath := NewPath + Entry;
      end;
    end;
  end;

  if not Found then
    Exit;

  RegWriteExpandStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', NewPath);
end;

procedure StopRunningInstance(Dir: string);
var
  CliExe: string;
  ResultCode, Waited: Integer;
begin
  if not CheckForMutexes('Local\cAIntroller-Bridge') then
    Exit;
  CliExe := AddBackslash(Dir) + 'caintroller.exe';
  if FileExists(CliExe) then
    Exec(CliExe, 'stop', Dir, SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Waited := 0;
  while (Waited < 40) and CheckForMutexes('Local\cAIntroller-Bridge') do
  begin
    Sleep(100);
    Waited := Waited + 1;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningInstance(ExpandConstant('{app}'));
  if CheckForMutexes('Local\cAIntroller-Bridge') then
    Result := 'cAIntroller is still running. Finish any board update and quit before installing.'
  else
    Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    AddDirToUserPath(ExpandConstant('{app}'));
end;

function HasCmdSwitch(SwitchName: string): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if Lowercase(ParamStr(I)) = Lowercase(SwitchName) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function ShouldRelaunchInTray(): Boolean;
begin
  Result := HasCmdSwitch('/RELAUNCH') and HasCmdSwitch('/TRAY');
end;

function ShouldRelaunchNormal(): Boolean;
begin
  Result := HasCmdSwitch('/RELAUNCH') and (not HasCmdSwitch('/TRAY'));
end;

function IsValidComPort(S: string): Boolean;
var
  I: Integer;
begin
  Result := False;
  if (Length(S) < 4) or (Uppercase(Copy(S, 1, 3)) <> 'COM') then
    Exit;
  for I := 4 to Length(S) do
  begin
    if (S[I] < '0') or (S[I] > '9') then
      Exit;
  end;
  Result := True;
end;

function GetRelaunchPort(): string;
var
  I: Integer;
  P, Val: string;
begin
  Result := '';
  for I := 1 to ParamCount do
  begin
    P := ParamStr(I);
    if Copy(Lowercase(P), 1, 6) = '/port=' then
    begin
      Val := Copy(P, 7, MaxInt);
      if IsValidComPort(Val) then
      begin
        Result := Uppercase(Val);
        Exit;
      end;
    end;
  end;
end;

function RelaunchInTrayParams(Param: string): string;
var
  Port: string;
begin
  Port := GetRelaunchPort();
  if Length(Port) > 0 then
    Result := '--tray ' + Port
  else
    Result := '--tray';
end;

function RelaunchNormalParams(Param: string): string;
begin
  Result := GetRelaunchPort();
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopRunningInstance(ExpandConstant('{app}'))
  else if CurUninstallStep = usPostUninstall then
  begin
    RemoveDirFromUserPath(ExpandConstant('{app}'));
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'cAIntroller');
  end;
end;
