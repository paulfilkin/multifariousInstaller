; A sample script written for the tests of [Code] (TDD 4.6): every event, support function and constant the
; interpreter has, with imports from Windows' libraries, a loop that is left with Break, and a message box whose
; second button is the default.  The files it installs are in Code\ beside it.  What it logs is what the tests read.
; A test that installs for real gives it an id, a registry key and a mutex of its own (/DAppId, /DSettingsKey,
; /DRunningMutex).

#ifndef AppId
#define AppId "{{5C0E7A31-2B4D-4F86-A9C1-7E3D5B8F2A64}"
#endif
#ifndef SettingsKey
#define SettingsKey "Software\Example Works\Sample Notes Code"
#endif
#ifndef RunningMutex
#define RunningMutex "ExampleWorksSampleNotesCodeRunning"
#endif

[Setup]
AppId={#AppId}
AppName=Sample Notes
AppVersion=3.1.0
AppPublisher=Example Works
DefaultDirName={autopf}\Sample Notes Code
DefaultGroupName=Sample Notes Code
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DisableWelcomePage=no
AppMutex={#RunningMutex}
OutputDir=Code\Output
OutputBaseFilename=SampleNotesCode

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
RemoveNotes=Remove the notes you have written too?
NotesStay=They are in the folder Written, which stays if you answer No.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"
Name: "startup"; Description: "Start with &Windows"; Flags: unchecked
Name: "tips"; Description: "Show a &tip each day"; Flags: unchecked

[Files]
Source: "Code\Program\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\Sample Notes"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\Notes.txt"""

[Registry]
Root: HKCU; Subkey: "{#SettingsKey}"; ValueType: string; ValueName: "InstallFolder"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "{#SettingsKey}"; ValueType: string; ValueName: "Tips"; ValueData: "yes"; Tasks: tips

[Run]
; The first is offered on the last page unless the program was open when setup started.  The second is started
; only by a silent installation over a program that was open, which no test's is.
Filename: "{sys}\notepad.exe"; Description: "Open the notes now"; Flags: nowait postinstall skipifsilent; Check: not WasOpen
Filename: "{sys}\charmap.exe"; Flags: nowait; Check: WasOpen and IsQuiet

[Code]
const
  RunningMutex = '{#RunningMutex}';
  SettingsKey = '{#SettingsKey}';
  ReadAccess = $00100000;
  Turns = 20;
  Blank = #32;

var
  Open: Boolean;
  PagesShown: LongInt;
  Earlier: String;

{ Windows' own functions, each from a library in Windows' system folder. }
function OpenMutex(Access: DWORD; Inherit: BOOL; Name: String): THandle;
  external 'OpenMutexW@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function TextLength(Text: String): Integer;
  external 'lstrlenW@kernel32.dll stdcall';
function Ticks: Cardinal;
  external 'GetTickCount@kernel32.dll stdcall';

// The functions the [Run] entries ask.
function WasOpen: Boolean;
begin
  Result := Open;
end;

function IsQuiet: Boolean;
begin
  Result := WizardSilent;
end;

(* Whether the program is open now: its mutex is there.  Asked through Windows as well, to see the two agree. *)
function IsOpen: Boolean;
var
  Mutex: THandle;
begin
  Result := CheckForMutexes(RunningMutex);
  Mutex := OpenMutex(ReadAccess, False, RunningMutex);
  if Mutex <> 0 then
  begin
    if not CloseHandle(Mutex) then
      Log('The mutex could not be closed');
  end
  else if Result then
    Log('The mutex is there and could not be opened');
end;

{ Waits for the program to close, a little at a time, and gives how many turns it waited. }
function WaitedFor: Integer;
var
  Turn: Integer;
begin
  Result := 0;
  for Turn := 1 to Turns do
  begin
    if not IsOpen then
      Break;
    Sleep(10);
    Result := Turn;
  end;
end;

function PageName(Page: Integer): String;
begin
  Result := 'page ' + IntToStr(Page);
  if Page = wpWelcome then
  begin
    Result := 'Welcome';
    Exit;
  end;
  if Page = wpLicense then Result := 'License'
  else if Page = wpPassword then Result := 'Password'
  else if Page = wpInfoBefore then Result := 'Information'
  else if Page = wpUserInfo then Result := 'User Information'
  else if Page = wpSelectDir then Result := 'Select Destination Location'
  else if Page = wpSelectComponents then Result := 'Select Components'
  else if Page = wpSelectProgramGroup then Result := 'Select Start Menu Folder'
  else if Page = wpSelectTasks then Result := 'Select Additional Tasks'
  else if Page = wpReady then Result := 'Ready to Install'
  else if Page = wpPreparing then Result := 'Preparing to Install'
  else if Page = wpInstalling then Result := 'Installing'
  else if Page = wpInfoAfter then Result := 'Information after'
  else if Page = wpFinished then Result := 'Finished';
end;

{ What the functions for texts give, on one line of the log. }
procedure LogTexts;
var
  Folder, Name: String;
  Count, Spaces: Integer;
begin
  Folder := AddBackslash(RemoveQuotes('"C:\Example Works"')) + 'Notes.txt';
  Name := Copy(Folder, Length(ExtractFileDir(Folder)) + 2, 5);
  Count := StrToIntDef(Trim('  12  '), 0) + Pos('Works', Folder);

  Spaces := 0;
  while Pos(Blank, Folder) > 0 do
  begin
    Folder := Copy(Folder, 1, Pos(Blank, Folder) - 1) + '_' + Copy(Folder, Pos(Blank, Folder) + 1, Length(Folder));
    Spaces := Spaces + 1;
  end;

  repeat
    Count := Count * 2;
  until Count > 90;

  Log('Texts: ' + UpperCase(Name) + Blank + LowerCase(Name) + Blank + IntToStr(Count) + Blank +
    IntToStr(TextLength(Folder)) + Blank + IntToStr(Spaces) + Blank + Folder);
end;

function Ticked(Task: String): String;
begin
  if WizardIsTaskSelected(Task) then
    Result := Task + ' ticked'
  else
    Result := Task + ' not ticked';
end;

function InitializeSetup: Boolean;
var
  Running: LongWord;
begin
  Open := IsOpen;
  Log('Switches: ' + IntToStr(ParamCount) + ', the first ' + ParamStr(1));
  LogTexts;
  Running := Ticks;
  if Running = 0 then
    Log('Windows has only just started');

  if RegQueryStringValue(HKCU, SettingsKey, 'InstallFolder', Earlier) then
    Log('An earlier installation is in ' + Earlier)
  else if RegQueryStringValue(HKLM, SettingsKey, 'InstallFolder', Earlier) then
    Log('An earlier installation for all users is in ' + Earlier)
  else
    Log('No earlier installation');

  // /REFUSE=yes stops setup here.
  Result := ExpandConstant('{param:REFUSE|no}') <> 'yes';
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  PagesShown := PagesShown + 1;
  Log('Page: ' + PageName(CurPageID));

  { A silent installation given /TIPS=yes ticks the tips and unticks the desktop shortcut. }
  if (CurPageID = wpSelectTasks) and WizardSilent and (ExpandConstant('{param:TIPS|no}') = 'yes') then
    WizardSelectTasks('tips,!desktopicon');
  if CurPageID = wpReady then
    Log('Tasks: ' + Ticked('desktopicon') + ', ' + Ticked('startup') + ', ' + Ticked('tips'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ExitCode: Integer;
  Cache: String;
begin
  if CurStep = ssInstall then
  begin
    // An earlier version's cache goes, whatever is in it, and a file it left.
    Cache := ExpandConstant('{app}\Cache');
    if DirExists(Cache) then
      if DelTree(Cache, True, True, True) then
        Log('Removed ' + Cache);
    if FileExists(ExpandConstant('{app}\Old.txt')) and DeleteFile(ExpandConstant('{app}\Old.txt')) then
      Log('Removed Old.txt');
  end;

  if CurStep = ssPostInstall then
  begin
    if Exec(ExpandConstant('{sys}\cmd.exe'), '/C exit 3', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      Log('The command gave ' + IntToStr(ExitCode))
    else
      Log('The command could not be started');
  end;

  if CurStep = ssDone then
  begin
    Log('Pages shown: ' + IntToStr(PagesShown));
    { /OPENNOTES=yes opens the notes as the person who started setup. }
    if ExpandConstant('{param:OPENNOTES|no}') = 'yes' then
      ExecAsOriginalUser(ExpandConstant('{sys}\notepad.exe'), '"' + ExpandConstant('{app}\Notes.txt') + '"',
        ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ExitCode);
  end;
end;

procedure DeinitializeSetup;
begin
  if Open then
    Log('The program was open when setup started')
  else
    Log('The program was not open when setup started');
end;

function InitializeUninstall: Boolean;
begin
  // Nothing is removed while the program is open, once it has been waited for.
  Result := WaitedFor < Turns;
  if not Result then
    Log('The program is still open');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Written: String;
begin
  Written := ExpandConstant('{app}\Written');
  if (CurUninstallStep = usUninstall) and DirExists(Written) then
  begin
    { A silent uninstallation asks nothing, and leaves the notes. }
    if UninstallSilent then
      Log('The notes in ' + Written + ' stay')
    else if MsgBox(ExpandConstant('{cm:RemoveNotes}') + #13#10#13#10 + ExpandConstant('{cm:NotesStay}'),
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(Written, True, True, True);
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    if FileExists(ExpandConstant('{app}\Notes.txt')) then
      Log('The notes are still there')
    else
      Log('The notes have gone');
  end;
end;
