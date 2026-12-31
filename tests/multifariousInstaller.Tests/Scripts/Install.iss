; A sample script written for the tests: what an installation makes (TDD 5.2).  Every section an installation acts
; on is here, and the files it installs are in Install\ beside it.  The tests add a folder with nothing in it, which
; a repository can't hold.

[Setup]
AppId={{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}
AppName=Sample Notes
AppVersion=1.2.3
AppPublisher=Example Works
AppPublisherURL=https://example.com/
AppSupportURL=https://example.com/support
AppComments=Notes, kept simple.
DefaultDirName={autopf}\Sample Notes
DefaultGroupName=Sample Notes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
AllowNoIcons=yes
ChangesAssociations=yes
UninstallDisplayIcon={app}\Notes.txt
OutputDir=Install\Output
OutputBaseFilename=SampleNotesInstall

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

[CustomMessages]
NoteType=Sample Notes note
nl.NoteType=Sample Notes-notitie

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Start with Windows"; Flags: unchecked
Name: "notes"; Description: "Open .note files"

[Files]
Source: "Install\Notes.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "Install\Program\*"; DestDir: "{app}\Program"; Flags: ignoreversion recursesubdirs createallsubdirs
; No ignoreversion: a file that is there is replaced unless it is a later version.
Source: "Install\Templates\*.note"; DestDir: "{app}\Templates"

[InstallDelete]
; What an earlier version left: files by a wildcard, a folder with what is in it, a shortcut, and a folder if it is
; empty.
Type: files; Name: "{app}\Old*.txt"
Type: filesandordirs; Name: "{app}\Cache"
Type: files; Name: "{group}\Old Notes.lnk"
Type: dirifempty; Name: "{app}\Drafts"

[UninstallDelete]
Type: files; Name: "{app}\*.log"
Type: filesandordirs; Name: "{app}\Cache"
Type: dirifempty; Name: "{app}"

[Icons]
Name: "{group}\Sample Notes"; Filename: "{app}\Program\SampleNotes.txt"; WorkingDir: "{app}"; IconFilename: "{app}\Notes.txt"; Parameters: "--open ""last note"""; Comment: "Take notes"
Name: "{autodesktop}\Sample Notes"; Filename: "{app}\Program\SampleNotes.txt"; Tasks: desktopicon
Name: "{userstartup}\Sample Notes"; Filename: "{app}\Program\SampleNotes.txt"; Parameters: "--tray"; Tasks: startup
Name: "{group}\Sample Notes on the web"; Filename: "https://example.com/notes"
Name: "{group}\Uninstall Sample Notes"; Filename: "{uninstallexe}"

[Registry]
; The uninstaller undoes the last entry first, so the maker's key comes before the application's key inside it: it
; is looked at when the application's key has gone.
Root: HKCU; Subkey: "Software\Example Works"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Example Works\Sample Notes"; ValueType: string; ValueName: "InstallFolder"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SampleNotes.note"; ValueType: string; ValueData: "{cm:NoteType}"; Flags: uninsdeletekey; Tasks: notes
Root: HKCU; Subkey: "Software\Classes\SampleNotes.note\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Program\SampleNotes.txt"" ""%1"""; Tasks: notes
Root: HKCU; Subkey: "Software\Classes\.note\OpenWithProgids"; ValueType: string; ValueName: "SampleNotes.note"; ValueData: ""; Flags: uninsdeletevalue; Tasks: notes

[Run]
; Run when the installation is done, without waiting.
Filename: "{app}\Program\SampleNotes.txt"; Flags: nowait
; Run and waited for, in a silent installation too.
Filename: "{app}\Program\Setup.txt"
; Offered on the last page: one with a text of its own and one without.
Filename: "{app}\Program\SampleNotes.txt"; Description: "{cm:LaunchProgram,Sample Notes}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Program\Readme.txt"; Flags: postinstall
