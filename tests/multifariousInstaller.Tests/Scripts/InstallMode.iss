; A sample script written for the tests: the question of who to install for (TDD 5.4).  Its own way is for the person
; running setup, and it has the person asked, so setup shows the question, with three languages of which one reads
; right to left.  Over an earlier installation setup takes that one's way and asks nothing.  The file it installs is
; in InstallMode\ beside it.

[Setup]
AppId={{C4D7E1A6-92B3-4F5E-8D60-1B7A3E9F2C54}
AppName=Sample Notes
AppVersion=1.2.3
AppPublisher=Example Works
DefaultDirName={autopf}\Sample Notes Either Way
DefaultGroupName=Sample Notes Either Way
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UsePreviousPrivileges=yes
OutputDir=InstallMode\Output
OutputBaseFilename=SampleNotesEitherWay

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"

[Files]
Source: "InstallMode\Notes.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Sample Notes"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\Notes.txt"""; Comment: "Take notes"
