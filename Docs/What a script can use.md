# What a script can use

multifariousInstaller reads Inno Setup scripts, and supports a part of what Inno Setup does: what the scripts it was built for use.  This page lists all of it.

Anything not on this page stops the compile.  Nothing is passed over in silence, so an installer never leaves out something its script asked for.

## How an error is reported

```
C:\Work\Sample\SampleNotes.iss(18): The [Setup] directive 'LicenseFile' is not supported.
```

- An error has the file, the line and a text that names the feature.  One about a file as a whole has no line.
- Errors are reported together, not one at a time, and no installer is made while there is one.  First comes everything the reader finds wrong in the script's sections, parameters, directives and constants.  When that is clean, everything else comes together: the languages and messages, a directive that is missing, the `[Code]`, the files and the icon.
- The texts are English.
- The application lists them in its output, where Enter goes to the line.  `mic.exe` prints them to its error output and ends with exit code 2.

## The file

A script is UTF-8, with or without a byte-order mark.  A file in another encoding is an error that names the file, and there is no fall-back to Windows' code page, so a script reads the same on every computer.  Message files follow the same rule.

A relative path in a script is relative to the script's folder, also when it is written in an included file.

## Preprocessor

| Supported | |
|---|---|
| `#define Name "value"`, `#define Name` | A name defined again takes the new value |
| `#ifndef Name` and `#endif` | Closed in the file it was opened in |
| `#include "file"` | Looked for in the folder of the file the line is in, then in the folders of the files that included that one |
| `{#Name}` | Anywhere in a line, inside a constant too: `{cm:LaunchProgram,{#AppName}}` |

- Names are not case-sensitive.
- `/DName=value` on `mic.exe`'s command line defines a name before the script is read, so an `#ifndef` gives a default.
- A `{#Name}` that isn't defined is an error, except in a line that starts with `;` outside `[Code]`.  In a comment in `[Code]` it is an error too.

Not supported: expressions, functions, `#if`, `#ifdef`, `#ifexist`, `#ifnexist`, `#else`, `#elif`, `#for`, `#sub`, macros, `#include <file>`, and an included file's name that starts `compiler:`.

## Sections and parameters

| Section | Parameters | Flags and types |
|---|---|---|
| `[Setup]` | The directives below | |
| `[Languages]` | `Name`, `MessagesFile` | |
| `[CustomMessages]` | `Name=text`, `lang.Name=text` | |
| `[Tasks]` | `Name`, `Description`, `GroupDescription`, `Flags` | `unchecked` |
| `[Files]` | `Source`, `DestDir`, `Flags` | `ignoreversion`, `recursesubdirs`, `createallsubdirs` |
| `[Icons]` | `Name`, `Filename`, `WorkingDir`, `IconFilename`, `Parameters`, `Comment`, `Tasks` | |
| `[Registry]` | `Root`, `Subkey`, `ValueType`, `ValueName`, `ValueData`, `Flags`, `Tasks` | Types `string` and `none`; `uninsdeletekey`, `uninsdeletekeyifempty`, `uninsdeletevalue` |
| `[Run]` | `Filename`, `Description`, `Flags`, `Check` | `nowait`, `postinstall`, `skipifsilent` |
| `[InstallDelete]`, `[UninstallDelete]` | `Type`, `Name` | `files`, `filesandordirs`, `dirifempty` |
| `[Code]` | The Pascal subset below | |

- A section can come more than once.  Section, parameter and flag names are not case-sensitive.
- A section, parameter or flag that is not in the table is an error.
- A parameter is `Name: value`, with semicolons between parameters, in any order.  A value in double quotes can hold semicolons, and a double quote written twice.
- `Tasks` and `Check` take names with `not`, `and`, `or` and brackets: `Check: not AppWasRunning`.  A task named in `Tasks` must be in `[Tasks]`.
- A `Check` names functions in `[Code]` that take nothing and give a Boolean.  A `Check` function called with arguments is not supported.
- `[Registry]`'s `Root` is `HKCU` or `HKLM`.  `ValueType` left out is `none`, which makes the key.
- In `[Files]`, `Source` takes `*` and `?` in its last part only.  A file that isn't there, or a wildcard that finds nothing, is an error.  `createallsubdirs` needs `recursesubdirs`.
- In `[Icons]`, a `Filename` that is an address makes an internet shortcut.

## [Setup] directives

