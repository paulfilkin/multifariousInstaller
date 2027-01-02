; multifariousInstaller's own installer, which multifariousInstaller makes (TDD 13).
;
; Build first, from the repository's folder:
;   dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release -r win-x64 --self-contained true
; then:
;   multifariousInstaller\bin\Release\net10.0-windows\win-x64\publish\mic.exe multifariousInstaller\multifariousInstaller.iss
;
; The installer goes to Releases\ (untracked).  The version is on four lines below, written out on each because the
; release tool changes them there, and is <Version> in the three project files too: a test fails when they differ.
; Never change AppId: setup finds an earlier installation by it and upgrades that one.

[Setup]
AppName=multifariousInstaller
AppVersion=0.1.0
AppVerName=multifariousInstaller 0.1.0
VersionInfoVersion=0.1.0.0
VersionInfoDescription=multifariousInstaller Setup
AppComments=Builds Windows installers from Inno Setup scripts.
AppPublisher=multifarious
AppPublisherURL=https://multifarious.filkin.com/
AppSupportURL=https://github.com/paulfilkin/multifariousInstaller
AppCopyright=Copyright (C) multifarious
AppId={{0E9DB274-68D6-46B3-A790-B89558D4A4BB}
DefaultDirName={autopf}\multifariousInstaller
DefaultGroupName=multifariousInstaller
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\multifariousInstaller.exe
SetupIconFile=Resources\multifariousInstaller.ico
OutputDir=..\Releases
OutputBaseFilename=multifariousInstallerSetup-0.1.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; For one person, so it needs no administrator rights: it installs under %LocalAppData%\Programs.
PrivilegesRequired=lowest

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; The application with .NET, mic.exe, the setup engine, the message files, the licences and the notices.
Source: "bin\Release\net10.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\multifariousInstaller"; Filename: "{app}\multifariousInstaller.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\multifariousInstaller"; Filename: "{app}\multifariousInstaller.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\multifariousInstaller.exe"; Description: "{cm:LaunchProgram,multifariousInstaller}"; Flags: nowait postinstall skipifsilent
