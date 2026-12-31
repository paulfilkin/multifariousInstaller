; A sample script written for the tests: every page the wizard has (TDD 5.1).  It turns the Welcome page on, offers
; "Don't create a Start Menu folder", has tasks in two groups and one in none, three languages of which one reads
; right to left, and two programs offered on the last page.  The files it installs are in Wizard\ beside it.
; Nothing here starts anything on its own: the tasks set registry values, and the programs are Windows' own.

[Setup]
AppId={{8F2B6C14-7A3D-4E59-9B0C-D1E5A7F3C926}
AppName=Sample Notes
AppVersion=1.2.3
AppPublisher=Example Works
AppPublisherURL=https://example.com/
DefaultDirName={autopf}\Sample Notes Wizard
DefaultGroupName=Sample Notes Wizard
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DisableWelcomePage=no
AllowNoIcons=yes
OutputDir=Wizard\Output
OutputBaseFilename=SampleNotesWizard

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"

[CustomMessages]
OpenNotes=Open the notes now
FileTypes=File types:
nl.FileTypes=Bestandstypen:

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Start with &Windows"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "notes"; Description: "Open .note files with Sample Notes"; GroupDescription: "{cm:FileTypes}"
Name: "tips"; Description: "Show a &tip each day"

[Files]
Source: "Wizard\Program\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\Sample Notes"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\Notes.txt"""; Comment: "Take notes"
Name: "{autodesktop}\Sample Notes"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\Notes.txt"""; Tasks: desktopicon

[Registry]
; The maker's key goes when the application's key inside it has gone, so it comes first: the uninstaller undoes the
; last entry first.
Root: HKCU; Subkey: "Software\Example Works"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Example Works\Sample Notes Wizard"; ValueType: string; ValueName: "InstallFolder"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Example Works\Sample Notes Wizard"; ValueType: string; ValueName: "Startup"; ValueData: "yes"; Tasks: startup
Root: HKCU; Subkey: "Software\Example Works\Sample Notes Wizard"; ValueType: string; ValueName: "NoteFiles"; ValueData: "yes"; Tasks: notes
Root: HKCU; Subkey: "Software\Example Works\Sample Notes Wizard"; ValueType: string; ValueName: "Tips"; ValueData: "yes"; Tasks: tips

[Run]
; Offered on the last page: one with a text of its own and one without.
Filename: "{sys}\notepad.exe"; Description: "{cm:OpenNotes}"; Flags: nowait postinstall skipifsilent
Filename: "{sys}\charmap.exe"; Flags: nowait postinstall skipifsilent