| About | Directives |
|---|---|
| The application | `AppId`, `AppName`, `AppVersion`, `AppVerName`, `AppPublisher`, `AppPublisherURL`, `AppSupportURL`, `AppUpdatesURL`, `AppComments`, `AppCopyright` |
| Where it goes | `DefaultDirName`, `DefaultGroupName`, `UsePreviousAppDir`, `AllowNoIcons` |
| The wizard | `DisableWelcomePage`, `DisableDirPage`, `DisableProgramGroupPage`, `ShowLanguageDialog`, `WizardStyle` |
| The installation | `PrivilegesRequired`, `PrivilegesRequiredOverridesAllowed`, `UsePreviousPrivileges`, `ArchitecturesAllowed`, `ArchitecturesInstallIn64BitMode`, `MinVersion`, `AppMutex`, `CloseApplications`, `ChangesAssociations` |
| Windows' list of installed apps | `UninstallDisplayName`, `UninstallDisplayIcon` |
| The setup exe | `OutputDir`, `OutputBaseFilename`, `SetupIconFile`, `VersionInfoVersion`, `VersionInfoDescription`, `Compression`, `SolidCompression` |

A directive that is not in the table is an error, whatever it is set to, and so is one set twice.

What a script must have:

- `AppName`, `DefaultDirName`, and `AppVersion` or `AppVerName`, as Inno Setup requires.
- `ArchitecturesInstallIn64BitMode`, which Inno Setup doesn't require.  An installer made here installs in 64-bit mode only, and without the directive Inno Setup would install in 32-bit mode.

Values:

| Directive | Takes |
|---|---|
| `PrivilegesRequired` | `lowest` or `admin` |
| `PrivilegesRequiredOverridesAllowed` | `dialog`, `commandline` or both |
| `CloseApplications` | `yes`, `no` or `force` |
| `DisableDirPage`, `DisableProgramGroupPage`, `ShowLanguageDialog` | `auto`, `yes` or `no` |
| `ArchitecturesAllowed`, `ArchitecturesInstallIn64BitMode` | `x64compatible` or `x64` |
| `VersionInfoVersion` | Up to four numbers from 0 to 65535 |
| `MinVersion` | A Windows version, such as `10.0` |
| `Compression` | `zip`, `bzip`, `lzma` or `lzma2`, each with or without a level, or `none` |
| The other yes-or-no directives | `yes`, `no`, `true`, `false`, `1` or `0` |

Read, and different from Inno Setup:

