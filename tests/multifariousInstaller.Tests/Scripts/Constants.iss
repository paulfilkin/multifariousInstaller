; A sample script written for the tests: every constant the reader supports (TDD 4.4).

[Setup]
AppId={{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}
AppName=Sample Notes
AppVersion=1.2.3
DefaultDirName={param:Dir|{autopf}\Sample Notes}
ArchitecturesInstallIn64BitMode=x64compatible

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Run]
Filename: "{app}\SampleNotes.exe"; Description: "{cm:LaunchProgram,Sample Notes}"; Flags: postinstall
Filename: "{sys}\cmd.exe"; Description: "{cm:Made,{app},{param:Edition|{{standard}}"; Flags: postinstall

[Icons]
Name: "{group}\Uninstall"; Filename: "{uninstallexe}"

[InstallDelete]
; The installation.
Type: files; Name: "{app}\old.txt"
Type: files; Name: "{group}\old.lnk"
Type: files; Name: "{src}\old.txt"
Type: files; Name: "{tmp}\old.txt"
; Windows' folders.
Type: files; Name: "{win}\old.txt"
Type: files; Name: "{sys}\old.txt"
Type: files; Name: "{sysnative}\old.txt"
Type: files; Name: "{syswow64}\old.txt"
Type: files; Name: "{sd}\old.txt"
Type: files; Name: "{commonpf}\old.txt"
Type: files; Name: "{commonpf32}\old.txt"
Type: files; Name: "{commonpf64}\old.txt"
Type: files; Name: "{commoncf}\old.txt"
Type: files; Name: "{commoncf32}\old.txt"
Type: files; Name: "{commoncf64}\old.txt"
Type: files; Name: "{commonfonts}\old.ttf"
; One person's folders and everyone's.
Type: files; Name: "{localappdata}\old.txt"
Type: files; Name: "{userappdata}\old.txt"
Type: files; Name: "{commonappdata}\old.txt"
Type: files; Name: "{usercf}\old.txt"
Type: files; Name: "{userpf}\old.txt"
Type: files; Name: "{userfonts}\old.ttf"
Type: files; Name: "{userfavorites}\old.url"
Type: files; Name: "{usersavedgames}\old.sav"
Type: files; Name: "{usersendto}\old.lnk"
Type: files; Name: "{userdesktop}\old.lnk"
Type: files; Name: "{commondesktop}\old.lnk"
Type: files; Name: "{userdocs}\old.txt"
Type: files; Name: "{commondocs}\old.txt"
Type: files; Name: "{userprograms}\old.lnk"
Type: files; Name: "{commonprograms}\old.lnk"
Type: files; Name: "{userstartmenu}\old.lnk"
Type: files; Name: "{commonstartmenu}\old.lnk"
Type: files; Name: "{userstartup}\old.lnk"
Type: files; Name: "{commonstartup}\old.lnk"
Type: files; Name: "{usertemplates}\old.txt"
Type: files; Name: "{commontemplates}\old.txt"
; The per-user folder in a per-user installation, everyone's otherwise.
Type: files; Name: "{autoappdata}\old.txt"
Type: files; Name: "{autocf}\old.txt"
Type: files; Name: "{autocf32}\old.txt"
Type: files; Name: "{autocf64}\old.txt"
Type: files; Name: "{autodesktop}\old.lnk"
Type: files; Name: "{autodocs}\old.txt"
Type: files; Name: "{autofonts}\old.ttf"
Type: files; Name: "{autopf}\old.txt"
Type: files; Name: "{autopf32}\old.txt"
Type: files; Name: "{autopf64}\old.txt"
Type: files; Name: "{autoprograms}\old.lnk"
Type: files; Name: "{autostartmenu}\old.lnk"
Type: files; Name: "{autostartup}\old.lnk"
Type: files; Name: "{autotemplates}\old.txt"

[CustomMessages]
; The text of the constant above that has constants inside it.
Made=Made in %1, the %2 edition
