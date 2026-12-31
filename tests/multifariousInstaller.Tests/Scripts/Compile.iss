; A sample script written for the tests: what the compiler makes an installer from (TDD 7).  Its [Files] has a
; source of each form, and the files they name are in Compile\ beside it.  The tests add what a repository can't
; hold: the icon, a hidden file and the folders with nothing in them.

[Setup]
AppName=Sample Notes
AppVersion=1.2.3
AppPublisher=Example Works
AppCopyright=Copyright Example Works
DefaultDirName={autopf}\Sample Notes
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Compile\Output
OutputBaseFilename=SampleNotesSetup-1.2.3
SetupIconFile=Compile\Notes.ico
VersionInfoVersion=1.2.3.0
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

[Files]
; One file.
Source: "Compile\Licence.txt"; DestDir: "{app}"; Flags: ignoreversion
; Every file of a folder and of the folders in it, with the folders that hold none.
Source: "Compile\Program\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; The files of one folder whose names end the same way.
Source: "Compile\Templates\*.note"; DestDir: "{app}\Templates"; Flags: ignoreversion
; A name with one letter left open.
Source: "Compile\Templates\Plai?.txt"; DestDir: "{app}\Templates"
; One name, looked for in the folder and in every folder below it.
Source: "Compile\Program\Index.txt"; DestDir: "{app}\Indexes"; Flags: recursesubdirs