- **`PrivilegesRequired`** is `lowest` or `admin`, and `admin` where a script has none, as in Inno Setup: the installer then installs for all users, and Windows asks for administrator rights.  `poweruser` is refused.  **`PrivilegesRequiredOverridesAllowed`** and **`UsePreviousPrivileges`** are acted on as Inno Setup acts on them.  A script that allows `dialog` and has a constant in its `AppId` needs `UsePreviousPrivileges=no`, or the compile stops, as Inno Setup's does.  See [Installing and uninstalling](Installing%20and%20uninstalling.md#what-it-installs-for).
- **`CloseApplications`** is acted on: setup closes the running programs that use a file it replaces, and starts them again.  Inno Setup's `RestartApplications`, `CloseApplicationsFilter` and `CloseApplicationsFilterExcludes` are not read: setup starts the programs again unless `/NORESTARTAPPLICATIONS` is given, and looks at `.exe`, `.dll` and `.chm` files, which are Inno Setup's defaults.  See [Installing and uninstalling](Installing%20and%20uninstalling.md#a-program-that-is-running).
- **`Compression` and `SolidCompression`** choose nothing.  An installer has one compression, Brotli.
- **`WizardStyle`** changes nothing.  The wizard has one look.
- **`MinVersion` and `ArchitecturesAllowed`** are not yet checked when setup starts.
- **`OutputDir`** is `Output` beside the script when the script has none, and **`OutputBaseFilename`** is `mysetup`.  Prefixes such as `userdocs:` are not supported.
- **`VersionInfoVersion`** is the setup exe's file version.  A script without it gets `AppVersion`, where that is one to four numbers: `AppVersion=1.2.3` gives 1.2.3.0.  Inno Setup gives 0.0.0.0, and so does a version such as `1.2.3-beta` here.
- **`AppPublisher`** is the setup exe's company name as well.  A script without it compiles with a warning.  Inno Setup's `VersionInfoCompany` is not supported.
- **`SetupIconFile`** is an `.ico` file.  Without it an installer has multifariousInstaller's own icon.

## Constants

| Kind | Constants |
|---|---|
| The installation | `{app}`, `{group}`, `{uninstallexe}`, `{src}`, `{tmp}` |
| Windows' folders | `{win}`, `{sys}`, `{sysnative}`, `{syswow64}`, `{sd}`, `{commonpf}`, `{commonpf32}`, `{commonpf64}`, `{commoncf}`, `{commoncf32}`, `{commoncf64}`, `{commonfonts}` |
| One person's folders | `{localappdata}`, `{userappdata}`, `{userpf}`, `{usercf}`, `{userfonts}`, `{userfavorites}`, `{usersavedgames}`, `{usersendto}` |
| Everyone's | `{commonappdata}` |
| With `user` or `common` before it | `desktop`, `docs`, `programs`, `startmenu`, `startup`, `templates`: `{userdesktop}`, `{commonstartup}` and so on |
| With `auto` before it | `appdata`, `cf`, `cf32`, `cf64`, `desktop`, `docs`, `fonts`, `pf`, `pf32`, `pf64`, `programs`, `startmenu`, `startup`, `templates`: `{autopf}`, `{autodesktop}` and so on |
| Texts | `{cm:Name}` and `{cm:Name,argument}` |
| The command line | `{param:Name\|default}` |
| A brace | `{{` |

- Names are not case-sensitive.
- A constant can sit inside another: `{param:Dir|{autopf}\Sample Notes}`.
- The `auto` constants are one person's folders in an installation for one person, and everyone's in one for all users.  `{autopf}` is that person's own Programs folder, or Program Files.  One person has a single Programs folder, whatever number follows `autopf`.
- `{tmp}` is a folder of setup's own, made when it is first used and removed when setup ends.  It is in the temporary folder, or in `{win}\Temp` when setup has administrator rights.  Other users can then read and run what is in it, and only administrators can change it.
- A `{cm:Name}` must have a text in every language of the script.

Not supported: `{code:}`, `{reg:}`, `{ini:}`, `{drive:}`, `{%NAME}`, `{\}`, `{dao}`, the `{dotnet}` folders, the older names (`{pf}`, `{cf}`, `{fonts}`, `{sendto}`), and the constants that are not folders, such as `{srcexe}`, `{cmd}`, `{username}`, `{language}` and `{log}`.

## Languages and messages

```ini
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "zh"; MessagesFile: "Languages\ChineseSimplified.isl"
```

- `compiler:` is the folder of the bundled message files: `Default.isl` and the 28 translations in `Languages\`.  They are Inno Setup 6.5.4's, unmodified.  Any other path is relative to the script's folder.
- A script with no `[Languages]` has one language, named `default`, from `compiler:Default.isl`.
- A language takes `Default.isl` first, then its own file, then the script's `[CustomMessages]`, then the script's `lang.Name=text` lines for that language.  So a message a translation lacks is shown in English.
- A message file is UTF-8.  One saved in a code page, which Inno Setup still converts, has to be saved again as UTF-8.
- `%1` to `%9` are a message's arguments, `%n` is a line break, and `%%` is a per cent sign.

Bundled: Arabic, Armenian, Brazilian Portuguese, Bulgarian, Catalan, Corsican, Czech, Danish, Dutch, Finnish, French, German, Hebrew, Hungarian, Italian, Japanese, Korean, Norwegian, Polish, Portuguese, Russian, Slovak, Slovenian, Spanish, Swedish, Tamil, Turkish and Ukrainian, with English as `Default.isl`.

Errors: a message in a file that `Default.isl` doesn't have, so a mistyped name never leaves the English text showing; a name set twice in one file; a `MessagesFile` that isn't found; and a `{cm:Name}` with no text in one of the languages.

Not supported: `[Messages]` and `[LangOptions]` in a script, and several files in one `MessagesFile`.

## [Code]: the Pascal subset

An interpreter runs a script's `[Code]`.  The code is read and checked when the script is compiled, so an installer never holds code with an error in it.

| | Supported |
|---|---|
| Declarations | `const`, global and local `var`, `function` and `procedure` with parameters, `var` parameters and `Result` |
| Statements | `begin` and `end`, `if` / `then` / `else`, `for` / `to` / `do`, `while`, `repeat` / `until`, `Break`, `Exit` |
| Expressions | `+`, `-`, `*`, `div`, `mod`, the comparisons, `and`, `or`, `not`, string concatenation and comparison, character codes (`#13#10`), hexadecimal numbers (`$0002`) |
| Comments | All three forms |
| Types | `Integer`, `LongInt`, `Cardinal`, `LongWord`, `DWORD`, `Boolean`, `BOOL`, `String`, `THandle`, `TSetupStep`, `TUninstallStep` |

Names are not case-sensitive, and a name is declared above the line that uses it.  There are no floating-point types, records, arrays or classes.

### Events

| Event | Called |
|---|---|
| `InitializeSetup` | Once the language is chosen, before the wizard is shown.  False ends setup with exit code 1 |
| `CurPageChanged` | As each page is shown, and in a silent installation for each page a wizard would show |
| `CurStepChanged` | With `ssInstall` before anything is installed, `ssPostInstall` after, and `ssDone` at the end |
| `DeinitializeSetup` | However setup ends, once `InitializeSetup` was called |
| `InitializeUninstall` | Before the uninstaller's question.  False ends it with nothing removed |
| `CurUninstallStepChanged` | With `usUninstall` while every file is still there, and `usPostUninstall` when they have gone.  Also once before and once after, with Inno Setup's two other steps, which code here can't name: test the step |
| A function named in a `Check:` | When its entry's turn comes |

Inno Setup's other events are compile errors, since nothing would call them.

### Support functions

| About | Functions |
|---|---|
| The wizard | `WizardSilent`, `WizardSelectTasks`, `WizardIsTaskSelected`, `UninstallSilent` |
| Setup | `ExpandConstant`, `ParamCount`, `ParamStr`, `Log`, `MsgBox` |
| Programs | `Exec`, `ExecAsOriginalUser`, `Sleep`, `CheckForMutexes` |
| Files and the registry | `FileExists`, `DirExists`, `DeleteFile`, `DelTree`, `RegQueryStringValue` |
| Text | `RemoveQuotes`, `AddBackslash`, `ExtractFileDir`, `Pos`, `Copy`, `Length`, `UpperCase`, `LowerCase`, `Trim`, `IntToStr`, `StrToIntDef` |

### Constants

`True`, `False`; the page numbers from `wpWelcome` to `wpFinished`; `ssInstall`, `ssPostInstall`, `ssDone`, `usUninstall`, `usPostUninstall`; `ewNoWait`, `ewWaitUntilTerminated`; `SW_HIDE`, `SW_SHOWNORMAL`; `mbConfirmation`, `MB_YESNO`, `MB_DEFBUTTON2`, `IDYES`; `HKCU`, `HKLM`.

### Imports

```pascal
function OpenEvent(dwDesiredAccess: DWORD; bInheritHandle: BOOL; lpName: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
```

- The library is a bare name, loaded from Windows' system folder alone.
- Arguments and the result are integers, handles and Booleans, and a string can be passed as an argument, as UTF-16.  Up to eight arguments.
- Not supported: a path or `files:` before the library, the options Inno Setup takes after its name, another calling convention, a `var` parameter, and a string for the result.

### Worth knowing

- `MsgBox` is shown in a silent installation whatever the switches, as Inno Setup shows it.  Code that must stay silent tests `WizardSilent` or `UninstallSilent` first.
- `ExecAsOriginalUser` starts a program as the person who ran setup, without the administrator rights Windows gave setup for an installation for all users.  In a setup that was given none, and in a setup that had them from the start, it does what `Exec` does.
- `WizardSelectTasks` and `WizardIsTaskSelected` have nothing to answer with in `InitializeSetup`, and fail there.
- Integers are 32 bits and wrap.  `UpperCase` and `LowerCase` change the letters A to Z alone.  `Copy` and `Pos` count from 1.
- A failure while the code runs, such as a division by zero, is logged with the file and line, and shown in a message box unless message boxes are suppressed.  Its text is English.

Anything else in `[Code]` is a compile error that names it: another type, statement, operator, support function, constant or event.

## Out of scope

Each of these stops the compile, with its line where it has one:

- `[Types]`, `[Components]`, `[Dirs]`, `[INI]`, and `[Registry]` value types other than `string` and `none`;
- licence and information pages, a password, and the user details page;
- encryption and disk spanning;
- signing from the script (`SignTool`, `SignedUninstaller` and `SignedUninstallerDir`): sign an installer after it is built, and its uninstaller as [Signing](Compiling%20from%20the%20command%20line.md#signing) explains;
- 32-bit and ARM64 setup programs.  An installer made here is x64, and runs on ARM64 through Windows' emulation.
