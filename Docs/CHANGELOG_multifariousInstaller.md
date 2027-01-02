# multifariousInstaller changelog

## 0.1.0 - unreleased

The first release.  multifariousInstaller builds Windows installers from Inno Setup scripts without Inno Setup, for the
scripts of multifarious's own projects.  It runs on Windows 10 and 11, x64.

**Installing it**

- One installer, made by multifariousInstaller itself, has the application, the command-line compiler `mic.exe` and the
  setup engine.  It installs for one person, asks for no administrator rights, and needs no .NET on the computer.  It is
  not signed, so Windows SmartScreen may warn about it.

**Scripts**

- A script is read with its preprocessor, its sections and their parameters, the `[Setup]` directives and the constants
  that multifarious's scripts use.  Anything else is an error with its file and line, and a compile gives every error it
  finds, not only the first.
- `[Code]` is run, in setup and in the uninstaller: a subset of Pascal Script with six events, `Check:` functions on
  `[Run]` entries, functions imported from Windows' own libraries, and support functions.  The compiler checks the code,
  and a name, statement, function or event that isn't supported stops the compile with its line.  Code that fails while
  it runs is reported with its line and logged.
- Inno Setup's message files are included unmodified, from Inno Setup 6.5.4: English and 28 translations.  A script can
  add a message file and custom messages of its own.

**The application**

- An editor colours the script, with line numbers, find and replace, Go to line, and the ten scripts opened last.  A
  save keeps the file's byte-order mark and line ending, and asks first when another program has changed the file.
- Compile makes the installer while the editor stays usable, with the compiler's output below it and Stop.  An error or
  a warning in the output goes to its line.  Once an installer is made it can be run, or shown in its folder.
- Light, dark and high-contrast themes, and zoom from 50 % to 300 %.  Windows open at their monitor's scaling, and the
  main one where it was closed.

**The command-line compiler**

- `mic script.iss` compiles for a build or release tool, with Inno Setup's switches `/D`, `/O`, `/F`, `/Q` and `/Qp`.
  Any other switch of Inno Setup's compiler is refused by name.  Errors are printed as `file(line): message`.  Exit code
  0 for an installer, 1 for a command line that can't be used, 2 for a script that doesn't compile.  It needs no .NET.
- `--write-uninstaller` writes a script's uninstaller to be signed, and `--signed-uninstaller` makes the installer with
  it.  Setup installs the file that was signed, byte for byte.

**Installers**

- An installer is one setup exe with the script's icon and version details.  Its file version comes from `AppVersion`
  where the script has no `VersionInfoVersion`.  A script with no `AppPublisher` compiles with a warning.  It checks its
  own data at every start, and refuses to install when it is damaged.
- The wizard has Inno Setup's pages and texts, in the installer's languages, right-to-left ones included.  It scales
  with the monitor, and works from the keyboard and with a screen reader.
- It installs for one person or for all users.  Setup asks Windows for administrator rights when it needs them, and asks
  who to install for where the script allows it.
- Setup and the uninstaller load Windows' libraries from Windows' own folder alone, never from the folder they are run
  from, such as a downloads folder.
- It installs silently with Inno Setup's switches, `/SILENT`, `/VERYSILENT`, `/SUPPRESSMSGBOXES`, `/DIR`, `/GROUP`,
  `/TASKS`, `/MERGETASKS` and the others `/HELP` lists, and ends with its exit codes.  `/LOG` writes a log, and a silent
  installation that fails leaves one without being asked.
- Setup closes the running programs that use a file it replaces, and starts them again afterwards where they asked
  Windows for that.  `AppMutex` is checked by setup and by the uninstaller.
- An installation that fails or is cancelled is undone.
- An installation Inno Setup made is upgraded in place: the same folder, tasks and entry in Windows' list of installed
  apps, and the same `unins000.exe`.
- `unins000.exe` removes what was installed, in the installation's language, and takes the silent switches and `/LOG`.

**Not in this version**

- Setup reads `MinVersion` and `ArchitecturesAllowed` and doesn't check them, and doesn't restart Windows.
- The application has no settings window, and its interface is in English.

[Getting started](Getting%20started.md) has the first steps, and the help pages linked from the
[readme](../README.md#documentation) cover the rest.
