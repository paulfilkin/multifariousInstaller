; A sample script written for the tests: an installer's languages and their texts (TDD 4.5).  It has a language from
; each place a message file can be, a right-to-left language, a translation that lacks a message, and the script's
; own texts in both forms.  Its version is not numbers alone, so the setup exe's is 0.0.0.0 (TDD 7.1).  It installs
; nothing that exists.

[Setup]
AppId={{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}
AppName=Sample Notes
AppVersion=1.2.3-beta
DefaultDirName={autopf}\Sample Notes
DefaultGroupName={cm:GroupName}
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
; Bundled with the compiler.
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl"
; The script's own, beside it.
Name: "sample"; MessagesFile: "Messages\Sample.isl"

[CustomMessages]
; For every language.
GroupName=Sample Notes
NoteType=Sample Notes note
OpenWith=Open %1 files with %2,%nand list %1 files in %2
Saving=Half the size: 50%% smaller
; For one language, over the text above.
nl.NoteType=Sample Notes-notitie
sample.OpenWith=%2 opens %1 files
; A text of the message files, replaced for every language and then for one.
CreateDesktopIcon=Put Sample Notes on the &desktop
sample.CreateDesktopIcon=Desktop shortcut, please

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "notes"; Description: "{cm:OpenWith,.note,Sample Notes}"

[Registry]
Root: HKCU; Subkey: "Software\Classes\SampleNotes.note"; ValueType: string; ValueData: "{cm:NoteType}"; Tasks: notes

[Run]
Filename: "{app}\SampleNotes.exe"; Description: "{cm:LaunchProgram,Sample Notes}"; Flags: postinstall
Filename: "{app}\SampleNotes.exe"; Description: "{cm:Saving}"; Flags: postinstall
