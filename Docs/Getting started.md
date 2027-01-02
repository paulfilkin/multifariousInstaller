# Getting started

This page takes you from nothing to an installer you have made and run: getting the programs, a first script, compiling it, and installing and uninstalling what it makes.

Inno Setup is not needed, to build the programs or to use them.

## Install the programs

You need Windows 10 or 11, x64.  Each release on the [Releases](https://github.com/paulfilkin/multifariousInstaller/releases) page has one file to download and run, `multifariousInstallerSetup-` with the version.  It installs for you alone, in `%LocalAppData%\Programs\multifariousInstaller` unless you choose another folder, and asks for no administrator rights.  The application is then in the Start menu, and `mic.exe`, the command-line compiler, is in the same folder.  Nothing else is needed: .NET is included.

The installer is not signed yet, so Windows SmartScreen may warn before it runs.

Uninstalling leaves your settings in `%AppData%\multifariousInstaller` and the logs in `%LocalAppData%\multifariousInstaller`.

Until the first release is there, build the programs as below.  Otherwise go on to [a first script](#a-first-script).

## Build the programs

To build them from source you need:

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), 10.0.114 or later.
- Visual Studio 2022, or its Build Tools, with the "Desktop development with C++" workload.  The setup engine is published with NativeAOT, which needs it to link.
- Git, to fetch the source.

```powershell
git clone https://github.com/paulfilkin/multifariousInstaller.git
```

```powershell
cd multifariousInstaller
```

```powershell
dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release
```

That one command publishes `mic.exe` and the setup engine too and puts them beside the application.  The folder it makes is `multifariousInstaller\bin\Release\net10.0-windows\win-x64\publish\`:

| File | What it is |
|---|---|
| `multifariousInstaller.exe`, with its `.dll` and `.json` files | The application |
| `mic.exe` | The command-line compiler |
| `multifariousInstaller.Engine.exe` | The setup engine.  Every installer is a copy of it with a script's files added |
| `Default.isl` and `Languages\` | Inno Setup's message files: the texts an installer shows, in English and 28 other languages |
| `LICENSE` | multifariousInstaller's licence |
| `ThirdPartyNotices.txt`, `DotNet\` | What is included from others, with its licences: Inno Setup's message files, and .NET |

The folder can be copied anywhere.  Keep its files together: the application and `mic.exe` look for the engine and the message files beside themselves and nowhere else.  The application needs the .NET 10 Desktop Runtime on the computer it runs on, which the SDK includes.  With `-r win-x64 --self-contained true` added to the command, .NET goes in the folder and the application needs none, as in a release.  `mic.exe` and the installers need no .NET.

Three things can go wrong with the publish:

- **`A compatible .NET SDK was not found`**.  The SDK is older than 10.0.114.  Install the newest .NET 10 SDK and publish again.
- **`'vswhere.exe' is not recognized`** at the link step.  Visual Studio's installer folder is not on `PATH`.  Add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH` and publish again.
- **Warning NU1903** names the NativeAOT compiler's package.  An SDK that publishes with a .NET runtime older than 10.0.14 gives it, because that runtime has a known fault in the decoder the engine unpacks files with.  Update the SDK before you build installers you mean to release.

## A first script

Make a folder, and put a text file in it named `Notes.txt` with anything in it.  Beside it, save this as `SampleNotes.iss`:

```ini
[Setup]
AppName=Sample Notes
AppVersion=1.0.0
AppPublisher=Example Works
DefaultDirName={autopf}\Sample Notes
DefaultGroupName=Sample Notes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
OutputBaseFilename=SampleNotesSetup

[Files]
Source: "Notes.txt"; DestDir: "{app}"

[Icons]
Name: "{group}\Notes"; Filename: "{app}\Notes.txt"
```

Three lines matter more here than they do to Inno Setup:

- **`ArchitecturesInstallIn64BitMode`** must be there.  An installer made here installs in 64-bit mode only, and a script without the directive stops the compile.
- **`PrivilegesRequired=lowest`** installs for the person who runs the installer, with no question from Windows.  Without the line the installer installs for all users, as Inno Setup's does, and Windows asks for administrator rights.
- **The file is UTF-8.**  A script in another encoding is refused, with an error that names the file.

A script you already have needs no other change, as long as it uses what [What a script can use](What%20a%20script%20can%20use.md) lists.  Anything else stops the compile with the file, the line and the feature's name.

## Compile it

Start `multifariousInstaller.exe` and open the script: the folder button in the top bar, Ctrl+O, or drop the file on the window.

Press Compile, the triangle in the top bar, or Ctrl+F9.  The output opens below the script:

```
Compiling C:\Work\Sample\SampleNotes.iss
Compressing: 100 %
Installer: C:\Work\Sample\Output\SampleNotesSetup.exe (3,868,584 bytes, 0.2 s)
```

Your size and time will differ.  The installer goes where the script puts it: the `Output` folder beside the script, unless `OutputDir` names another.  An installer that is already there is replaced only when the compile succeeds.

If the script has mistakes, they are listed together, and the first is selected.  Double-click an error to go to its line, or press F6 until the keyboard is in the output and then Enter.

<p align="center">
  <img src="images/compile-errors.png" alt="The application after a compile that failed: three errors in the output, each with its file and line, the first selected, and a pointer beside line 16 of the script, where it is">
</p>

[The application](The%20application.md) covers the editor and the output in full.

### From a terminal

A build or release tool compiles with `mic.exe`, which is beside the application.  Installed in the folder setup suggests:

```powershell
& "$env:LocalAppData\Programs\multifariousInstaller\mic.exe" C:\Work\Sample\SampleNotes.iss
```

It prints the same three lines and ends with exit code 0.  [Compiling from the command line](Compiling%20from%20the%20command%20line.md) has its switches.

## Run the installer

Press **Run the installer** in the output, or start `SampleNotesSetup.exe` yourself.

The wizard shows the pages the script calls for.  For this one: Select Destination Location, Select Start Menu Folder, Ready to Install, Installing and Finished.

This is a real installation.  It puts the file in your own Programs folder, makes a Start menu folder, and adds Sample Notes to Windows' list of installed apps.

An installer made here is not signed, so Windows SmartScreen may warn before it runs one that has been downloaded.  Sign an installer you mean to give to other people, after it is built.  [Signing](Compiling%20from%20the%20command%20line.md#signing) explains how to have its uninstaller signed too.

To install without the wizard:

```powershell
C:\Work\Sample\Output\SampleNotesSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /LOG
```

## Uninstall it

Use Settings › Apps › Installed apps, or run the uninstaller in the installation folder:

```powershell
& "$env:LOCALAPPDATA\Programs\Sample Notes\unins000.exe"
```

It asks first, removes what was installed, and closes with a message.  With `/VERYSILENT /SUPPRESSMSGBOXES` it asks nothing and shows nothing.

## Where next

- [What a script can use](What%20a%20script%20can%20use.md), before you try a script you already have.
- [Installing and uninstalling](Installing%20and%20uninstalling.md), for the switches, silent installation and exit codes.
- [The application](The%20application.md) and [Compiling from the command line](Compiling%20from%20the%20command%20line.md).
