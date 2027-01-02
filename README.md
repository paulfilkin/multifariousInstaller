<p align="center">
  <img src="Docs/images/multifariousInstaller.png" width="256" alt="The multifariousInstaller icon: a cube of blocks in a dark blue roundel, with a ribbon round it that ends in an arrow">
</p>

<h1 align="center">multifariousInstaller</h1>

<p align="center">
  <strong>Windows installers from Inno Setup scripts, without Inno Setup.</strong>
</p>

<p align="center">
  A script editor, a command-line compiler and a setup engine of its own,<br>
  for projects that already have <code>.iss</code> scripts.
</p>

<p align="center">
  <a href="Docs/Getting%20started.md">Getting started</a> ·
  <a href="Docs/What%20a%20script%20can%20use.md">What a script can use</a> ·
  <a href="Docs/Design/TDD_multifariousInstaller.md">Design</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

## Why

multifarious's projects ship installers that are built from Inno Setup scripts.  multifariousInstaller builds those installers from the same scripts without Inno Setup on the build machine, and an installer it makes needs no .NET runtime on the computer it runs on.

It is not a replacement for all of Inno Setup.  It supports what those scripts use, and stops the compile at anything else with the file, the line and the feature's name.  Nothing in a script is passed over in silence.

People who installed a program with an installer Inno Setup made keep what they have.  An installer made here upgrades that installation in place, with the same entry in Windows' list of installed apps, the same `unins000.exe`, and Inno Setup's switches and exit codes.

It is written from Inno Setup's public documentation and from how its installers behave.  No Inno Setup source or program is used.  The only Inno Setup content in it is the message files, which hold the texts an installer shows.

## What it does

- **Reads the scripts you have.**  `[Setup]`, `[Languages]`, `[CustomMessages]`, `[Tasks]`, `[Files]`, `[Icons]`, `[Registry]`, `[Run]`, `[InstallDelete]`, `[UninstallDelete]` and `[Code]`, with `#define`, `#ifndef` and `#include`.  A compile reports the errors it finds together, not only the first.
- **Runs a script's `[Code]`.**  An interpreter runs a subset of Pascal Script: the events, support functions and statements the scripts use, and functions imported from Windows' own libraries.
- **Makes one setup exe.**  An installer is a copy of the setup engine with the script's files compressed after it, its icon and its version details.  The engine is under 4 MB.
- **Installs with a wizard or silently.**  The wizard has Inno Setup's pages and texts.  `/SILENT`, `/VERYSILENT`, `/DIR`, `/TASKS`, `/LOG` and the rest are Inno Setup's switches, with its exit codes.  An installation that fails or is cancelled is undone.
- **Uninstalls.**  `unins000.exe` in the installation folder removes what was installed, with the same switches.
- **Speaks 29 languages.**  English and Inno Setup's 28 official translations, right-to-left ones included.  A script can add a message file of its own.
- **Compiles three ways.**  In the application, from a terminal with `mic.exe`, or from .NET code through the library.

