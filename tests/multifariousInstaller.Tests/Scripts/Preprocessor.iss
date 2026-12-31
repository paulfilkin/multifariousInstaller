; A sample script written for the tests: every form of preprocessor line the reader supports (TDD 4.1).

; A name with a value, and one without.
#define AppName "Sample Notes"
#define Beta

; A default for a name the command line can give: /DAppVersion=2.0.0
#ifndef AppVersion
  #define AppVersion "1.2.3"
#endif

; Skipped, because the name is defined above.
#ifndef AppName
  #define AppName "Not this"
  #ifndef Inner
    #define AppVersion "0.0.0"
  #endif
#endif

; Defines Publisher and PublisherURL.
#include "Include\Publisher.iss"

[Setup]
AppName={#AppName}{#Beta}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#Publisher}
AppPublisherURL={#PublisherURL}
DefaultDirName={autopf}\{#AppName}
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename={#AppName}Setup-{#AppVersion}

[Run]
Filename: "{app}\SampleNotes.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: postinstall
