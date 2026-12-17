; Inno Setup script for Stacks for Windows.
; Built by GitHub Actions: iscc /DAppVersion=x.y.z installer\Stacks.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{8C3B0E4A-5B7F-4E2B-9C6A-2F1D7E9A4B11}
AppName=Stacks
AppVersion={#AppVersion}
AppVerName=Stacks {#AppVersion}
AppPublisher=Stacks for Windows
AppPublisherURL=https://github.com/xNadZzzZx/windows-stacks
AppSupportURL=https://github.com/xNadZzzZx/windows-stacks/issues
VersionInfoVersion={#AppVersion}
; Per-user install, no administrator rights needed
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Stacks for Windows
; never reuse an older install folder (an earlier version's file there can be locked)
UsePreviousAppDir=no
DisableProgramGroupPage=yes
UninstallDisplayName=Stacks
UninstallDisplayIcon={app}\Stacks.exe
SetupIconFile=..\Stacks.ico
OutputDir=..\dist
OutputBaseFilename=Stacks-Setup-v{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Close a running Stacks before replacing it (updates)
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "startup"; Description: "Start Stacks when Windows starts (it lives in the hidden icons by the clock)"
Name: "explorermenu"; Description: "Add ""Make a Stack"" when right-clicking a folder in File Explorer"

[Files]
Source: "..\Stacks.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Stacks"; Filename: "{app}\Stacks.exe"; Parameters: "--settings"; Comment: "Stacks settings"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Stacks"; ValueData: """{app}\Stacks.exe"" --tray"; Tasks: startup; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\Directory\shell\MakeStack"; ValueType: string; ValueName: ""; ValueData: "Make a Stack"; Tasks: explorermenu; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Directory\shell\MakeStack"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\Stacks.exe"",0"; Tasks: explorermenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\MakeStack\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Stacks.exe"" --create ""%1"""; Tasks: explorermenu

[Run]
Filename: "{app}\Stacks.exe"; Parameters: "--settings"; Description: "Open Stacks now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Stacks.exe"; Parameters: "--quit"; Flags: runhidden skipifdoesntexist; RunOnceId: "QuitStacks"

; Also remove the startup entry and "Make a Stack" menu if they were turned on from Settings
[Code]
// Stacks lives in the tray (no normal window), so Windows can't ask it to close.
// Before copying files, ask the installed copy to quit itself, then wait for it.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\Stacks.exe');
  if FileExists(Exe) then
  begin
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(2000);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Stacks');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\shell\MakeStack');
  end;
end;