An installer installs for the person who runs it or for all users, as its script has it.  [Status](#status) lists what is not built yet.

## What a script can use

| | |
|---|---|
| Preprocessor | `#define`, `#ifndef` and `#endif`, `#include "file"`, `{#Name}` |
| `[Setup]` | 37 directives, from `AppName` and `DefaultDirName` to `AppMutex`, `SetupIconFile` and the `VersionInfo` pair |
| `[Files]` | `Source` with wildcards, `DestDir`, and the flags `ignoreversion`, `recursesubdirs` and `createallsubdirs` |
| `[Icons]`, `[Registry]`, `[Run]` | Shortcuts; string values and keys under `HKCU` and `HKLM`; programs with `nowait`, `postinstall`, `skipifsilent` and a `Check` |
| `[Tasks]` | Tick boxes under group headings, with `unchecked` |
| Constants | The folder constants, `{app}`, `{group}`, `{cm:Name}`, `{param:Name\|default}` and the `auto` forms |
| `[Code]` | `InitializeSetup`, `CurStepChanged`, `CurPageChanged`, `InitializeUninstall` and the other events; 29 support functions; imports from Windows' libraries |
| Languages | `compiler:Default.isl`, `compiler:Languages\<Name>.isl`, or a file beside the script |

Not supported, and each an error that names it: `[Types]`, `[Components]`, `[Dirs]`, `[INI]`, licence and information pages, encryption, disk spanning, signing from the script, 32-bit installers, and preprocessor expressions and functions.

[What a script can use](Docs/What%20a%20script%20can%20use.md) has every directive, flag, constant and function.

## The application

<p align="center">
  <img src="Docs/images/application.png" alt="The application with a sample script open: line numbers, section headings, names and constants each in their own colour, and below the script the compiler's output with the installer's path and size, and buttons to run the installer and show it in its folder">
</p>

| Part | What it does |
|---|---|
| The editor | One script to a window, coloured by the compiler's own rules, with line numbers |
| Find, Replace, Go to line | One bar above the editor, with match case, whole word and a count of matches |
| Compile | Saves the script, compiles it on another thread and shows progress; Stop cancels, and no new installer is made |
| The output | The compiler's lines, then Run the installer and Show in folder |
| Going to an error | A double-click on an error, or Enter, takes the caret to its line, in an included file too |
| Zoom | 50 % to 300 %, with Ctrl+Plus, Ctrl+Minus, Ctrl+0 and Ctrl with the wheel |
| Themes | Light or dark with Windows, and Windows' contrast themes |

[The application](Docs/The%20application.md) covers each part and the keyboard shortcuts.

## From a terminal

`mic.exe` compiles a script for a build or release tool, as Inno Setup's `ISCC.exe` does:

```powershell
mic /DAppVersion=1.2.3 /OReleases SampleNotes.iss
```

| Switch | What it does |
|---|---|
| `/D<name>[=<value>]` | Defines a name before the script is read |
| `/O<folder>` | The folder for the installer, in place of the script's `OutputDir` |
| `/F<name>` | The installer's file name, in place of the script's `OutputBaseFilename` |
| `/Q`, `/Qp` | Prints errors only, or errors and progress |
| `/?` | Prints the switches |

It ends with exit code 0 when an installer was made, 1 when the command line can't be used, and 2 when the script doesn't compile.  A switch of `ISCC.exe` that isn't supported is refused by name.  [Compiling from the command line](Docs/Compiling%20from%20the%20command%20line.md) has the rest.

## An installer's switches

<p align="center">
  <img src="Docs/images/setup-wizard.png" width="452" alt="A setup wizard made from a sample script, on its Select Additional Tasks page: three tick boxes under two headings and a fourth below them, with Back, Next and Cancel">
</p>

An installer made here takes the switches an installer Inno Setup made takes:

| Switch | What it does |
|---|---|
| `/SILENT`, `/VERYSILENT` | No wizard: the progress window alone, or no window at all |
| `/SUPPRESSMSGBOXES` | With one of those two, setup's message boxes are not shown and take a fixed answer |
| `/DIR="path"`, `/GROUP="name"`, `/NOICONS` | The installation folder and the Start menu folder |
| `/TASKS="a,b"`, `/MERGETASKS="a,!b"` | Which tasks are ticked |
| `/LANG=name` | The language |
| `/LOG`, `/LOG="file"` | A log of everything setup did |
| `/Name=value` | Anything else is kept for the script: `{param:Name\|default}` |

[Installing and uninstalling](Docs/Installing%20and%20uninstalling.md) has every switch, what a silent installation does where a wizard would ask, the exit codes, and the uninstaller's.

## Installing it

Each release is an installer on the [Releases](https://github.com/paulfilkin/multifariousInstaller/releases) page, made by multifariousInstaller itself.  It installs the application and `mic.exe` for you alone, asks for no administrator rights, and needs no .NET on the computer.  It is not signed yet, so Windows SmartScreen may warn about it.  Until the first release is there, build the programs from source.

## Building from source

You need Windows 10 or 11 on x64, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), 10.0.114 or later, and Visual Studio 2022 or its Build Tools with "Desktop development with C++", which NativeAOT needs to link the setup engine.  The programs use no NuGet packages; the tests use three.  Published as below, the application needs the .NET 10 Desktop Runtime where it runs, which the SDK includes.  `mic.exe` and the installers need no .NET.

```powershell
git clone https://github.com/paulfilkin/multifariousInstaller.git
```

```powershell
cd multifariousInstaller
```

The application, with `mic.exe`, the setup engine and the message files beside it:

```powershell
dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release
```

```powershell
multifariousInstaller\bin\Release\net10.0-windows\win-x64\publish\multifariousInstaller.exe
```

The command-line compiler without the application, in a folder a build tool can be pointed at:

```powershell
dotnet publish cli\multifariousInstaller.Cli.csproj -c Release
```

```powershell
cli\bin\Release\net10.0\win-x64\publish\mic.exe /?
```

The tests:

```powershell
dotnet test --project tests\multifariousInstaller.Tests
```

The solution has four projects and the tests.  `multifariousInstaller\` is the application (WPF).  `engine\` is the setup engine, the program inside every installer (NativeAOT, Windows' own controls).  `setup\` is the library the other three use: the script reader, the `[Code]` interpreter, the compiler, and the installing and uninstalling.  `cli\` is `mic.exe`.

## Status

The [changelog](Docs/CHANGELOG_multifariousInstaller.md) has what each version does.  multifariousInstaller is built for the scripts of multifarious's own projects, and is tested against them.  It runs on Windows 10 and 11, x64.

Not built yet:

- **Checking `MinVersion` and `ArchitecturesAllowed`** when setup starts.  Both are read.
- **Restarting Windows** at the end of an installation.
- **A settings window** in the application, and interface languages other than English.

An installer made here is not signed.  Sign it after it is built, as you would any other program.  Its uninstaller can be signed too, with two switches of `mic.exe`: see [Signing](Docs/Compiling%20from%20the%20command%20line.md#signing).

Bugs and ideas are welcome as [issues](https://github.com/paulfilkin/multifariousInstaller/issues/new/choose), and pull requests that follow [Contributing](CONTRIBUTING.md).  To report a security problem, see [Security](SECURITY.md).

## Documentation

- [Getting started](Docs/Getting%20started.md): what you need, building it, a first script, compiling it and running the installer.
- [The application](Docs/The%20application.md): the editor, find and replace, Compile and the output, going to an error, zoom and the keyboard.
- [Compiling from the command line](Docs/Compiling%20from%20the%20command%20line.md): `mic.exe`'s switches, what it prints, its exit codes, and where it differs from `ISCC.exe`.
- [What a script can use](Docs/What%20a%20script%20can%20use.md): the sections, directives, flags, constants and `[Code]` that are supported, and how anything else is reported.
- [Installing and uninstalling](Docs/Installing%20and%20uninstalling.md): the wizard, setup's switches, silent installation, exit codes, the log, the uninstaller, and upgrading an installation Inno Setup made.
- [The design](Docs/Design/TDD_multifariousInstaller.md): the technical design, and what was built from it.
- [Working with Git](Docs/Working%20with%20Git.md) and [Contributing](CONTRIBUTING.md): how changes get in.

## Licence

[MIT](LICENSE).  Copyright © 2026 multifarious.

The message files in `setup\Bundled\` are Inno Setup's, unmodified, and stay under the [Inno Setup License](setup/Bundled/Languages/license.txt).  [ThirdPartyNotices.txt](ThirdPartyNotices.txt) has the details.  multifariousInstaller is not Inno Setup, and is not made or endorsed by Inno Setup's authors.
