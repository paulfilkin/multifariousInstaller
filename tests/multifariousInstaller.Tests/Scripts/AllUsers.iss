; A sample script written for the tests: an installation for everyone who uses the computer (TDD 5.4).  Setup needs
; administrator rights for it, and Windows asks a person for those, so no test installs from it: it is compiled, its
; pages are looked at, and it is installed by hand.  It writes under HKLM, and offers one of Windows' own programs on
; the last page, which runs as the person who started setup and not with administrator rights.  The file it installs
; is in AllUsers\ beside it.

[Setup]
AppId={{3A9E5D27-6B14-4C8F-A2D0-7E1F9B3C5A48}
AppName=Sample Notes
AppVersion=1.2.3
AppPublisher=Example Works
DefaultDirName={autopf}\Sample Notes All Users
DefaultGroupName=Sample Notes All Users
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=AllUsers\Output
OutputBaseFilename=SampleNotesAllUsers

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"

[Files]
Source: "AllUsers\Notes.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Sample Notes"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\Notes.txt"""; Comment: "Take notes"

[Registry]
; The maker's key goes when the application's key inside it has gone, so it comes first: the uninstaller undoes the
; last entry first.
Root: HKLM; Subkey: "Software\Example Works"; Flags: uninsdeletekeyifempty
Root: HKLM; Subkey: "Software\Example Works\Sample Notes All Users"; ValueType: string; ValueName: "InstallFolder"; ValueData: "{app}"; Flags: uninsdeletekey

[Run]
; Offered on the last page.
Filename: "{sys}\notepad.exe"; Description: "Open Notepad"; Flags: nowait postinstall skipifsilent
