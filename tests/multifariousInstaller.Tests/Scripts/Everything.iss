; A sample script written for the tests: every section, parameter and flag the reader supports (TDD 4.2), with the
; preprocessor (TDD 4.1) and an included file.  It installs nothing that exists.

#define AppName "Sample Notes"
; Passed to the compiler for a release; this is the default.
#ifndef AppVersion
  #define AppVersion "1.2.3"
#endif
#define AppExe "SampleNotes.exe"
#define Edition

[Setup]
AppId={{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}
AppName={#AppName}{#Edition}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
VersionInfoVersion={#AppVersion}.0
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=SampleNotesSetup-{#AppVersion}
PrivilegesRequired=lowest

; [Languages], and the sample's own texts in each.
#include "Include\Languages.iss"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "{cm:RunAtStartup}"; GroupDescription: "{cm:Options}"; Flags: unchecked
Name: "notes"; Description: "{cm:OpenNotes}"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "icon.ico"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
Type: files; Name: "{app}\samplenotes-old.exe"
Type: filesandordirs; Name: "{app}\cache"
Type: dirifempty; Name: "{group}"

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; IconFilename: "{app}\icon.ico"; Parameters: "--open ""last note"""; Comment: "Take notes"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: startup and not desktopicon
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"; Tasks: (desktopicon or startup)

[Registry]
Root: HKCU; Subkey: "Software\Classes\SampleNotes.note"; ValueType: string; ValueData: "{cm:NoteType}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SampleNotes.note\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\.note\OpenWithProgids"; ValueType: none; ValueName: "SampleNotes.note"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.note"; Flags: uninsdeletekeyifempty
Root: HKLM; Subkey: "Software\Example Works\{#AppName}"; ValueType: string; ValueName: "OpensNotes"; ValueData: "1"; Tasks: notes

[Run]
; Offered on the last page.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent; Check: not WasRunning
; After an update that closed the program, start it again.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WasRunning and IsSilent

[Code]
// The functions the [Run] entries ask.
var
  Running: Boolean;

function WasRunning: Boolean;
begin
  Result := Running;
end;

function IsSilent: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:RELAUNCH|no}') = 'yes');
end;
