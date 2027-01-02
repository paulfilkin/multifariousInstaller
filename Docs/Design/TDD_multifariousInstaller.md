# multifariousInstaller - technical design

multifariousInstaller builds Windows installers from Inno Setup scripts (`.iss`) without Inno Setup.  It is for the installers multifarious makes: it reads the scripts those projects already have, and supports what they use, not everything Inno Setup does.

Status, 1 January 2027: the repository, the application, which edits a script and compiles it (section 8), the script reader (sections 4.1 to 4.4), the message files with their reader (sections 4.5 and 11), the Pascal subset that runs a script's `[Code]` (section 4.6) the compiler (sections 7.1 and 7.2) and its command line (section 7.3) exist.  The setup engine installs with a wizard or silently and uninstalls, for one person or for all users (sections 5 and 6).  Everything else in sections 4 to 7 is designed here and not built.  A section marked *planned* describes what an issue will build; change the section in the same branch as the code.

## 1. Purpose and scope

**In scope**

- Reading the 25 scripts in use (section 4), with an error naming the line for anything not supported.
- A setup program with a wizard, silent installation (section 6), an uninstaller, and upgrades in place over installations made by Inno Setup (section 10).
- A compiler that makes one setup exe from a script, as a library, a command-line program and the application.
- An application to edit a script, compile it and read the output (section 8).

**Out of scope**

Inno Setup features the scripts don't use: `[Types]`, `[Components]`, `[Dirs]`, `[INI]`, `[Registry]` value types other than `string` and `none`, disk spanning, encryption, licence and information pages, the download page, signing from the script (`SignTool`, `SignedUninstaller`), 32-bit and ARM64 setup programs, and Pascal Script beyond section 4.6.  Each stops the compile with an error that names the line and the feature.  Nothing is passed over in silence.

**Independence.**  The program is written from Inno Setup's public documentation and from how its installers behave.  No Inno Setup source or binary is used, and Inno Setup need not be installed.  The only Inno Setup content in the product is its message files (section 11).

## 2. Technology

| | |
|---|---|
| Language and runtime | C#, .NET 10 |
| Application | WPF with the Fluent theme, on vocabula's interface framework (section 8) |
| Setup engine | NativeAOT, Windows' own controls through `LibraryImport`; x64 |
| Packages | None in the application, the engine or the library.  The tests project has three (section 9.1) |
| Targets | Windows 10 and 11, x64 (and ARM64 through Windows' x64 emulation) |

The engine is published with NativeAOT so an installer needs no .NET runtime on the computer it runs on.  With the wizard and the installation code it publishes at 3.1 MB (31 December 2026; 1.9 MB with the reader of an installer's data alone, 0.75 MB before that).  With the uninstaller and silent installation it is 3,290,624 bytes, with the Pascal subset 3,498,496, with its icon (section 8.1) 3,575,296, and with a language dialog that follows a change of scale (section 5.1) 3,575,808.  The working estimate for the finished engine was 3 MB.  The engine has its own manifest: common controls version 6, per-monitor DPI awareness, long paths, and `asInvoker` (section 5.4).

## 3. Repository layout

```
multifariousInstaller.sln
multifariousInstaller\      the application (WPF)                         exists
engine\                     the setup engine (NativeAOT)                  the wizard and a silent installation install, the uninstaller uninstalls
setup\                      the setup library; no UI
  Script\                   script reader and model                       exists
  Code\                     the Pascal subset (section 4.6)               exists
  Messages\                 message files and a script's languages        exists
  Edit\                     what the editor asks about a script's text:
                            its file, its colouring, find and replace (8.5)  exists
  Compile\                  the compiler (section 7.1), and a compile
                            with its output (section 7.3)                 exists
  Package\                  an installer's data (section 7.2)             exists
  Install\                  installing from the data (section 5.2), and
                            uninstalling from the record (section 5.3)    exists
  Wizard\                   the wizard's pages, texts and checks (5.1),
                            who an installation is for (section 5.4),
                            and a silent installation (section 6)         exists
  Bundled\                  Inno Setup's message files (section 11)       exists
cli\                        the command-line compiler, mic.exe (7.3)      exists
tests\                      unit tests, with their sample scripts         exists
global.json                 the test runner (section 9.1)
ThirdPartyNotices.txt       what is bundled, and its licence (section 11)
Docs\Design\                this file
Docs\Design\Artwork\        the icon's source (section 8.1)
Docs\CHANGELOG_multifariousInstaller.md
Docs\*.md                   the help pages, linked from the readme, and Working with Git
Docs\images\                the readme's icon and the help pages' pictures
Releases\                   installers; untracked
```

`setup\` is a class library with no UI and nothing NativeAOT can't compile, because the engine uses its script model, its reader of an installer's data and its Pascal subset at install time, `cli\` uses its reader and compiler, and the application uses its compiler and what `Edit\` gives the editor (section 8.5): the logic of the editor that needs no interface is in the library, where the tests reach it, since they can't reference the application.  The projects are named `multifariousInstaller.Setup`, `multifariousInstaller.Engine` and so on, with namespaces under `MultifariousInstaller`.

## 4. The script *(exists)*

What follows is the whole of what the 25 scripts use, from a survey of them on 30 December 2026.

**The reader.**  `ScriptReader.Read` in `setup\Script\` takes a script's path and the names defined on the command line, and gives a `ScriptModel` or the errors.  It gives every error in the script, not only the first, and no model when there is one.  An error has an id (`MI302`), the file and line, and a text that names the feature; written out it is `file(line): message` (section 7.3).  The texts are English and are all in `ScriptErrors.cs`.  Every entry in the model keeps the file and line it was written on.

**Encoding.**  A script is UTF-8, with or without a byte-order mark.  A file that isn't valid UTF-8, or is UTF-16, is an error naming the file.  There is no fall-back to Windows' code page, so a script reads the same on every computer.  Inno Setup has taken UTF-8 without a mark since 6.3; its help doesn't give its rule for other files.  Message files are section 4.5.

**Not checked by the reader:** that a directive setup needs is there, that a file named in the script exists, that a `{cm:Name}` has a message, and the names in `[Code]`.  Those belong to the compiler (section 7.1), the languages (section 4.5) and the checker of `[Code]` (section 4.6).  For the languages the model lists each `{cm:Name}` in the script with its line.

### 4.1 Preprocessor

`#define Name "value"` and `#define Name`, `#ifndef` / `#endif`, `#include "file"`, and `{#Name}` anywhere in a line.  `/DName=value` on the compiler's command line defines a name before the script is read, so `#ifndef` gives a default (HoboLibris passes `/DAppVersion=`).  Not supported: expressions, functions, `#if`, `#ifdef`, `#ifexist`, `#ifnexist`, `#else`, `#elif`, `#for`, `#sub`, macros.

- Names are not case-sensitive.  A name defined again takes the new value.
- `{#Name}` is replaced before anything else reads the line, so it can sit inside a constant: `{cm:LaunchProgram,{#AppName}}`.  A name that isn't defined is an error, except in a comment.
- `#include` looks for the file in the folder of the file the line is in, then in the folders of the files that included that one, back to the script's.  `#include <file>` and a name starting `compiler:` are not supported.  A file that includes itself is an error.
- An `#ifndef` is closed in the file it was opened in.
- Any other line starting with `#` is an error, in `[Code]` too.  In a block that `#ifndef` skips, only the lines that would open or split a block (`#if`, `#ifdef`, `#ifexist`, `#ifnexist`, `#else`, `#elif`) are errors.

### 4.2 Sections and parameters

| Section | Parameters | Flags and types |
|---|---|---|
| `[Setup]` | section 4.3 | |
| `[Languages]` | `Name`, `MessagesFile` | |
| `[CustomMessages]` | `Name=text`, `lang.Name=text` | |
| `[Tasks]` | `Name`, `Description`, `GroupDescription`, `Flags` | `unchecked` |
| `[Files]` | `Source`, `DestDir`, `Flags` | `ignoreversion`, `recursesubdirs`, `createallsubdirs` |
| `[Icons]` | `Name`, `Filename`, `WorkingDir`, `IconFilename`, `Parameters`, `Comment`, `Tasks` | |
| `[Registry]` | `Root`, `Subkey`, `ValueType`, `ValueName`, `ValueData`, `Flags`, `Tasks` | types `string`, `none`; `uninsdeletekey`, `uninsdeletekeyifempty`, `uninsdeletevalue` |
| `[Run]` | `Filename`, `Description`, `Flags`, `Check` | `nowait`, `postinstall`, `skipifsilent` |
| `[InstallDelete]`, `[UninstallDelete]` | `Type`, `Name` | `files`, `filesandordirs`, `dirifempty` |
| `[Code]` | section 4.6 | |

`Source` takes wildcards; which files it names is the compiler's (section 7.1).  `compiler:` in a path is the folder holding the bundled message files (section 11).

- A section can come more than once, and section, parameter and flag names are not case-sensitive.  A section, parameter or flag not in the table is an error.
- A parameter is `Name: value`, with semicolons between parameters, in any order.  A value in double quotes can hold semicolons and spaces at its ends, and a double quote written twice.
- `Tasks` and `Check` take names with `not`, `and`, `or` and brackets, as Inno Setup's help has them: `Check: not AppWasRunning`.  A task named in `Tasks` must be in `[Tasks]`.  A `Check` function called with arguments is not supported, and each name in a `Check` must be a function in `[Code]` that takes nothing and gives a Boolean (section 4.6).  Two names with only a space between them, the older way of writing `or`, are not supported.
- `[Registry]`'s `Root` is `HKCU` or `HKLM`.  `ValueType` left out is `none`.
- A text for one language in `[CustomMessages]` (`de.Name=text`) must be for a language in `[Languages]`.
- A relative path is relative to the script's folder, also when it is written in an included file.

### 4.3 `[Setup]` directives

`AllowNoIcons`, `AppComments`, `AppCopyright`, `AppId`, `AppMutex`, `AppName`, `AppPublisher`, `AppPublisherURL`, `AppSupportURL`, `AppUpdatesURL`, `AppVerName`, `AppVersion`, `ArchitecturesAllowed`, `ArchitecturesInstallIn64BitMode`, `ChangesAssociations`, `CloseApplications`, `Compression`, `DefaultDirName`, `DefaultGroupName`, `DisableDirPage`, `DisableProgramGroupPage`, `DisableWelcomePage`, `MinVersion`, `OutputBaseFilename`, `OutputDir`, `PrivilegesRequired`, `PrivilegesRequiredOverridesAllowed`, `SetupIconFile`, `ShowLanguageDialog`, `SolidCompression`, `UninstallDisplayIcon`, `UninstallDisplayName`, `UsePreviousAppDir`, `UsePreviousPrivileges`, `VersionInfoDescription`, `VersionInfoVersion`, `WizardStyle`.

A directive not in this list is an error, whatever it is set to.  Accepting one that is set to Inno Setup's default was considered and left out (30 December 2026): it needs a table of about 120 defaults, and a wrong entry would pass a directive over in silence.  A default is added when a script needs one.  A directive set twice is an error.

`Compression` and `SolidCompression` are read and accepted; the package has one compression of its own (section 7.2).  `ArchitecturesAllowed` and `ArchitecturesInstallIn64BitMode` accept `x64compatible` and `x64`.  A script with no `ArchitecturesInstallIn64BitMode` stops the compile (section 7.1): Inno Setup's help has such a script install in 32-bit mode, with the 32-bit Program Files and the 32-bit view of the registry, and an installer made here installs in 64-bit mode only (decided 31 December 2026).  `WizardStyle` is accepted; the wizard has one style (section 5.1).  `PrivilegesRequired` is `lowest` or `admin`, and `PrivilegesRequiredOverridesAllowed` is `dialog`, `commandline` or both; `UsePreviousPrivileges` is yes or no, and yes where a script has none (section 5.4).  `CloseApplications` is `yes`, `no` or `force`; `DisableDirPage`, `DisableProgramGroupPage` and `ShowLanguageDialog` are `auto`, `yes` or `no`; the other yes-or-no directives also take `true`, `false`, `1` and `0`.  `VersionInfoVersion` is up to four numbers.  Any other value is an error.

### 4.4 Constants

`{app}`, `{group}`, `{sys}`, `{uninstallexe}`, `{userappdata}`, `{userprograms}`, `{userstartup}`, `{commondesktop}`, `{autopf}`, `{autoprograms}`, `{autodesktop}`, `{cm:Name}` and `{cm:Name,argument}`, `{param:Name|default}`, and `{{` for a brace.  The `auto` constants are the per-user folder in a per-user installation and the all-users folder otherwise.  The other documented folder constants (`{localappdata}`, `{tmp}`, `{win}`, `{commonpf}`, `{userdesktop}` and so on) cost little and are included.

The whole list, from Inno Setup's help (Constants, read 30 December 2026):

- the installation: `app`, `group`, `uninstallexe`, `src`, `tmp`;
- Windows' folders: `win`, `sys`, `sysnative`, `syswow64`, `sd`, `commonpf`, `commonpf32`, `commonpf64`, `commoncf`, `commoncf32`, `commoncf64`, `commonfonts`;
- one person's folders and everyone's: `localappdata`, `userappdata`, `commonappdata`, `usercf`, `userpf`, `userfonts`, `userfavorites`, `usersavedgames`, `usersendto`, and `desktop`, `docs`, `programs`, `startmenu`, `startup` and `templates` each with `user` and `common` before it;
- `auto` before `appdata`, `cf`, `cf32`, `cf64`, `desktop`, `docs`, `fonts`, `pf`, `pf32`, `pf64`, `programs`, `startmenu`, `startup` and `templates`.

Names are not case-sensitive.  A constant can sit inside another: `{param:Dir|{autopf}\Name}`.  Not supported, and errors: `{code:}`, `{reg:}`, `{ini:}`, `{drive:}`, `{%NAME}`, `{\}`, `{dao}`, the `{dotnet}` folders, the older names (`{pf}`, `{cf}`, `{fonts}`, `{sendto}`), and the constants that are not folders (`{srcexe}`, `{cmd}`, `{username}`, `{language}`, `{log}` and the rest).

The model keeps a text as written.  Reading checks each constant in it, in the directives and parameters setup expands; `OutputDir`, `OutputBaseFilename`, `SetupIconFile`, the `VersionInfo` directives, `Source` and `MessagesFile` are the compiler's and hold none.  `Constants.Expand` puts the values in, from whatever setup gives it.  Where a constant's value ends with a backslash and one follows the constant, the text gets one backslash, as Inno Setup's help has it.

### 4.5 Messages

A language is a `.isl` file: `[LangOptions]`, `[Messages]` and `[CustomMessages]`, each line `Name=text`.  `SetupLanguages.Load` in `setup\Messages\` takes a script's model and the folder of the bundled files (section 11), and gives each of the script's languages with every text it has, or the errors.  As with the reader, every error is given, with its file and line, and there are no languages when there is one.

**Which file.**  `compiler:` at the start of `MessagesFile` is the folder of the bundled files; any other path is relative to the script's folder, also when the line is in an included file.  A script with no `[Languages]` has one language, named `default`, from `compiler:Default.isl`: that is the name installations made by Inno Setup from such scripts record (section 10; 19 installations checked, 30 December 2026).  Two languages with one name are an error.

**Order.**  A language starts from the bundled `Default.isl`, takes its own file over that, then the script's `[CustomMessages]` for every language, then the script's `lang.Name=text` for that language.  So a message a translation lacks is `Default.isl`'s (nine of the bundled translations lack `HelpTextNote` and nothing else), and a `lang.` text replaces the plain one wherever the two lines are.  `[LangOptions]` is laid over in the same way.  Inno Setup's help gives the order of the files and that the script comes last; it doesn't cover a plain and a `lang.` line for one name.

**Encoding.**  A message file is UTF-8, with or without a byte-order mark, as a script is, and anything else is an error naming the file.  `LanguageCodePage` is read and not used.  All 29 bundled files are UTF-8 without a mark, though most name a code page, and so is vocabula's own Chinese file.  A file in a code page, which Inno Setup still converts, has to be saved as UTF-8 (decided 30 December 2026).

**`[LangOptions]`.**  `LanguageName`, `LanguageID` (hexadecimal after a `$`), `LanguageCodePage`, `RightToLeft`, and the fonts: `DialogFontName`, `DialogFontSize`, `DialogFontBaseScaleWidth`, `DialogFontBaseScaleHeight`, `WelcomeFontName`, `WelcomeFontSize`.  The model has the name, the id, whether the language is right-to-left, and the font entries as written, for the wizard (section 5.1).  In a name, `<nnnn>` is the character with that code in hexadecimal: several bundled files write `<010C>e<0161>tina` and the like; Inno Setup's help doesn't cover the form.  `TitleFontName`, `TitleFontSize`, `CopyrightFontName` and `CopyrightFontSize`, which Inno Setup stopped using in 6.4, are read and nothing is done with them.  Any other entry, or a value that can't be read, is an error.

**Texts.**  `%1` to `%9` are a message's arguments, `%n` is a line break and `%%` a per cent sign, so `{cm:Name,argument}` puts the argument in.  A `%1` with no argument for it stays as written.

**Errors.**  A message in a file that `Default.isl` doesn't have (decided 30 December 2026: a mistyped id must not leave the English text showing; a custom message can have any name); a name set twice in one file; a section other than the three; a line that isn't `Name=text`; a `MessagesFile` that isn't found; and a `{cm:Name}` in the script with no text in one of its languages, at the constant's line, naming the languages.  Inno Setup's behaviour for the last of these has not been checked.  A `{cm:Name}` in a text that `[Code]` gives whole to `ExpandConstant` is checked the same way, at the line of the code (section 4.6).

**Not supported, and errors:** `[Messages]` and `[LangOptions]` in a script, and several files in one `MessagesFile`.  No script has them.

**Setup's language** (`SetupLanguage.Choose` in `setup\Wizard\`).  The language `/LANG=name` names, by its `[Languages]` name, and then nothing is asked.  Otherwise the earlier installation's language, else the one matching Windows' display language, else the first in `[Languages]`.  A language matches when its `LanguageID` is Windows' language identifier, or, where none is, when it is the same language for another country (the identifier's low ten bits).  Inno Setup's help gives the first of those and not the second, which is an assumption.

The language dialog is shown when the installer has more than one language, `/LANG` named none of them, and `ShowLanguageDialog` is `yes`, Inno Setup's default, or `auto` with no language matching Windows'.  Its list starts on the language chosen above and names each language in itself (`LanguageName`); its own texts are in the language matching Windows', which an earlier installation's language doesn't change.  Cancel ends setup with exit code 2.  A `/LANG` name that is none of the installer's languages is passed over for now: whether that is a bad switch value (section 6.4) is settled with silent installation.

### 4.6 `[Code]`: the Pascal subset

Fourteen of the scripts have `[Code]` (of the 24 found on 31 December 2026).  An interpreter runs it; there is no compile to native code.  The reader keeps `[Code]` as its lines, each with its file and line.  `ScriptCode.Read` in `setup\Code\` makes a program of them or gives every error: a lexer (`CodeLexer`), a parser (`CodeParser`) and a checker (`CodeChecker`), with the interpreter (`CodeRunner`) walking the parser's tree at install time.  Nothing in it uses reflection or makes code at run time.  The compiler reads and checks the code (section 7.1), so no installer holds code with an error in it; the engine reads the same lines again when it starts, and code that doesn't check there is damaged data.

- **Language:** `const`, global and local `var`, `function` and `procedure` with parameters (`var` parameters included) and `Result`, `begin`/`end`, `if`/`then`/`else`, `for`/`to`/`do`, `while`, `repeat`/`until`, `Break`, `Exit`, integer, Boolean and string expressions, `+`, `-`, `*`, `div`, `mod`, the comparisons, `and`/`or`/`not` (bitwise on integers), string concatenation and comparison, character codes (`#13#10`), hexadecimal numbers (`$0002`), comments in all three forms.  Names are not case-sensitive.  A name is declared above the line that uses it.
- **Types:** `Integer`, `LongInt`, `Cardinal`, `LongWord`, `DWORD`, `Boolean`, `BOOL`, `String`, `THandle`, `TSetupStep`, `TUninstallStep`.
- **Imports:** `external 'Name@library.dll stdcall'`.  On x64 every argument and result the scripts use is an integer, a handle or a string, so a call goes through a function pointer of that many pointer-sized arguments, up to eight; no code is generated at run time.  A string is passed as UTF-16.  The library is a bare name and is loaded from Windows' system folder alone.  A path, `files:`, the options Inno Setup takes after the name, another calling convention, a `var` parameter, a string for the result and more than eight parameters are compile errors.  There are no floating-point types.
- **Events:** `InitializeSetup`, `DeinitializeSetup`, `CurStepChanged` (`ssInstall`, `ssPostInstall`, `ssDone`), `CurPageChanged`, `InitializeUninstall`, `CurUninstallStepChanged` (`usUninstall`, `usPostUninstall`), and functions named in a `Check:` parameter.  When each is called is in sections 5.2, 5.3 and 6.2.  Inno Setup's other events are compile errors: nothing would call them.
- **Support functions:** `WizardSilent`, `WizardSelectTasks`, `WizardIsTaskSelected`, `UninstallSilent`, `ExpandConstant`, `ParamCount`, `ParamStr`, `Exec`, `ExecAsOriginalUser`, `MsgBox`, `Log`, `Sleep`, `CheckForMutexes`, `FileExists`, `DirExists`, `DeleteFile`, `DelTree`, `RegQueryStringValue`, `RemoveQuotes`, `AddBackslash`, `ExtractFileDir`, `Pos`, `Copy`, `Length`, `UpperCase`, `LowerCase`, `Trim`, `IntToStr`, `StrToIntDef`.
- **Constants:** `True`, `False`, the fourteen page ids from `wpWelcome` to `wpFinished`, the steps the events take, `ewNoWait`, `ewWaitUntilTerminated`, `SW_HIDE`, `SW_SHOWNORMAL`, `mbConfirmation`, `MB_YESNO`, `MB_DEFBUTTON2`, `IDYES`, `HKCU`, `HKLM`.

The list is what the scripts use, with the plain statements and string functions a script would reach for next.  Anything else is a compile error that names it: another type, statement, operator, support function, constant or event.

**Checked when the script is compiled**, each error with an id of its own (`MI801` to `MI820`) and the line of the code:

- a name that isn't declared above its line and isn't one of the lists above, and a name declared twice;
- a call with the wrong number of arguments, a value of the wrong type, and something other than a variable where a `var` parameter needs one;
- a construct outside the subset, an import that isn't the form above, and an event that isn't declared as Inno Setup's help declares it;
- a `Check:` that names something other than a function in `[Code]` that takes nothing and gives a Boolean, at the entry's line;
- a division by a zero that is written out, and `Break` outside a loop;
- in a text given whole to `ExpandConstant`, a constant that isn't supported (section 4.4) and a `{cm:Name}` that one of the languages has no text for.  A text the code puts together is checked when it is expanded.

An error the lexer finds is given alone, since nothing after it can be relied on; otherwise every error is given.

**What the code is given** is one interface, `ICodeHost`, so the tests give it their own.  Setup's is `SetupCodeHost` in `setup\Install\`: the files, registry and programs of the computer through the installation's places (section 5.2), the command line, the wizard's choices, the log, and a message box that the engine draws.  `SetupCode` beside it calls the events, writes the log's lines for them (section 6.5) and reports a failure.

**While it runs.**  These stop the code where they happen: a division by zero; a constant `ExpandConstant` can't give a value, such as `{app}` before there is a folder; an import whose library or function isn't found; calls nested more than 200 deep; and a function called where it has nothing to answer with, which is `WizardSelectTasks` or `WizardIsTaskSelected` in `InitializeSetup`, either of those or `WizardSilent` in the uninstaller, and `UninstallSilent` in setup.  The failure is logged with the file and line, and shown in a message box unless message boxes are suppressed.  Its text is English, like the log's: "An error in the script's [Code], Sample.iss line 26: Division by zero."  What setup or the uninstaller does next depends on the event (sections 5.2 and 5.3).

**As an installer Inno Setup made does it** (6.5.4, checked 31 December 2026 with a sample script that logs every event and one that tries each function):

- Integers are 32 bits and wrap.  `and` and `or` on Booleans stop at the first operand that settles the answer.  Strings compare by their characters' numbers, capitals apart from small letters.
- `UpperCase` and `LowerCase` change the letters A to Z alone.  `Trim` removes spaces and control characters from both ends.  `Copy` and `Pos` count from 1.
- `WizardSelectTasks` ticks the tasks it names, unticks one written after `!`, and leaves the others as they are; a name that is no task is passed over.  `WizardIsTaskSelected` takes names with `not`, `and` and `or`.
- `Exec` gives False and Windows' error number for a program it can't start.  A program it doesn't wait for gives 259 as its exit code.  `ExecAsOriginalUser` does what `Exec` does in a setup that nobody started with administrator rights, where the person who started it is who a program runs as either way.  In the setup that installs for all users after Windows gave it those rights, it has the setup the person started start the program, so the program runs as that person and without the rights (section 5.4); its line in the log begins `ExecAsOriginalUser`.  In an uninstaller it is `Exec`'s.
- `ParamCount` and `ParamStr` leave out the switches setup and the uninstaller give a copy of themselves: `/ELEVATEDBY`, `/COPYOF` and `/STARTEDBY` (sections 5.3 and 5.4).
- `RegQueryStringValue` leaves its variable alone when it gives False, and gives a string with a variable's name in it unexpanded.
- `DelTree` gives False for a folder that isn't there, and never goes through a link to a folder elsewhere.
- `MsgBox` is shown whatever the switches (section 6.2), with setup's title in setup and the uninstaller's in the uninstaller.
- `ParamStr(0)` is the program, and `ParamCount` counts every switch after it.  In the uninstaller the two switches it gives its own copy are left out (section 5.3).

**Left out.**  The names of Inno Setup's two other uninstall steps, `usAppMutexCheck` and `usDone`: `CurUninstallStepChanged` is called with them, before the first and after the last, as Inno Setup's is, and code can't name them.  A `Check` stops at the first name that settles it; whether Inno Setup's asks the rest has not been checked.

DVT Reminder's script is the hardest and is the acceptance test for this section (section 6.8).

## 5. The setup engine *(exists)*

One program is the setup, and a copy of it in the installation folder is the uninstaller.  At every start it looks in its own file for an installer's data and checks all of it (section 7.2):

- no data: beside an installation's record (`unins000.mfi`), or named `unins000.exe`, it is that installation's uninstaller (section 5.3).  Anywhere else it reports that it holds no installer and ends with exit code 1;
- data that is cut short or changed: it reports that the installer is damaged and should be downloaded again, and ends with exit code 1;
- good data: setup starts (section 5.1).

The two that end with exit code 1 write a log first, as setup does for any other reason it can't start (section 6.5).

The engine's own texts are English, in `engine\EngineTexts.cs`.  Those for no data and damaged data are needed where there is no data to take a text from, and the uninstaller's for a record that is missing or damaged where there is no record to take one from.  The lists of switches that `/HELP` shows, setup's and the uninstaller's, are English too (sections 6.1 and 6.7), as the log's lines are (section 6.5).  One more is a sentence for an installation asked for without what runs its script's code, which the engine always gives (section 5.2).  A failure in a script's `[Code]` is reported in English as well, by the library (section 4.6).  Everything else the engine shows comes from the language's messages, which the uninstaller has from its record.  Where a log can't be made, the engine shows the file and Windows' own words for why, and has no text of its own.  `/CHECK`, `/CHECKPAGES` and `/CHECKRUNNING` are for checking (section 9.2); the three words `/CHECKRUNNING` writes in its file are English.

### 5.1 The wizard

Pages, in order, each shown only where the script calls for it: language dialog, the question of who to install for (section 5.4), Welcome, Select Destination Location, Select Start Menu Folder, Select Additional Tasks, Ready to Install, Preparing to Install, Installing, Finished (with the `postinstall` entries of `[Run]` as tick boxes).  The pages are a native window with Windows' own controls, so they scale per monitor, mirror for right-to-left languages and are read by screen readers without extra work.  The header takes the application's palette (the top bar's dark teal, `#132322`, with its text colours); the controls keep Windows' own colours, which follow a contrast theme, and with a contrast theme on the header takes Windows' colours too.  All text comes from the language's messages.

**Two halves.**  What each page shows, checks and asks is in the library, `setup\Wizard\`, where the unit tests reach it: the pages a script calls for (`WizardPages`), setup's language (`SetupLanguage`, section 4.5), the texts with the application's name in them (`WizardTexts`), what the person has chosen and the Ready page's list (`WizardChoices`), the checks of a folder and a Start menu folder's name (`DestinationFolder`, `StartMenuFolder`), the command line (`SetupCommandLine`), what stops setup before it shows anything (`SetupStart`), who the installation is for (`InstallMode`) and what the two setups of an installation for all users tell each other (`ElevatedSetup`, section 5.4), and a silent installation (`SilentSetup`, section 6.2).  The window is the engine's, `engine\Ui\`: `WizardWindow`, `LanguageDialog`, `InstallModeDialog`, `SilentUi` (a silent installation's message boxes), and under them `Windows` (the window classes and the message loop), `Look` (fonts, colours and sizes at one scale), `ScrollPanel` and `FolderPicker`.

**Before anything is shown.**  A log that `/LOG` asks for and that can't be made stops setup (section 6.5).  Then setup settles who the installation is for and its language, and where that takes administrator rights it starts itself again with them (section 5.4).  The setup that installs does everything after that.

In order: the copies earlier uninstallers left in the temporary folder are cleared, in Windows' own where setup has administrator rights (sections 5.3 and 5.4); who the installation is for is taken from the script, the command line and an earlier installation; the language is chosen (section 4.5), with its dialog where the script calls for one; the question of who to install for is asked, where the script has it asked, in that language; and a setup that is to install for all users without administrator rights starts itself again with them and waits (section 5.4).  Then, in the setup that installs, the script's `InitializeSetup` is called, which can end setup (section 5.2), then a running copy of the program is looked for (`AppMutex`, section 6.3), then the pages.  The pages start from the folder, the Start menu folder and the tasks the command line gives (section 6.1), over the earlier installation's or the script's.

**Which pages** (Inno Setup's help, Wizard Pages, read 31 December 2026, with its defaults for a directive that isn't set):

| Page | Shown |
|---|---|
| Welcome | Only with `DisableWelcomePage=no` |
| Select Destination Location | Unless `DisableDirPage=yes`.  `auto`, the default, hides it when there is an earlier installation and `UsePreviousAppDir` is not `no` |
| Select Start Menu Folder | When the script has `[Icons]`, unless `DisableProgramGroupPage=yes`.  `auto`, the default, hides it when the earlier installation recorded a Start menu folder |
| Select Additional Tasks | When the script has `[Tasks]` |
| Ready to Install | Always |
| Preparing to Install | Only when a running program uses a file the installation replaces or deletes (`CloseApplications`, section 6.3).  Otherwise it is passed through, with the script's code told of it.  Inno Setup's `PrepareToInstall` event, which also stops at it, is not in the subset |
| Installing, Finished | Always |

**The pages.**

- *Select Destination Location.*  The folder is the earlier installation's or the script's (`InstallDefaults`).  Browse is Windows' own folder picker, where a path can be typed or pasted, and the last part of `DefaultDirName` is added to the folder chosen.  Next refuses a path that is not a drive or a share and a folder, is longer than 240 characters, or has a name Windows can't use, each with its own message; it asks before using a folder that is there already, unless it is the earlier installation's; and it asks when the drive has less room than the files need.  The room needed is the size of the files in the installer, shown in megabytes, or gigabytes from 1 GB, to one decimal place with a full stop, whatever the language.
- *Select Start Menu Folder.*  A name, which can have backslashes for a folder inside another.  Browse opens at the Start menu's programs folder and takes a folder under it.  With `AllowNoIcons=yes` there is a "Don't create a Start Menu folder" box.  The characters a name can't have are taken to be a file name's, which the message lists; Inno Setup's help doesn't give them.
- *Select Additional Tasks.*  Tick boxes in the script's order, entries one after another with the same `GroupDescription` under one heading, in a panel that scrolls when they don't fit.  The earlier installation's tasks are the starting ticks (section 5.2).
- *Ready to Install.*  The folder (unless `DisableDirPage=yes`), the Start menu folder (when one will be made, unless `DisableProgramGroupPage=yes`) and the ticked tasks under their headings, in a read-only box.
- *Preparing to Install.*  Install on Ready to Install looks for the running programs (section 6.3).  With none found the installation starts.  Otherwise this page lists them by the names Windows has for them, in a read-only box under the language's `ApplicationsFound2`, or `ApplicationsFound` where none will be started again, with two choices: "Automatically close the applications", which is chosen, and "Do not close the applications".  Next starts the installation with the choice made, and Back returns to Ready to Install, where Install looks again.  Of the two choices Tab stops at the one chosen and the arrow keys reach the other, which is Windows' own rule for a group.
- *Installing.*  The status, the file being written and a progress bar, from `IInstallEvents`.  The status is first `StatusClosingApplications` and last `StatusRestartingApplications` where programs are closed and started again.  The installation runs on a thread of its own and the window stays live.  Cancel asks first, and the installation goes on until the answer; a cancelled or failed installation is undone (section 5.2), and what could not be put back is listed.  A file that can't be replaced is asked about with Windows' own Abort, Retry and Ignore box: Retry tries again, Ignore leaves the file out, Abort cancels.  Those three button names are Windows', in Windows' language and not setup's.  The same box asks about programs that could not be closed, with the language's `ErrorCloseApplications`: Retry closes again, Ignore goes on with them running, Abort cancels.  With `/NOCANCEL` the Cancel button is greyed on this page and the close button does nothing.  This page alone is the window of a `/SILENT` installation (section 6.2).
- *Finished.*  A tick box for each `postinstall` entry of `[Run]`, ticked.  Finish starts the ticked ones.  Closing the window any other way starts none.

Cancel, Escape and the close button ask before leaving, with Inno Setup's own question, on every page before Installing.

**The script's code** (section 4.6) is told of each page as it is shown, going back included, and of Preparing to Install between Ready to Install and Installing (`CurPageChanged`, with Inno Setup's number for the page: 1, 6, 8, 9, 10, 11, 12 and 14 for the pages here).  The ticks on the tasks page are set again after each call, so `WizardSelectTasks` shows.  Code that fails there is reported and the wizard goes on.  `CurStepChanged(ssDone)` is called as the last page is left, after the ticked programs are started, and `DeinitializeSetup` however setup ends once `InitializeSetup` was called.  A message box the code shows belongs to the wizard's window.

**Keyboard and screen readers.**  Tab takes the page's controls in the order a person reads them, then Back, Next and Cancel; Enter is Next unless the keyboard is on another button; Escape is Cancel; a key marked in a text works with Alt.  Each page puts the keyboard on its first control.  The window is not a dialog, so it answers what a dialog is asked: which button Enter presses, and, from a box of several lines, which control Tab goes to next; unanswered, Tab stayed in the Ready to Install page's list (found 1 January 2027).  A box is named for a screen reader by the text before it, which is Windows' own rule, and `/CHECKPAGES` lists what each control is named (section 9.2).

**Scale.**  Sizes are worked out from the monitor's scale when the window is made and again when it moves to a monitor with another scale.  The language dialog does the same: it is sized for the new scale where Windows puts it and everything in it is made again, with the list on the language it was on.  The uninstaller's window does too (section 5.3).  Where the wizard opens after the language dialog has been moved is not decided by the dialog: it opens in the middle of the monitor Windows gives it.  The font is the language's `DialogFontName` and `DialogFontSize` where its `[LangOptions]` sets them, and Segoe UI at 9 points otherwise.  The icon in the header and the title bar is the setup exe's own: the script's `SetupIconFile`, or the engine's for a script that names none (section 7.1).  The language dialog, a silent installation's window and the uninstaller have the same one.  The windows look for the script's first, then the engine's, and a program with neither has no icon in its header.

**Exit codes** are section 6.4's: 0 after Finish, 2 for a cancel before Installing (the language dialog's Cancel included), 5 for a cancel while installing, 4 for a failure while installing, 3 where the script's code failed as installing began, 1 where setup would not start, which includes `InitializeSetup` giving False and Cancel at the question about a running copy.

**Not built.**  A licence, information or user details page, a password, and `[Types]` and `[Components]` with their pages: no script uses them, and the reader refuses a script that does (section 4).  The reader also refuses `DisableReadyPage`, `DisableFinishedPage`, `ExtraDiskSpaceRequired`, `DirExistsWarning`, `AppendDefaultDirName`, `AppendDefaultGroupName`, `UsePreviousLanguage` and `LanguageDetectionMethod`, which no script sets; the wizard does what Inno Setup does when each is left out.  `WizardStyle` is read and changes nothing, since the wizard has one look.  `MinVersion` and `ArchitecturesAllowed` are read and not yet checked when setup starts.  Nothing restarts Windows at the end.

### 5.2 Installing

1. `InitializeSetup`, then the `AppMutex` check.
2. The previous installation, if there is one (section 10): its folder, group and tasks are the defaults.
3. Preparing to Install: programs using files that will be replaced or deleted are looked for (`CloseApplications`, through Windows' Restart Manager, section 6.3).
4. `CurStepChanged(ssInstall)`; the programs found are closed; `[InstallDelete]`; files; shortcuts; registry; the uninstaller and the uninstall entry.
5. `[Run]` entries without `postinstall`, each one's `Check` asked as its turn comes; the closed programs are started again; `CurStepChanged(ssPostInstall)`; the `Check` of each `postinstall` entry; then the Finished page and its `postinstall` entries.  `ChangesAssociations` tells Windows that file associations changed.
6. `CurStepChanged(ssDone)`; `DeinitializeSetup`.

A failure part-way rolls back what this run did.

The order of the events is the one an installer Inno Setup 6.5.4 made keeps (checked 31 December 2026), and differs from this section as it was first written in one place: the `[Run]` entries without `postinstall` come before `CurStepChanged(ssPostInstall)`, not after it.  Where the programs are closed and started again in that order was checked against it too (1 January 2027).

**What exists.**  `Installer.Run` in `setup\Install\` does step 4 and step 5 up to the Finished page.  It has no window: it takes an installer's data, the folder, the Start menu folder's name, the ticked tasks, the language and the script's code, and tells its caller what it is doing through `IInstallEvents` (the status text, the file, the bytes written out of all of them).  The wizard calls it (section 5.1), and so does a silent installation (section 6.2).  Given a log (section 6.5), it writes a line for each thing it does or leaves out.  The `AppMutex` check of step 1 is `SetupStart.NoCopyRuns` (section 6.3).  `InitializeSetup`, `CurStepChanged(ssDone)` and `DeinitializeSetup` are called by whoever calls it: the engine's start, and the wizard or `SilentSetup`.  The look of step 3 is `RunningPrograms.Look`, made by the wizard or `SilentSetup`, and the installation is given the programs to close (section 6.3).

- **The script's code** (section 4.6) is `SetupCode`, made by `SetupStart.Code` from the installer's script.  What each event's result or failure does is an installer Inno Setup made's (checked as above):

  | Event | False | Code that fails |
  |---|---|---|
  | `InitializeSetup` | Setup ends with exit code 1, and shows nothing | Reported; setup ends with exit code 1 |
  | `CurPageChanged` | | Reported; setup goes on |
  | `CurStepChanged(ssInstall)` | | Reported; setup ends with exit code 3 and nothing installed |
  | A `Check` | Its entry is left out | Reported; its entry is left out |
  | `CurStepChanged(ssPostInstall)`, `CurStepChanged(ssDone)`, `DeinitializeSetup` | | Reported; setup goes on |

  `DeinitializeSetup` is called whenever `InitializeSetup` was, however setup ends: after a False, a failure, a running copy, a cancel or an installation.  A `Check` is asked once, when its entry's turn comes, and not at all for an entry that `skipifsilent` leaves out.

- **Where things go.**  The installation reaches Windows' folders and registry only through `IInstallPlaces`.  `WindowsPlaces` gives Windows' own, with the 64-bit view of the registry.  The `auto` constants are the `common` ones in an installation for all users and the `user` ones otherwise; one person has a single Program Files (`{userpf}`) and Common Files (`{usercf}`), whatever number follows `autopf` or `autocf`.  `{tmp}` is a folder of setup's own in the temporary folder, made when a script first asks for it and removed when setup ends.  With administrator rights it is in Windows' own temporary folder, and can't be written to without them (section 5.4).
- **The order** is Inno Setup's, from its help: `[InstallDelete]`, the folders, the files, the shortcuts, the registry, then the uninstall entry, the uninstaller and its record (section 5.3), then `[Run]` and `ChangesAssociations`.  In a silent installation the script's code is told of the last page (`CurPageChanged(wpFinished)`) before the `postinstall` entries that are left are started.
- **Files.**  Each is written beside where it goes and takes its place in one step, with its source's date.  Without `ignoreversion` the rules are those of Inno Setup's help: a file that is there stays unless the new one has a later version, a file with no version is replaced, and a new file with no version never replaces one that has.  A file that can't be replaced is tried four more times, a second apart, and then it is the person's choice: again, leave it out, or cancel.  A read-only file is replaced only on their answer.
- **Shortcuts** are made with Windows' shell link object, and get `.lnk` after their name.  A `Filename` that is an address makes an internet shortcut (`.url`).  Without `WorkingDir` the program starts in its own folder.  With `AllowNoIcons` and no Start menu folder chosen, a `{group}` shortcut with no `Tasks` is left out.
- **The registry.**  `string` sets a value, and with no `ValueName`, or an empty one, the key's default value.  `none` makes the key.  The `uninsdelete` flags go into the record (section 5.3).
- **Tasks.**  An entry with `Tasks` is acted on when the expression holds for the ticked tasks.
- **`[Run]`.**  An entry without `postinstall` is run when everything else is done, and waited for unless it is `nowait`.  The `postinstall` ones are handed back for the last page, each with its `Description` or, without one, the language's `RunEntryExec` text.  `skipifsilent` leaves an entry out of a silent installation, which has no last page and runs the `postinstall` entries that are left, as an installer Inno Setup made does (section 6.2).  A program that can't be started is reported and the rest still run.  Whoever starts a program gets its exit code when it was waited for, which goes into the log.  A `postinstall` entry is marked to run as the person who started setup (`ProgramToRun.AsOriginalUser`), which matters only in a setup Windows gave administrator rights to (section 5.4); an entry without `postinstall` runs as setup does.
- **Undoing.**  Every change goes through a journal.  A file or folder that is replaced or deleted is first moved to a folder beside the installation folder (`<folder>.mfi-undo-` and eight characters), and a registry value's earlier state is kept.  A failure or a cancel puts all of it back, the last change first, and reports what couldn't be put back; a success removes what was set aside.  An upgrade therefore needs room for the replaced files twice until it ends.  The uninstaller, its record and the uninstall entry are the last things saved, and nothing is undone after them: `[Run]` comes later.
- **What setup won't install.**  `Installer.Run` refuses a script with `[Code]`, or with a `Check` on a `[Run]` entry, when it is given nothing to run the code with: a `Check` that nothing can ask is not passed over.  The engine always gives it the code.  An installation Inno Setup made is installed over and taken over (section 10).
- **The defaults** a wizard or a silent installation starts from are `InstallDefaults`: the earlier installation's folder (unless `UsePreviousAppDir=no`), Start menu folder and tasks, read from its uninstall entry, and the script's otherwise.  A task the earlier installation didn't have is ticked unless it is `unchecked`.

Errors are in setup's language, from Inno Setup's messages, with Windows' own words after them.  The engine is built without .NET's texts, so an exception's message can be a name and not a sentence; where the error is one of Windows', the text is asked of Windows.

### 5.3 The uninstaller

`unins000.exe` in the installation folder, with a record of everything the installation made.  It copies itself to a temporary folder and runs from there, so it can delete its own folder.  It removes what the record lists, applies the `uninsdelete` registry flags and `[UninstallDelete]`, and runs `InitializeUninstall` and `CurUninstallStepChanged`.  An upgrade adds to the record; it never starts a second uninstaller.

**What exists** (decided 31 December 2026; an installation for all users, 1 January 2027).  A running copy of the program is looked for by the script's `AppMutex` (section 6.3), and a script's own `InitializeUninstall` can close one before that.

- **The two files.**  `unins000.exe` is the setup exe's own program without the installer's data, with the headers' pointer to a signature cleared, since a signature on the setup exe comes after the data and is not copied.  An installer made with a signed uninstaller (section 7.1) has that one's signature in its data, and setup puts it on the program as it writes the file, which is then the file that was signed, byte for byte.  The copy the uninstaller runs from the temporary folder is the same file, signature and all.  The record is `unins000.mfi` beside it: the mark `MFIUNINS`, the layout's number, the application's id and name, the installation folder, whether it is for all users, whether the script has `ChangesAssociations`, the installation's language with its options and the uninstaller's nine messages, one line for each thing to deal with (a file, a folder to remove when empty, a registry value or key, an `[UninstallDelete]` entry), the Start menu folder's name, the lines of the script's `[Code]` with the file and line of each, the language's custom messages when there is code to ask for them, the names of the script's `AppMutex`, and a SHA-256 of all of it, so a record that is cut short or changed is never acted on.  The layout is number 4.  A record of another layout is read as no record: layout 1 had no texts, layout 2 no code and layout 3 no mutexes, and no released installer wrote any of them.  An upgrade writes the earlier record's lines before its own, each thing once, and takes the later installation's name, folder, language, code and mutexes.
- **The texts.**  The uninstaller has no installer's data, so the installation saves the messages it shows in the record, in the installation's language: `UninstallAppFullTitle`, `ConfirmUninstall`, `UninstallAppRunningError`, `WizardUninstalling`, `UninstallStatusLabel`, `StatusUninstalling`, `UninstalledAll`, `UninstalledMost` and `OnlyAdminCanUninstall`.  The name in them is `AppName`: Inno Setup's help has `UninstallDisplayName` for Windows' list alone.  The texts are kept by name, so the ninth, added with section 5.4, changed no layout: a record written before it has none, and is of an installation for one person, whose uninstaller never shows it.
- **An installation for all users** is removed with administrator rights (section 5.4).  Its uninstaller, started without them, starts itself again with Windows' "run as" verb before it makes its copy, with its own switches and `/ELEVATEDBY=` with its process id, waits, and ends with that one's exit code.  A person who refuses Windows' question has nothing removed, and the uninstaller ends with exit code 2, as for No to its own question.  One that is marked `/ELEVATEDBY` and still has no rights, or that can't be started again at all, shows `OnlyAdminCanUninstall` unless message boxes are not shown, and ends with exit code 1.  With `/LOG` each of those is in the log.  The uninstaller of an installation for one person asks for nothing.
- **The folders in the record** are the folders files were installed into, the folders inside those and the Start menu folder that something was put in, and any folder the installation made.  One that was there before is listed too, so an installation taken over (section 10) leaves no empty folder of its own.  The desktop and the folder of programs that start with Windows are never listed.
- **Two processes.**  A program can't delete its own file.  The uninstaller in the installation folder clears the copies earlier uninstallers left in the temporary folder, copies itself to `mfi-uninstall-` and eight characters in the temporary folder, and starts the copy, in that folder, with its own switches and two more, `/COPYOF=` with its path and `/STARTEDBY=` with its process id.  With administrator rights the folder is in Windows' own temporary folder, and can't be written to without them (section 5.4).  The copy calls the script's `InitializeUninstall`, asks the question, looks for a running copy of the program (section 6.3), removes the installation and writes the exit code on a line to its standard output, which the uninstaller reads and ends with.  The question was the first uninstaller's until the script's code was run: `InitializeUninstall` comes before the question in an installer Inno Setup made, and the code runs in one process, the copy.  A copy that is answered No stays in the temporary folder like any other.  The copy waits for the uninstaller to end, up to ten seconds, then deletes `unins000.exe`, the record and the folders that are empty, trying again for up to five seconds: Windows keeps an ended program's file from being deleted while whoever started it still holds it.  Then it shows the closing message.  The copy can't delete itself either: it stays, and the next setup or uninstaller made here with the same rights clears it.  Where no copy can be made or started, the uninstaller does the work itself and leaves its own two files and the folder.
- **The order** follows Inno Setup's help (Installation Order, read 31 December 2026).  The files, shortcuts and registry lines are undone last first, an upgrade's before an earlier version's; then the folders, deepest first, each only when it is empty; then `[UninstallDelete]` in the script's order; then the uninstall entry, and Windows is told when the script has `ChangesAssociations`.  A registry entry with `uninsdeletevalue` and `uninsdeletekeyifempty` has its value removed before the key is looked at.  A key that goes when empty is looked at after a key inside it only when the script has it first, since the last entry is undone first.  A flag that removes a key does nothing on an entry with no `Subkey`.  The uninstall entry is removed only when it names this installation's folder.
- **What stays.**  Nothing stops an uninstallation part-way.  A file that can't be deleted, in use or marked read-only, is left, and so is the folder it is in; the closing message is then `UninstalledMost` and not `UninstalledAll`.  Inno Setup's help has a flag for taking a read-only mark off first, `uninsremovereadonly`, which no script uses and the reader refuses.  A folder is only ever removed empty, apart from a `filesandordirs` entry of `[UninstallDelete]`, and that removes a link to a folder elsewhere as a link and never goes through it.  What a person put in the installation folder stays, and the folder with it.
- **The window** (`engine\Ui\UninstallWindow.cs`) is the wizard's header with `WizardUninstalling` and `UninstallStatusLabel`, the status `StatusUninstalling` and a progress bar, with no buttons: an uninstallation is not cancelled.  The work runs on a thread of its own.  The question and the closing message are Windows' own message boxes, the question with No as its default.
- **The script's code** (section 4.6) is read from the record, with `{app}`, `{group}`, the language's custom messages and the command line to expand constants with.  The order is an installer Inno Setup 6.5.4 made's (checked 31 December 2026): `InitializeUninstall`; the question; the look for a running copy (`AppMutex`, checked 1 January 2027); `CurUninstallStepChanged` with the step before the first, then with `usUninstall`, when every file is still there; the removal; `CurUninstallStepChanged(usPostUninstall)`, when the files have gone, then with the step after the last.  `InitializeUninstall` giving False, or code that fails there, at the step before the first or at `usUninstall`, ends the uninstaller with exit code 1 and nothing removed.  Code that fails at `usPostUninstall` is reported and the uninstaller goes on.  Setup's own functions, the wizard's, fail there (section 4.6).  Code in a record that doesn't check is a damaged record.
- **A record that is missing or damaged.**  The uninstaller removes nothing, reports that in English with how to remove the application by hand, and ends with exit code 1.
- **Switches and exit codes** are section 6.7's.

### 5.4 Privileges

`PrivilegesRequired=lowest` installs for the person running it: their profile, `HKCU`, no elevation.  `admin` installs for all users, and the engine starts itself again elevated, as its own manifest is `asInvoker`.  `PrivilegesRequiredOverridesAllowed=dialog` asks which, and `/ALLUSERS` and `/CURRENTUSER` answer without asking.

**What exists** (decided 1 January 2027).

- **The script's own way** is `PrivilegesRequired`: `lowest` for the person running setup, `admin` for all users.  Inno Setup's default is `admin`, so a script without the directive installs for all users.  An installation for all users has the `common` folders for its `auto` constants and its uninstall entry under `HKLM` (section 5.2).
- **What changes it** (`InstallMode` in `setup\Wizard\`), first that applies:
  1. `/ALLUSERS` or `/CURRENTUSER`, where `PrivilegesRequiredOverridesAllowed` has `commandline` or `dialog`.  Where it has neither, the switch is passed over and the log has a line for it.  With both switches, `/ALLUSERS`.
  2. The way an earlier installation of the application was made, where `dialog` is allowed and `UsePreviousPrivileges` is not `no`.  The uninstall entry is looked for under both `HKLM` and `HKCU`, the script's own way first.
  3. The question, where `dialog` is allowed.  With `/SUPPRESSMSGBOXES` and a silent switch it is not asked, and the recommended choice is taken, which is the script's own way.
  4. The script's own way.
- **A silent installation is asked the question too**, unless it has `/SUPPRESSMSGBOXES`: an installer Inno Setup 6.5.4 made with `/VERYSILENT` alone shows it and waits (checked 1 January 2027).  Over an earlier installation that one asked nothing, and with `/SUPPRESSMSGBOXES` it took the recommended choice.
- **The question** (`engine\Ui\InstallModeDialog.cs`) is a window of the engine's own, like the language dialog, and comes after it, in the language chosen.  Its texts are the language's `PrivilegesRequiredOverride` messages: the title, the instruction, the sentence with the application's name, and the two buttons, the recommended one first with the text that has "recommended" in it, then the other, then Cancel.  The button for all users has Windows' shield when pressing it will have Windows ask.  Cancel, Escape and closing the window end setup with exit code 1 and nothing installed, which is the exit code an installer Inno Setup made gives there (checked 1 January 2027).
- **A constant in `AppId`.**  Setup looks for the earlier installation before it asks, so before the wizard has anything to give a constant its value.  A script whose `AppId` has a constant, with `dialog` allowed and `UsePreviousPrivileges` not `no`, stops the compile (section 7.1), as Inno Setup's compiler stops it.  The doubled brace of an id written `{{...}` is no constant.
- **Two setups.**  A setup that is to install for all users and has no administrator rights starts itself again with Windows' "run as" verb, which has Windows ask the person, with its own command line and `/ELEVATEDBY=` with the name of a pipe.  The first setup stays until the second has ended and ends with its exit code.  The second installs: `InitializeSetup`, the wizard and everything after are its own.  The first tells it the language over the pipe, so nothing is asked twice, and hands it the log.  A setup started with `/ELEVATEDBY` installs for all users whatever else its command line has, and never asks for rights again: without them it shows `AdminPrivilegesRequired` and ends with exit code 1, and when the setup that started it can't be reached it ends with exit code 1 and a line in the log.  A setup that already has administrator rights when a person starts it installs for all users as it is, with no second setup.
- **A refused request.**  A person who answers No to Windows has nothing changed: the first setup takes its log back, adds a line and ends with exit code 2, setup's code for a cancel before anything was installed.  That code was chosen without a check of what an installer Inno Setup made gives there, which takes a person at Windows' question.  Where the copy can't be started for any other reason, setup shows `AdminPrivilegesRequired` and ends with exit code 1.
- **One log.**  The first setup closes its log's file and the second adds to it: the switches, the account and the install mode from the first, everything from "administrator rights" on from the second, its own start lines among them, and one exit code at the end (`SetupLog.HandOver`, `Continue`).  A silent installation's kept lines go over the pipe with the rest, so a failure in the second writes one file with both.  After the hand-over the first writes nothing.
- **Programs that run as the person.**  Two kinds of program are not to run with the rights Windows gave setup: a `[Run]` entry marked `postinstall`, whether ticked on the Finished page or run at the end of a silent installation, and what a script's code starts with `ExecAsOriginalUser` (section 4.6).  The second setup asks the first to start each over the pipe and is told whether it started and, when it was waited for, its exit code (`ElevatedSetup` and `OriginalSetup` in `setup\Wizard\`).  A `[Run]` entry without `postinstall`, and what `Exec` starts, run with setup's rights.  Where the first setup has gone, the program is not started, and is reported as any program that can't be started is.  A setup that had administrator rights from the start has no first setup, and starts every program itself.
- **The pipe** is named `multifariousInstaller-` and a new GUID, takes one client, and has Windows' default security for a pipe, under which the account that made it and administrators can connect: the second setup can be another account's, where a person without administrator rights gives an administrator's name and password.  What crosses it from the first setup is the language's name and the log; what crosses it from the second are the programs to start, which the first starts with its own rights and no more.
- **The uninstaller** of an installation for all users asks for the same rights (section 5.3).
- **Temporary folders** (`TemporaryFolders` in `setup\Install\`, decided 2 January 2027).  Setup and the uninstaller each run programs from a folder they make for a while: the uninstaller's copy, and what a script puts in `{tmp}` and starts.  A program with administrator rights makes that folder in `{win}\Temp`, whoever the installation is for.  Administrators own it and have full control of it with the system, other users can read and run what is in it, for a program that runs as the person, and it takes no permissions from the folder it is in.  The permissions are there from the moment it is made, and a folder that is there already is never taken.  Where it can't be made, the uninstaller does the work itself, as it does when it can make no copy.  A program without administrator rights uses the person's temporary folder and leaves the permissions alone.
  - *Why not the person's temporary folder.*  The account has full control of it, so a program without the rights can rename any folder in it, whatever that folder's own permissions, and put another in its place (tried 2 January 2027, in a folder made for it).  Holding the copy open until it has started would not do either: a library could be put beside it.
  - *Clearing the copies.*  A program with the rights looks in `{win}\Temp` only, and passes over a folder that administrators or the system don't own, since anybody can make one there and change it for a link.  One without the rights looks in the person's temporary folder only.
  - *Logs* are still in the temporary folder of the account (section 6.5): nothing runs them.

Not checked against an installer Inno Setup made, and chosen here: a switch wins over an earlier installation; `/ALLUSERS` wins over `/CURRENTUSER`; the script's own way wins where the application is installed both ways; the question is asked of a setup that already has administrator rights; and the exit code after a refused request.

## 6. Silent installation *(exists)*

The programs' own updaters and IT deployment tools install silently, so silent installation is designed and checked in its own right.  DVT Reminder's IT deployment guide and its script are the reference: what the guide tells an administrator must be true of an installer made here.

### 6.1 Switches

Switches are case-insensitive and start with `/`.

| Switch | Effect |
|---|---|
| `/SILENT` | No wizard; the progress window and error messages are shown |
| `/VERYSILENT` | No window at all; error messages are still shown unless suppressed |
| `/SUPPRESSMSGBOXES` | Setup's own message boxes are not shown and take a fixed answer (section 6.2).  Only with one of the two above |
| `/NORESTART` | Never restart Windows, whatever the installation asks |
| `/RESTARTEXITCODE=n` | The exit code when the installation succeeded and Windows needs a restart; 0 without it |
| `/DIR="path"` | The installation folder.  After `expand:` its constants are given their values.  A path that is not a full one is taken from the folder setup was started in |
| `/GROUP="name"`, `/NOICONS` | The Start menu folder, with `expand:` as for `/DIR`, and ignored with `DisableProgramGroupPage=yes`; no Start menu folder, only with `AllowNoIcons=yes` |
| `/TASKS="a,b"` | These tasks only; `/TASKS=""` ticks none |
| `/MERGETASKS="a,!b"` | These changes to the default or remembered tasks: a name ticks, a name after `!` unticks |
| `/LANG=name` | The language, by its `[Languages]` name |
| `/LOG`, `/LOG="file"` | Write a log: in the temporary folder, or to the file named (section 6.5) |
| `/CLOSEAPPLICATIONS`, `/NOCLOSEAPPLICATIONS` | Close the running programs that use the files, or leave them running, whatever the script's `CloseApplications` (section 6.3) |
| `/FORCECLOSEAPPLICATIONS`, `/NOFORCECLOSEAPPLICATIONS` | Close a program that doesn't close when asked, or don't, whatever the script has.  It closes nothing where programs are not closed |
| `/LOGCLOSEAPPLICATIONS` | The log lists each file looked at for a program using it |
| `/RESTARTAPPLICATIONS`, `/NORESTARTAPPLICATIONS` | Start the closed programs again afterwards, which is what setup does without either, or start none |
| `/ALLUSERS`, `/CURRENTUSER` | Install for all users, or for the person running setup, where the script's `PrivilegesRequiredOverridesAllowed` has `commandline` or `dialog`.  Passed over, with a line in the log, where it has neither (section 5.4) |
| `/NOCANCEL` | An installation can't be cancelled once it has begun: Cancel is greyed and the close button does nothing, in a `/SILENT` installation's window and on the wizard's Installing page |
| `/SP-` | Accepted; there is no opening question to turn off |
| `/Name=value` | Any other switch is kept for the script: `{param:Name\|default}` and `ParamStr` |

The projects' own updaters pass `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`, some with `/CLOSEAPPLICATIONS`.  One passes `/RELAUNCH`, read with `{param:RELAUNCH|no}`.  About ten scripts read `/DesktopIcon=1`, `/RunAtStartup=1` and `/FileAssociations=1` in `[Code]` and tick the matching tasks, which needs `CurPageChanged(wpSelectTasks)` to run in a silent installation as it does in Inno Setup, with the pages passed through unseen.

An unknown switch is not an error.  `/LOADINF`, `/SAVEINF`, `/TYPE`, `/COMPONENTS`, `/PASSWORD`, `/NOSTYLE`, `/REDIRECTIONGUARD` and `/NOREDIRECTIONGUARD` are accepted and ignored, since the scripts have nothing for them to act on.  `/HELP` and `/?` list the switches in a message box, in English, and end with exit code 0; with a silent switch and `/SUPPRESSMSGBOXES` they show nothing.

The table is Inno Setup's own list, from its help (Setup Command Line Parameters, read 30 December 2026).

A value that can't be used is not an error either, as from an installer Inno Setup made (checked 31 December 2026): a `/LANG` that names none of the installer's languages is passed over, and so is a name in `/TASKS` or `/MERGETASKS` that is none of the script's tasks, so `/TASKS="nosuch"` ticks none.  A `*` before a task's name, which Inno Setup has for a task's child tasks, is taken off: the scripts have no child tasks.

**What exists** (decided 31 December 2026).  `SetupCommandLine` in `setup\Wizard\` reads every switch in the table.  Acted on: `/SILENT`, `/VERYSILENT`, `/SUPPRESSMSGBOXES`, `/DIR`, `/GROUP`, `/NOICONS`, `/TASKS`, `/MERGETASKS`, `/LANG`, `/LOG`, `/NOCANCEL`, `/ALLUSERS` and `/CURRENTUSER` (section 5.4), the seven switches about closing and restarting programs (section 6.3), `/HELP` and `/?`, and every `/Name=value` kept for `{param:Name|default}`.  The wizard starts from `/DIR`, `/GROUP`, `/NOICONS`, `/TASKS` and `/MERGETASKS` too (`WizardChoices`), and follows the switches about programs.  Of two switches for one thing, the one that turns it on is followed, wherever each comes: `/NOCLOSEAPPLICATIONS /CLOSEAPPLICATIONS` closes, in either order.  Read, with nothing to act on yet: `/NORESTART` and `/RESTARTEXITCODE` (nothing restarts Windows).  `/ELEVATEDBY=name` is setup's own, given to the copy of itself it starts with administrator rights (section 5.4); `/HELP` doesn't list it, and a script's code is not given it.

### 6.2 What a silent installation does

- It shows no wizard and no language dialog: the language is the one the dialog would have started on (section 4.5).  `/SILENT` shows the wizard's window with the Installing page alone; `/VERYSILENT` shows no window.
- It takes the defaults a person would get by pressing Next: the remembered folder and tasks on an upgrade, the script's defaults otherwise, then the switches.
- `[Run]` entries marked `skipifsilent` are skipped; the others run, their `Check:` functions asked first.  That includes a `postinstall` entry without `skipifsilent`: there is no last page to offer it on.  It runs as the person who started setup, as it would from the last page (section 5.4).
- The question of who to install for is asked of a silent installation too, where the script has it asked, unless the command line has `/SUPPRESSMSGBOXES`, `/ALLUSERS` or `/CURRENTUSER`, or the application is installed (section 5.4).  So is Windows' question about administrator rights, which no switch of setup's answers.
- With `CloseApplications` on, programs using the files are closed and restarted without a question (section 6.3).
- Setup's own message boxes take a fixed answer under `/SUPPRESSMSGBOXES`.  Three are asked here, and each takes the answer Inno Setup's help gives: Yes to carry on with less room on the drive than the files need, and Abort for a file that can't be replaced or is marked read-only and for programs that could not be closed, which undoes the installation (the table below).  The help lists more, and none of those is asked here: keeping a newer file and overwriting an existing one are the questions of the `[Files]` flags `promptifolder` and `confirmoverwrite`, which the reader refuses (section 4.2); the warning that the folder exists is not shown in a silent installation (below); no box here has Retry and Cancel alone; and the `PrivilegesRequiredOverridesAllowed` question, which takes the recommended choice, comes with an installation for all users (section 5.4).
- `MsgBox` in `[Code]` is not suppressed: Inno Setup shows it in a silent installation whatever the switches, and so does this engine.  A script that must stay silent tests `WizardSilent` or `UninstallSilent` first, as DVT Reminder's does.  `SuppressibleMsgBox`, which is suppressed and takes a default, is not in the subset (section 4.6) because no script uses it; add it with the first script that does.
- Setup's own boxes never wait for a person under `/SUPPRESSMSGBOXES`.  A silent installation that can't go on ends with an exit code.

**What exists** (decided 31 December 2026).  What a silent installation decides is `SilentSetup` in `setup\Wizard\`, which takes what it shows and asks as an `ISilentUi`; the engine's is `SilentUi`, with Windows' own message boxes and the wizard's window.

The script's code (section 4.6) is told of each page a wizard would show, in the wizard's order and with the same numbers, then of Preparing to Install and Installing, and of the last page before the `postinstall` programs are started (`CurPageChanged`).  That is how a script ticks tasks from its own switches: `WizardSelectTasks` on the tasks page changes what is installed.  A page's check is made as the page is left, so the code is told of no page after one that setup ends on.  A wizard shows no folder page over an earlier installation, and there a folder that can't be used ends setup with exit code 1 once Ready to Install is reached; an installer Inno Setup made goes on to Installing and ends with exit code 3 (checked 31 December 2026), which is not followed.

| Where the wizard would stop | A silent installation | With `/SUPPRESSMSGBOXES` |
|---|---|---|
| A folder, or a Start menu folder's name, that can't be used | The page's message, then exit code 1 | Exit code 1 |
| The folder is there already | Nothing: it installs | The same |
| Less room on the drive than the files need | The page's question; No ends with exit code 2 | Yes |
| A running program uses a file (the Preparing to Install page) | Nothing: it is closed, and started again afterwards | The same |
| A program that could not be closed | Windows' Abort, Retry and Ignore box, with `ErrorCloseApplications` | Abort: nothing is changed, exit code 5 |
| A file that can't be written | Windows' Abort, Retry and Ignore box | Abort: the installation is undone, exit code 5 |
| A `[Run]` program that can't be started | A message, and the installation stands | No message |
| The installation fails | The error, then exit code 4 | Exit code 4 |
| Setup can't start, or can't get the administrator rights an installation for all users needs | The reason, then exit code 1 | Exit code 1 |
| A running copy of the program | Section 6.3 | Exit code 1 |
| The script's `InitializeSetup` gives False | Exit code 1, and nothing is shown | The same |
| The script's code fails | The failure, then what section 5.2 has for the event | No message |

The second row is not what Inno Setup's help gives for the folder-exists warning, which it lists among the boxes that take Yes when suppressed.  An installer Inno Setup 6.5.4 made asks nothing there in a silent installation, suppressed or not (checked 31 December 2026), and this follows the installer.  The first row and the last were checked against that installer too, as were the tasks an upgrade starts from, a `/DIR` that is not a full path, and the `[Run]` entries that run; the results are on the issue this was built for.  The rows for too little room, a program that can't be started and an installation that fails could not be brought about with it, and follow the help.  The two rows about running programs, and the row for a file that can't be written, were checked against it with a program that holds its own file (1 January 2027, section 6.3).

### 6.3 Running copies

Setup and the uninstaller must not replace a program that is running.  Three mechanisms, in the order they act:

1. The script's own `[Code]`, in `InitializeSetup` and `InitializeUninstall`.  DVT Reminder sets the program's exit event, waits five seconds for its mutex to go, then uses `taskkill`.
2. `AppMutex`, checked after `InitializeSetup`.  Setup asks the person to close the program and looks again, in a silent installation too; with `/SUPPRESSMSGBOXES` a silent installation ends with exit code 1 and changes nothing.
3. `CloseApplications`, at Preparing to Install.

The uninstaller has the first two: `InitializeUninstall`, then `AppMutex`.

**`AppMutex` in setup** (decided 31 December 2026) is `SetupStart.NoCopyRuns`.  The directive can name several mutexes with commas between them.  While one of them is there, setup shows the language's `SetupAppRunningError` with OK and Cancel: OK looks again, and Cancel ends setup with exit code 1, in the wizard too.  A silent installation shows the same box, and with `/SUPPRESSMSGBOXES` ends at once with exit code 1.  Nothing has been changed by then.  All of that is what an installer Inno Setup 6.5.4 made does (checked 31 December 2026).  A mutex that is there and can't be opened counts as there.  The check comes after `InitializeSetup`, so a script that closes its program there has closed it by then.

**`AppMutex` in the uninstaller** (decided 1 January 2027).  The installation saves the mutexes' names in its record (section 5.3), and the uninstaller looks for them after its question and before anything is removed.  While one is there it shows the language's `UninstallAppRunningError` with OK and Cancel, under the uninstaller's title: OK looks again, and Cancel ends the uninstaller with exit code 1 and nothing removed.  `/SILENT` and `/VERYSILENT` show the same box, and with `/SUPPRESSMSGBOXES` the uninstaller ends at once with exit code 1.  All of that is what an uninstaller Inno Setup 6.5.4 made does (checked 1 January 2027).  An installation made before this was built has no names in its record, and its uninstaller looks for none.

**`CloseApplications`** (decided 1 January 2027) is `RunningPrograms` in `setup\Install\`, with Windows' Restart Manager behind `IProgramCloser`, which the tests replace.

- **What is done** is the script's `CloseApplications`, `yes` where the script has none, changed by the switches (section 6.1): `no` looks for nothing, and `force` closes a program that doesn't close when asked.  `/CLOSEAPPLICATIONS` closes where the script has `no`; `/FORCECLOSEAPPLICATIONS` alone does not, since nothing is closed there.  The closed programs are started again unless `/NORESTARTAPPLICATIONS` is given.  Inno Setup's `RestartApplications`, `CloseApplicationsFilter` and `CloseApplicationsFilterExcludes` directives are not read, and stop a compile by name as any other directive does (section 4.3): no script sets them.
- **The files looked at** are the files of `[Files]` that are there already, and the files `[InstallDelete]` names or matches, of the kinds Inno Setup's help gives as its default filter: `.exe`, `.dll` and `.chm`.  A first installation has none, and nothing is looked for.  With `/LOGCLOSEAPPLICATIONS` the log has a line for each.
- **The look** is made as Ready to Install is left: the Restart Manager is given the files and gives back the programs using them, by the names Windows has for them.  Where it can't be asked, or finds a program only a restart of Windows would free, nothing is closed and the installation goes on as without it.
- **The wizard** stops at Preparing to Install when a program is found (section 5.1).  A silent installation asks nothing and closes them.
- **Closing** is the first thing the installation does, after `CurStepChanged(ssInstall)`, with the status `StatusClosingApplications`.  The Restart Manager asks each program to close as Windows does when it shuts down, and forced it ends one that refuses or doesn't answer, which took about half a minute in the check.  Where not every program closed, the language's `ErrorCloseApplications` is asked with Abort, Retry and Ignore: Retry closes again, Ignore goes on with them running, and Abort ends setup with exit code 5 and nothing changed.  A silent installation with `/SUPPRESSMSGBOXES` takes Abort.
- **Starting again** comes after the `[Run]` entries without `postinstall` and before `CurStepChanged(ssPostInstall)`, with the status `StatusRestartingApplications`, and after an installation that is cancelled or fails and is undone.  Windows starts only the programs that asked it to, with `RegisterApplicationRestart`; a program that didn't stays closed, and a script starts its own from `[Run]`.
- **The script's code** is told of Preparing to Install whether or not the wizard stops there, then of Installing.

What each switch does, the order, the question and its answers and the exit codes are what installers Inno Setup 6.5.4 made do, checked with a program written for the check that holds its own file, asks Windows to start it again, or refuses to close (1 January 2027).  Two things differ.  Where nothing is looked for, with `CloseApplications=no` or `/NOCLOSEAPPLICATIONS`, that installer doesn't tell the script's code of Preparing to Install, and this one does.  And with a program left running, that installer can't replace the program's own file: it asks about it, and with no message boxes ends with exit code 5.  This one replaces it and ends with exit code 0, since Windows lets a running program's file be set aside (section 5.2); the program goes on running the version it started from, and what was set aside is left in its folder beside the installation folder.

Not built: Inno Setup's `PrepareToInstall` and `RegisterExtraCloseApplicationsResources` events, which are not in the subset (section 4.6), and the `restartreplace` flag, which the reader refuses.

Where setup closed a running copy it starts the new one at the end, in a silent installation too (a `[Run]` entry with a `Check:`), and if setup stops without installing, `DeinitializeSetup` starts the old copy again.  All three are the script's own code, and were checked with a copy of DVT Reminder's script (section 6.8).  A script that closes its program in `InitializeSetup` leaves nothing for `CloseApplications` to find.

### 6.4 Exit codes

| Code | Meaning |
|---|---|
| 0 | Installed |
| 1 | Setup could not start: no installer data, installer data that is damaged (section 7.2), a log that can't be made (section 6.5), Cancel in the question of who to install for, or administrator rights that an installation for all users can't get (section 5.4), a folder or a Start menu folder's name that can't be used in a silent installation, `InitializeSetup` returned False, or `AppMutex` found a running copy that was not closed |
| 2 | Cancelled in the language dialog, or in the wizard before installing began; No to the disk-space question in a silent installation; No to Windows' question about administrator rights (section 5.4) |
| 3 | A fatal error while preparing to move to the next phase: the script's code failed at `CurStepChanged(ssInstall)`, before anything was installed |
| 4 | A fatal error while installing |
| 5 | Cancelled while installing, or Abort chosen at an Abort/Retry question: a file that can't be written, or programs that could not be closed |
| 7 | Preparing to Install found the installation can't go ahead |
| 8 | As 7, and Windows must be restarted first |

These are Inno Setup's, from its help (Setup Exit Codes, read 30 December 2026).  Its code 6, ended by the debugger, has no use here.  The wizard and a silent installation give 0, 1, 2, 3, 4 and 5 (`SetupExit` in `setup\Wizard\`); 7 and 8 come with the parts that can end that way.  Any code but 0 means setup did not finish, and a caller should treat a code it doesn't know that way.  Inno Setup's help gives no reasons for code 1 beyond "could not start".  The ones here that an installer Inno Setup 6.5.4 made could be put through were checked against it (31 December 2026): a folder with a name Windows can't use, a log that can't be made, and a running copy, each with exit code 1 and nothing installed.  "A bad switch value" was in this list and is not a reason: a value that can't be used is passed over (section 6.1).  `InitializeSetup` giving False and code that fails in it were checked against it as well, each with exit code 1, and so was code that fails at `CurStepChanged(ssInstall)`, with exit code 3.  One case differs: a folder that can't be used, given with `/DIR` over an earlier installation, where that installer gives 3 and this one 1 (section 6.2).  Cancel in the question of who to install for was checked too, with exit code 1 (1 January 2027).  The code after No to Windows' question about administrator rights was not checked (section 5.4).  Where a second setup installs, the first ends with the second's code, so a caller gets the same codes either way.

DVT Reminder's IT deployment guide gives 3 as "Fatal error during install" and 4 as "Install not possible (e.g. architecture mismatch)".  That doesn't match Inno Setup's help: a fatal error while installing is 4, and an installation that can't go ahead is 1 or 7.  The guide is DVT Reminder's to correct.

### 6.5 The log

`/LOG` writes what a person diagnosing a failed deployment needs: the switches, the account and whether it is elevated, the language, each event function called and its result, each file, shortcut and registry value written or skipped and why, each program run and its exit code, lines from `Log()` in `[Code]`, and the exit code.  A silent installation that fails without `/LOG` still records the failure in a log in the temporary folder.

**What exists** (decided 31 December 2026).  `SetupLog` in `setup\Install\`, which setup and the uninstaller both write through.

- **The file.**  `/LOG` makes a new file in the temporary folder, named as Inno Setup names its own: `Setup Log 2026-12-31 #001.txt`, with the day and the first number that no file has, so no log is replaced.  An uninstaller's is `Uninstall Log` and the same.  `/LOG="file"` writes that file, over one that is there.  It is UTF-8, one thing a line with the time before it, written as it happens, so a run that is stopped leaves what it had done.
- **A log that can't be made** ends setup with exit code 1 before anything else, and an uninstaller with exit code 1 and nothing removed, as from an installer Inno Setup made.  The message box, shown unless suppressed, has the file and Windows' own words for why.  Inno Setup's has a text of its own before them, which its message files don't hold.
- **The lines are English**, whatever setup's language, as Inno Setup's are.  They are in the library's code and are not interface texts.
- **Setup's log** has the program, its switches, the account and whether it is elevated, Windows' version, who the installation is for and why (`Install mode:`), the language, what a silent installation decided and each fixed answer, the folder, the Start menu folder and the tasks, each `[InstallDelete]` entry, each file written, replaced or left, each shortcut and registry entry made or left out and why, the uninstaller, the record and the uninstall entry, each `[Run]` program with its exit code, or why it was left out, and last the exit code.  A failure has its error on one line, and what was undone.  A password on the command line is written as `***`.  An installation for all users by someone without administrator rights is two setups and one log (section 5.4): the first setup's lines, then the second's from its own four first lines on, with one exit code.
- **An uninstaller's log** has each file, folder and registry entry removed or left, and the exit code.
- **Without `/LOG`** a silent installation keeps its lines in memory, and writes them to a file named as above only when it ends with an exit code other than 0.  A wizard without `/LOG` keeps none.
- **No data, or damaged data** (decided 1 January 2027).  A program with no installer data, or with data that is damaged (section 5), writes its log like any other that can't start: the first lines, a line for which of the two it is, and exit code 1.  So a silent installation from a download that was cut short leaves a log in the temporary folder, and the only exit code 1 with no log is a log that can't be made.  `/CHECK` and `/HELP` are acted on first and write none.  An installer Inno Setup 6.5.4 made, cut short or with a byte changed, writes no log and shows "The setup files are corrupted" in a message box that waits, with `/VERYSILENT /SUPPRESSMSGBOXES` too (checked 1 January 2027); this one shows nothing there, by choice.
- **The script's code** (section 4.6) has a line for each event as it is called, with its page or step (`[Code] CurStepChanged(ssInstall)`); a line for what a function gave (`[Code] InitializeSetup gave True`, `[Code] Check AppWasRunning gave False`); what `Log()` was given (`[Code] Log: ...`); each `MsgBox` with its text, and the button it was answered with; each program `Exec` ran, with its exit code, or started without waiting; and a failure, with the file and line of the code.  A text of several lines is written on one.  The uninstaller's log has the same for its events.

### 6.6 Deployment

A per-user installer (`PrivilegesRequired=lowest`) installs for the account that runs it, also when run elevated or as SYSTEM, where it lands in that account's profile.  Deployment tools must run it as the user (Intune: install behaviour User).  The engine does not try to find "the real user".  The log's first four lines are the program, the command line, the account with whether it is elevated, and Windows' version (`SetupStart.Begin`), so a wrong context shows at once.  The folder is not known at the start: it is written as installing begins (`Installing into`), and a run that ends before then has no line for it.

An installer for all users (`PrivilegesRequired=admin`, or no directive) needs administrator rights.  A deployment tool that runs it as SYSTEM or elevated has them, and setup installs with no second setup and no question from Windows.  Run without them and with no person to answer Windows, it can't get them: Windows' question waits for an answer that a silent switch doesn't give.  A script that allows `dialog` is asked its own question too unless the command line has `/SUPPRESSMSGBOXES`, `/ALLUSERS` or `/CURRENTUSER`, or the application is already installed (section 5.4), so a deployment gives one of those.

### 6.7 Silent uninstallation

`unins000.exe /VERYSILENT /SUPPRESSMSGBOXES`, with `/SILENT`, `/NORESTART` and `/LOG` as for setup.  `UninstallSilent` is true in `[Code]`, which is how a script skips its questions: DVT Reminder's asks about the person's settings only when it is false, and keeps them otherwise.

| Switch | Effect |
|---|---|
| none | The question, the window, the closing message |
| `/SILENT` | No question and no closing message; the window is shown |
| `/VERYSILENT` | No question, no window and no closing message |
| `/SUPPRESSMSGBOXES` | With one of the two above, the message for a missing or damaged record is not shown either, and a running copy of the program ends the uninstaller without a question (section 6.3).  Alone it does nothing |
| `/NORESTART` | Accepted.  Nothing restarts Windows |
| `/LOG`, `/LOG="file"` | Write a log (section 6.5).  One that can't be made ends the uninstaller with exit code 1 and nothing removed |
| `/HELP`, `/?` | Lists the uninstaller's switches in a message box, in English, and ends with exit code 0.  Nothing is removed, and no copy is made.  With one of the silent switches and `/SUPPRESSMSGBOXES` nothing is shown |
| `/NOSTYLE`, `/REDIRECTIONGUARD`, `/NOREDIRECTIONGUARD` | Accepted and ignored |

The list is Inno Setup's own, from its help (Uninstaller Command Line Parameters, read 31 December 2026), apart from `/HELP` and `/?`, which its help doesn't have for the uninstaller.  An unknown switch is not an error.

`/HELP` and `/?` differ from Inno Setup by choice (decided 1 January 2027).  An uninstaller Inno Setup 6.5.4 made passes them over as it does any unknown switch: alone, each asks the uninstall question, and beside `/VERYSILENT /SUPPRESSMSGBOXES` it uninstalls and ends with exit code 0 (checked 1 January 2027).  This one lists its switches and removes nothing, so that someone who asks what it takes is answered, as setup answers (section 6.1).  The text is `EngineTexts.UninstallHelp`, and the box's title is "Setup", since the list is shown before the record is read.  No tool is known to pass the switch to an uninstaller; one that passed it beside the silent switches would get exit code 0 from both, with the installation removed by Inno Setup's and left by this one.

| Code | Meaning |
|---|---|
| 0 | Uninstalled.  A file that could not be deleted doesn't change it.  Also what `/HELP` ends with, nothing removed |
| 1 | The record is missing or damaged, the log can't be made, the script's `InitializeUninstall` gave False, the script's code failed there, at the step before the first or at `usUninstall`, `AppMutex` found a running copy that was not closed, or the installation is for all users and the uninstaller can't get administrator rights (section 5.3); nothing was removed |
| 2 | The person answered No to the question, or to Windows' question about administrator rights |

Inno Setup's help gives the uninstaller only zero and not zero (Uninstaller Exit Codes), and 1 and 2 are this engine's choice among the codes that are not zero.  An uninstaller Inno Setup 6.5.4 made gives 1 for each of the script's reasons, and 1 for a No to the question as well (checked 31 December 2026).  A caller gets the code when the installation is removed, before the closing message and before the uninstaller's own file and the folder go: the copy in the temporary folder does the work and tells the uninstaller how it ended (section 5.3).  Inno Setup's help has its uninstaller do the same.  A deployment tool that checks the folder the moment `unins000.exe` ends can still find it there for a second or so.

### 6.8 Checks for this section

Each on a clean user account, for DVT Reminder's script and vocabula's: `/VERYSILENT /SUPPRESSMSGBOXES` with no other switch; with `/DesktopIcon=1 /RunAtStartup=1`; with `/TASKS`; with `/DIR`; over an older version with the program running; with a copy that can't be closed (exit code 1, nothing changed); silent uninstall; and the same installer started by the program's own updater.

**Run so far** (31 December 2026), on a developer's own account and not a clean one.  Neither script was run as it stands: an installer made from a real script is not run on a computer that may have its application installed.  Run in their place:

- A copy of DVT Reminder's script with another `AppId`, mutex, program name and settings folder, and its desktop and start-up shortcuts moved into the installation folder, against a stand-in program that holds the mutex and waits on the exit event as the application does.  Compiled by Inno Setup 6.5.4 and by this compiler, and each installer put through the same runs, all very silent, with `/DIR` and `/GROUP`: with no copy running; over a running copy, which the code closed by its event and setup started again at the end; over a running copy with neither mutex nor event, which the code ended with `taskkill`; with `/DesktopIcon=1 /RunAtStartup=1`, and `/RunAtStartup=1` alone over that; with a running copy and a folder that can't be used, where the code started the old copy again; and silent uninstall with a copy running.  What was installed, the tasks recorded, which copies were closed and started, and the exit codes were the same from both, apart from the exit code for the folder that can't be used (section 6.4).
- A sample script that logs every event, compiled by both, for the order of the events and what a False or a failure in each does (sections 5.2 and 5.3): silently, with the wizard, cancelled on the first page, and through the uninstaller with its question.  The same from both, apart from the uninstaller's exit code for a No (section 6.7).

- A sample script written for the check, compiled by Inno Setup 6.5.4 and, with `[Run]` entries this reader takes, by this compiler, and each installer put through the same runs: `/VERYSILENT /SUPPRESSMSGBOXES` alone and with `/DIR` and `/NOICONS`; `/SILENT`; `/TASKS` and `/MERGETASKS` over an earlier installation; `/DIR` that is not a full path and with a name Windows can't use; `/LANG` with a language the installer has and one it hasn't; `/LOG` in each form and with a file that can't be made; a folder that is there already; `AppMutex` with the mutex held, silently and with the wizard, and then released; and silent uninstall with `/LOG`.  The exit codes, what was installed, the windows shown and what the uninstall entry recorded were the same from both, apart from the words of the box for a log that can't be made (section 6.5).
- A program written for the check (1 January 2027), which stays open from the installation folder and can hold a mutex, ask Windows to start it again or refuse to close, with sample scripts for it: one plain, one each with `CloseApplications=no` and `force`, and one with `AppMutex`.  Compiled by Inno Setup 6.5.4 and by this compiler, and each installer run over an installation with the program running.  Silently: the program closed, and started again only where it had asked; refusing to close, with and without message boxes; `/NOCLOSEAPPLICATIONS`, `/FORCECLOSEAPPLICATIONS`, `/NOFORCECLOSEAPPLICATIONS`, `/NORESTARTAPPLICATIONS`, and `/CLOSEAPPLICATIONS` over `CloseApplications=no`.  With the wizard: the Preparing to Install page, with its text when nothing is started again.  The uninstaller with the mutex held: very silent with and without message boxes, and with its question.  What was closed and started, the page, the boxes and the exit codes were the same from both, apart from the two differences in section 6.3.  This compiler's installer alone was also run with `/LOGCLOSEAPPLICATIONS`, and through the wizard with "Do not close the applications", with Back from the page and Install again, with a program that refuses and Retry then Ignore, and with nothing running, where the page is not shown.  It was not run with `/SILENT`, where the Installing page alone is shown while programs are closed.
- One of the projects' real scripts that has no `[Code]`, 466 files of 161 MB.  Its application is installed on the computer used, so the check ran a copy of the script with another `AppId`, into a folder of its own with `/DIR`, `/GROUP` and no task.  `/SILENT /SUPPRESSMSGBOXES /NOCANCEL` installed every file with Cancel greyed; `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` over it kept the folder, the Start menu folder and the tasks; the silent uninstall left nothing; and Cancel during a `/SILENT` installation, with Yes to the question, ended with exit code 5 and nothing left.  The installed application's uninstall entry and shortcuts were the same afterwards.

Still to run, with the rest of the list: DVT Reminder's script and vocabula's as they stand, on a clean account; a silent installation over a release Inno Setup made, with the program running; and one started by a program's own updater.

## 7. The compiler *(exists)*

### 7.1 What it does

`SetupCompiler.Compile` in `setup\Compile\` takes a script, the setup engine to build on, the names defined on the command line and, where the caller gives them, an output folder and file name in place of the script's.  It gives the installer's path, or every error it found and no installer.  It reads the script (section 4) and its languages (section 4.5), then checks the rest before writing anything:

- **Directives.**  `AppName`, `DefaultDirName`, and `AppVersion` or `AppVerName` must be there, as Inno Setup's help requires.  So must `ArchitecturesInstallIn64BitMode`, which Inno Setup doesn't require: without it the installer would install in 32-bit mode, which isn't supported (section 4.3).  An `AppId` with a constant in it needs `UsePreviousPrivileges=no` where `PrivilegesRequiredOverridesAllowed` allows `dialog` (section 5.4).
- **Output.**  `OutputDir` is relative to the script's folder and is `Output` when the script has none; `OutputBaseFilename` is `mysetup` when it has none.  Both are Inno Setup's defaults, from its help.  Inno Setup's `userdocs:` and other prefixes in `OutputDir` are not supported, and `OutputBaseFilename` must be a file name.
- **Sources.**  A `Source` is relative to the script's folder.  `*` and `?` are taken in its last part only; one in a folder's name is an error.  A file that isn't there, or a wildcard that finds nothing, is an error with the line.  With `recursesubdirs` the folders below are searched too, for a plain name as well, and a file keeps its path below the source's folder under `DestDir`.  `createallsubdirs` also records the folders that hold no file, and is an error without `recursesubdirs`.  Hidden and system files are taken like any other.  A `Source` that takes in the installer being written is an error.
- **The icon.**  `SetupIconFile` is relative to the script's folder, or in the compiler's folder after `compiler:`, and must be an `.ico` file.  Without it the installer has the engine's own icon, which is the project's (section 8.1): Explorer, the taskbar and setup's windows show it.  With it the compiler takes the engine's icon out and puts the script's in, so an installer has one or the other and a script's icon adds nothing for the engine's.  The engine's icon is about 76 KB of every installer that keeps it.
- **The engine** must be a Windows program with nothing after its image but a signature.  A signature is the engine's own and wouldn't fit an installer, so it is left out of what is made.
- **The signed uninstaller**, where the caller gives one (below), must be there and have a signature.

Inno Setup's help doesn't give what a wildcard that finds nothing does, where `recursesubdirs` puts a file, or whether hidden files are taken.  The first is an error here (decided 31 December 2026).  The second was compared with installations Inno Setup made of DVT Reminder and vocabula: the installers made here list the same 466 and 444 files, at the same paths and sizes (31 December 2026).  Neither has a hidden file, so the third is not compared.

Then it writes the installer as a file with `.tmp` after its name beside where it will be, and renames it over any installer already there, so a compile that fails or is cancelled leaves the old one as it was and no part-written file.  The file is a copy of the engine with the icon and version details set in its resources, by Windows' own resource functions, followed by the installer's data (section 7.2).  The resources are set first because that rewrites the end of the program.

| Version detail | From |
|---|---|
| File version | `VersionInfoVersion`, up to four numbers; without it `AppVersion`, where that is numbers alone; else 0.0.0.0 |
| Description | `VersionInfoDescription`; `<AppName> Setup` without it |
| Company, copyright, product name | `AppPublisher`, `AppCopyright`, `AppName` |
| Product version | `AppVersion`; the file version without it |

These are Inno Setup's defaults, from its help, but for the file version, which is 0.0.0.0 there without `VersionInfoVersion` (decided 2 January 2027).  Here `AppVersion` gives it when it is one to four numbers from 0 to 65535 with full stops between them, and the text has all four: `1.2.3` gives `1.2.3.0`.  Anything else, such as `1.2.3-beta`, `v1.2`, a fifth number or a constant, leaves 0.0.0.0, so that a beta never has the file version of the release after it.  A `VersionInfoVersion` is kept as it is written.  The product's four numbers are the file version's.  A directive whose value has a constant in it gives an empty detail, as in Inno Setup.

**Warnings** (decided 2 January 2027).  A warning is something the script leaves out that the installer is made without.  It stops nothing, and is given beside errors too, in `CompileResult.Warnings`; a script that can't be read has none.  There is one, MI724: `AppPublisher` is missing or empty, so the version details have no company name.  One with a constant in it is set, and gives no warning.  A compile that writes the uninstaller (below) gives the same, since the uninstaller has the same details.

Progress is the bytes of the files compressed so far out of all of them, and is reported from the threads doing the work.  A compile can be cancelled at any point.  The errors are MI701 to MI723 in `ScriptErrors.cs`; one about a directive that is missing has the script's name and no line.

**A signed uninstaller** (decided 2 January 2027).  `unins000.exe` is written by setup (section 5.3), so a signature on it has to be made before the installer is.  The compiler signs nothing itself.  It takes two compiles, with the signing between them:

- **Written.**  With `CompileRequest.WriteUninstaller` the compiler makes every check above, then writes the engine with the script's icon and version details and nothing after it, which is the uninstaller, to the file named.  No installer is made.  The file can't be the script, the engine, a file the script installs or the installer.
- **Used.**  With `CompileRequest.SignedUninstaller` the compiler takes the signature from the file, puts it on the uninstaller it has just made itself, and compares the two whole.  Any difference stops the compile, so what is installed is always this script's uninstaller from this engine.  Two compiles of a script give the same uninstaller, which is what makes this work, and Windows' own functions write the icon and version details, so both compiles should be on one computer.
- **Kept.**  The installer's data has the signature alone (section 7.2), not a second copy of the program.
- **Not checked** is whether Windows trusts the signature, which the tool that signs can check.

Inno Setup does this with its `SignedUninstaller` and `SignedUninstallerDir` directives.  No script in use has them, so there are two switches (section 7.3) in their place and the directives are not supported.

The script's `[Code]` is read and checked as well (section 4.6), and its errors stop a compile as the checks above do, with MI801 to MI820.  A `{cm:Name}` in a text the code gives whole to `ExpandConstant` must have a text in every language, as one elsewhere in the script must (section 4.5).

### 7.2 The setup exe

The installer's data starts where the engine's own image ends, which the engine works out from the program's headers.  A signature added to the file afterwards goes after the data and doesn't move it.

| Part | Holds |
|---|---|
| Heading, 64 bytes | The mark `MFISETUP`, the layout's version (2), the data's length, the contents list's length, and a SHA-256 |
| Blocks | The files, end to end in the order of the contents list, cut into blocks of 16 MB, each compressed on its own |
| Contents list | The script's model with its `[Code]` lines, each language with its texts, every file (its `[Files]` entry, its path under `DestDir`, its size and when it was last changed), the folders `createallsubdirs` records, each block's two lengths, and the uninstaller's signature where there is one; compressed |

The SHA-256 covers everything after the heading and then the heading's own first half, so no byte of the data can change unnoticed.  The engine checks it at every start, before it uses anything (section 5): a program with no mark after its image holds no installer; a mark with a version it doesn't know, a length that doesn't fit the file or a SHA-256 that doesn't match is damaged data.  The lists are written and read by code written for each type, with no reflection.

The uninstaller's signature is everything signing changed in the program: the checksum in its headers (4 bytes), the headers' entry for the signature (8 bytes), and what was added after its image, which is up to seven zeros and the signature.  `PeImage.Signature` reads them and `PeImage.CopyImage` puts them back.  The layout is number 2 since they were added (2 January 2027); no released installer has layout 1.

An installer doesn't record where it was made: the script's files are named relative to the script's folder, or by name alone when they are outside it.

Compression is Brotli at its highest level with its largest window (quality 11, window 24), which is part of .NET and needs no package.  The blocks are compressed in parallel, up to 16 at once, which is why the files are cut into blocks.  `Compression` and `SolidCompression` in a script choose nothing.  Measured with the published engine on a 20-core computer, 31 December 2026:

| | Files | Inno Setup 6.5.4 | Here | Compile |
|---|---|---|---|---|
| DVT Reminder 1.5.0 | 466 files, 191.8 MB | 74.75 MB | 76.36 MB (2.2 % larger) | 59 s |
| vocabula 0.1.12 | 444 files, 165.1 MB | 50.42 MB | 52.26 MB (3.7 % larger) | 62 s |

The files of a `[Files]` entry go in folder by folder, a folder's files before those of the folders in it, each by name.  That put files of a kind together and made both installers 0.9 % smaller than the order of whole paths did; ordering by extension was no better.  One stream with no blocks compresses 1 to 1.5 % smaller again and takes eight minutes; LZMA needs a package or code of our own.  Both were set aside on the compiler's issue (31 December 2026) and can be taken up again without changing a script.  A compile used up to 1.8 GB of memory.  The engine reads all of either installer's data back, files included, in under a second.  A second compile of the same files gave an installer of the same length.

A signed installer was checked by hand with a self-signed test certificate (31 December 2026): the engine finds and reads its data as before, and a byte changed after signing is refused by the engine and fails the signature.

### 7.3 The command line *(exists)*

The release tool these projects use runs `<compiler> <script>` in the script's folder, reads both of its outputs, and takes exit code 0 as success and anything else as failure, then looks for the installer the script names.  `mic.exe`, the program in `cli\`, does the same job as `ISCC.exe` for that call (decided 31 December 2026):

```
mic [switches] <script.iss>
```

| Switch | Long form | Does |
|---|---|---|
| `/D<name>[=<value>]` | `--define=<name>[=<value>]` | Defines a name before the script is read (section 4.1) |
| `/O<folder>` | `--output-dir=<folder>` | Takes the place of the script's `OutputDir` |
| `/F<name>` | `--output-filename=<name>` | Takes the place of the script's `OutputBaseFilename` |
| `/Q` | `--quiet` | Prints errors only |
| `/Qp` | `--quiet-progress` | Prints errors and progress |
| `/?` | `--help` | Prints the switches and compiles nothing |
| | `--write-uninstaller=<file>` | Writes the uninstaller to be signed, in place of an installer (section 7.1) |
| | `--signed-uninstaller=<file>` | Makes the installer with the uninstaller that was signed (section 7.1) |

- **This compiler's own** are the last two, which Inno Setup's has no switch for.  They have a long form only, since the short letters are Inno Setup's.  A file that is not a full path is taken from the folder the program was started in.  Both at once are refused, with exit code 1.
- **The forms** are those of Inno Setup's help (Command Line Compiler Execution, read 31 December 2026): a short form after `/` or `-`, in any case, with its value straight after it, and a long form after `--`, in lower case, with its value after `=`.  A switch can come after the script.  One given twice has its later value.  A name defined with no value is there and empty, and a name's case doesn't matter.
- **Refused.**  Every other switch in that help and in the preprocessor's is refused by name, with exit code 1, and never passed over: sign tools, no compression, no signing, the check of signatures, messages as JSON lines, the preprocessor's output alone, the output on or off, the compiler's version, folders and files to include, the preprocessor's options, and a script read from standard input.  So is a switch that isn't known, no script, and more than one.
- **What it prints.**  To its output: `Compiling` and the script, `Compressing: nn %` each time the compressing passes another tenth, then `Installer:` with the installer's path, its size and the time taken, or `Uninstaller:` with the same, and no `Compressing`, where that was asked for.  A warning (section 7.1) goes to the output too, just before the last line, as `file(line): Warning: message`, or `file: Warning: message` for the script as a whole; it changes no exit code.  A script with errors has its warnings printed as well, and they are not counted with the errors.  To its error output: each error as a `file(line): message` line, or `file: message` for one about a file as a whole, then how many there were.  Every error is printed, not only the first (section 7.1).  `/Q` prints nothing to the output, and `/Qp` the progress alone, so neither prints a warning, as Inno Setup's help has it for `--quiet`.  Both outputs are UTF-8.  The texts are English.  A compile's lines are the library's, in `setup\Compile\CompileOutput.cs`, so the application shows the same ones (section 8.5); each has a kind, the script, the progress, the installer, the uninstaller, a warning, an error or why there is no installer, and the last two kinds are what goes to the error output.  An error's text is the library's too.  The switches and what is wrong with a command line are in `cli\CliTexts.cs`.

| Exit code | Meaning |
|---|---|
| 0 | An installer was made, the uninstaller was written, or `/?` printed the switches |
| 1 | The command line can't be used, the setup engine is not beside the program, or the compiler itself failed |
| 2 | The script doesn't compile, the script isn't there, the signed uninstaller can't be used, or Ctrl+C stopped the compile.  No installer is left, whole or part |

These are Inno Setup's, from the same page of its help.

- **Paths.**  A script named without its folder is in the folder the program was started in.  What the script names is found from the script's own folder (section 7.1), wherever the program was started.  An output folder that is not a full path is taken from the folder the program was started in.  An output name is taken as it is, and `.exe` is added.
- **Beside the program** are the setup engine, `multifariousInstaller.Engine.exe`, which every installer is a copy of, and Inno Setup's message files (section 11).  It looks for both there and nowhere else.  `dotnet publish cli\multifariousInstaller.Cli.csproj -c Release` makes that folder in one step: it publishes the engine as well and copies it in.  The application looks for both beside itself in the same way, and publishing it does the same (section 8.5).
- **NativeAOT.**  The program is published as the engine is, so it needs no .NET where it runs; it is 3.3 MB.  Its project sets `PublishAot` only while publishing.  Set always, it puts the NativeAOT compiler's package into the build of the tests, which reference the project, and that package's warning (section 12) then fails a test run that treats warnings as errors.
- **Two parts.**  `CommandLine.Read` gives what a command line asks for, or what is wrong with it.  `CompilerRun.Run` takes the arguments, two writers and the engine's path, calls the library's `CompileOutput.Run`, writes each line it is given to the output or the error output, and gives the exit code.  `CompileOutput.Run` is the compile itself: it looks for the engine, calls `SetupCompiler.Compile`, gives each line as it comes and how the compile ended.  The tests call all three.

**Checked against `ISCC.exe` 6.5.4** (31 December 2026), with a script written for the check and both programs given the same command lines from the same folders.  The same from both: the exit codes for an installer, a script that doesn't compile, a script that isn't there, a switch that isn't known, no script and two scripts; where the installer goes with and without `/O`, with a relative `/O` and from another folder; a define with no value, and one given twice in two cases; `/F` with `.exe` in it, which gives `name.exe.exe`; a switch after the script; nothing printed to the output under `/Q`; and errors on the error output.  Where they differ:

| | `ISCC.exe` 6.5.4 | Here |
|---|---|---|
| The long forms | Not known: they are in the help of a later version | Taken |
| `/?` | The switches on the error output, exit code 1 | The switches on the output, exit code 0 |
| Errors | The first one, as `Error on line n in file: message` | Every one, as `file(line): message` |
| A banner and a line for each step and file | Printed | Not printed |

DVT Reminder's script and vocabula's were compiled by the published program as they stand, into another folder with `/O`, and the engine read each installer's data back with `/CHECK`.

## 8. The application

The script editor, compile and output, on the interface framework vocabula uses.  English only at first.

### 8.1 Look

Fluent controls, then a palette (`Ui/Themes/Light.xaml`, `Dark.xaml`, `HighContrast.xaml`), then the styles (`Ui/Theme.xaml`), put in the application's resources by `ThemeManager`.  Colours are reached only through `DynamicResource`, so a change of theme redraws open windows.  The palette is vocabula's: teal `#0E6E6E` and copper.  While Windows has a contrast theme on, the high-contrast palette is used whatever is chosen.  Type has three roles (`ThemeFonts`): interface, headings, and code for the editor and the output.  Windows are built in code, call `UiKit.Typeface`, `LanguageManager.Prepare` and `ThemeManager.ApplyTitleBar`, and use `MessageDialog`, never Windows' message box.  A question can give `MessageDialog` buttons with words of their own: Save, Don't save and Cancel for unsaved changes.

**Monitors at different scaling.**  WPF's units are those of the monitor a window is on, and its screen measures are the main monitor's, so neither tells where a window is on a computer whose monitors differ.  What is worked out here is in screen pixels, the one measure every monitor shares.  The arithmetic is `WindowPlacing` in `setup\Edit\`, with no window in it, so the unit tests cover it (section 9.1); `Ui\ScreenPlace.cs` reads the monitors from Windows and moves the windows.

- **The main window's place** is saved as it closes: its rectangle in screen pixels when it was last neither maximised nor minimised, with the scaling it was drawn at, and whether it was maximised (`WindowPlace` and `WindowMaximised` in the settings).  The window notes the rectangle as it is moved and sized, so a maximised window still has the place it goes back to.  Windows' own `GetWindowPlacement` and `SetWindowPlacement` are not used: the size comes back wrong when the window lands on a monitor with another scale.
- **It opens** on the monitor that holds most of the saved rectangle, or the nearest where that monitor has gone.  Where that monitor's scaling has changed, the window keeps its size in scaled units.  It is made no larger than the monitor's working area and moved inside it.  The window is put there once it has a handle and before it shows, in two passes: the first takes it to the monitor, where Windows gives it that monitor's scaling and a size to suit, and the second gives it its size.  A window maximised when it closed is maximised on that monitor.
- **With nothing saved**, or a saved place that can't be used, the window opens at 1280 by 820 in scaled units, in the middle of the working area of the monitor Windows puts it on, and no larger than that area.  That is worked out in pixels and given in the same two passes, since WPF gives a new window its size in the main monitor's units: left to WPF, the first window on a monitor at 100 % beside a main one at 225 % filled the working area (seen 1 January 2027).
- **A settings file from before this** kept the place in WPF's units under other names.  Those are read past, and the window opens as on a first run.
- **After that** `WindowFit` keeps the window on its monitor: when it first appears, after a move to a monitor with other scaling, and when a monitor's scaling changes, it is made no larger than the working area and moved inside it.
- **The About window and a message box** are kept to the monitor of the window they open over (section 8.3).

The script editor has eight colours of its own, `CodeSection`, `CodeName`, `CodeConstant`, `CodeComment`, `CodePreprocessor`, `CodeKeyword`, `CodeText` and `CodeNumber`, one for each kind of run the library finds in a script (section 8.5), in all three palettes.  In light and dark each is 4.5:1 or better on `Surface`, the editor's background, and a test reads the palette files to check it.  The high-contrast palette takes Windows' own: the colour for links for headings, names and Pascal's words, the one for text set back for comments, and window text for the rest.

A link's text has the palette's `Link`: the brand teal in light, a lighter tint of it in dark, and Windows' own colour for a link in high contrast.  Fluent's colour for a link follows the theme of Windows and not the palette in use, so a link is given `Link` where it is made, as the About window's is.

The program's icon is `multifariousInstaller\Resources\multifariousInstaller.ico`, the project's own artwork: a cube of blocks in a roundel with a ribbon round it, in sizes from 16 to 256 pixels.  The project file sets it as the exe's icon, which its windows and the taskbar show.  At 24 pixels and below it is the cube in the roundel alone.  Vocabula's is not used: it is vocabula's artwork.

That file is the one piece of artwork the programs have.  The About window draws the mark above the program's name from the file's own 256-pixel picture, at 72 pixels, so no colour of the mark is written in the interface; it is decoration beside the name, and a screen reader is given no picture.  The setup engine's project names the same file as its icon, which an installer keeps when its script names none (section 7.1).  The command-line compiler has no icon.

The artwork's source is in `Docs\Design\Artwork\`: `Make-Icon.ps1` holds the shapes, and draws from them `multifariousInstaller.svg`, `multifariousInstaller.png` (the 256-pixel picture) and the `.ico` with its nine sizes, leaving out the ribbon and the fine lines at the small ones.  The SVG and the PNG are kept beside it.  The `.ico` it writes there is not kept: after a change to the shapes it is copied over the one in `Resources\`, and a test checks that file's sizes (section 9.1).

### 8.2 Language

Every string is in `Resources/Strings.resx`, keyed `Component_Purpose`.  `LanguageManager` sets the interface culture at start-up; a translation is a `Strings.<culture>.resx` and a line in `LanguageManager.Languages`.

### 8.3 Zoom

One level from 50 % to 300 % (`Zoom`), for the area between the top bar and the status bar and for every other window, with Ctrl+Plus, Ctrl+Minus, Ctrl+0 and Ctrl with the wheel.  Windows' text size multiplies into it.

**A dialog at a high zoom.**  The About window and a message box grow with the level, and `Zoom.Prepare`, which each calls last, holds them to 95 % of the working area of the monitor they open on: their owner's, or the main monitor for a box with no owner.  So a window is given its owner when it is made, not after.  A message's lines are no wider than 80 % of that limit.  Once the window has its size and place, all of it is brought inside that working area.  A window held to the limit can be shorter than its content, so the content is in an area that scrolls (`UiKit.Scrolling`) with the buttons below it, where they stay in view.  While the area scrolls it is a stop for the Tab key, for the arrow keys and Page Up and Page Down to move it, and a screen reader is given the window's title as its name.  A dialog is not placed in screen pixels: on two monitors at 225 % and 100 % each opened at its monitor's scaling and inside its working area without that (1 January 2027).

### 8.4 Keyboard shortcuts

`ShortcutTable` is the one place a shortcut is defined; handlers ask `Shortcuts.Matches` or `Shortcuts.Run`, and tooltips come from `Shortcuts.Show`.  The settings keep only changes from the defaults.

| Command | Default |
|---|---|
| New, Open, Save, Save as | Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S |
| Find, Replace, Go to line | Ctrl+F, Ctrl+H, Ctrl+G |
| Find next, Find previous | F3, Shift+F3 |
| Compile | Ctrl+F9 |
| Move on to the next part of the window | F6 |
| Zoom in, out, to 100 % | Ctrl+Plus, Ctrl+Minus, Ctrl+0 |

Each works wherever the keyboard is in the main window.  Tab types in the editor (section 8.5), so F6 is how the keyboard leaves it: from the editor to the top bar, then to the bar above the editor when it is open, then to the compiler's output when that is open, then back to the editor.  Shift+Tab leaves the editor backwards.  Stop has no shortcut of its own: while a compile runs it is the button Compile was, in the top bar, and Ctrl+F9 does nothing.  The recent scripts are reached through the menu and have no shortcut.

### 8.5 The main window

A 56 px top bar (the program's name, the script's name, Open, Save, Compile and the menu), the body, and a 30 px status bar (a message screen readers read out, the caret's line and column, and the version).  The body is the script editor, with one bar above it for Find, Replace and Go to line, and the compiler's output below it once a compile has opened it.

**One script.**  A window has one script, and there are no tabs.  It opens on a script not yet saved, as New leaves it.  Opening another, from the menu, the recent list, the command line or a file dropped on the window, takes its place, after a question about unsaved changes with the buttons Save, Don't save and Cancel.  Closing the window asks the same.  Each start of the program is a window of its own.  The script's name is in the top bar and the title bar, with a mark while it has unsaved changes.  The menu's Recent list keeps the ten scripts opened or saved last, most recent first; one that has gone is taken off it with a message.

**The file** (`setup\Edit\ScriptFile.cs`).  A script is opened by the compiler's own rule (section 4): UTF-8, with or without a byte-order mark, and any other file is refused with the compiler's error.  A save keeps the byte-order mark as it was found, and the file's line ending.  A file with more than one line ending is saved with the one most of its lines have, and that is Windows' for a tie and for a new script.  The encoding and the line ending are not shown.  A save asks first when another program has written the file since it was opened or saved here.  Open and Save as are Windows' own dialogs.

**The editor** (`Ui\ScriptEditor.cs`) is WPF's own text box with the colouring drawn over it, and no package.  The caret, the selection, undo, the clipboard, input methods and what a screen reader is given are the text box's.  The box draws its text in no colour, and a layer over it draws the same characters, each run where the box gives its first character's place.  Nothing is measured apart from the box, so the two can't drift apart at any scaling or zoom.  The check for it is a picture with the box's text drawn in the colour for errors beneath the layer (`--show layer`, section 9.2): none of that colour shows at 100 %, at 150 % or at zoom 200 %.  Line numbers are drawn beside the text in the same way.  Selected text is drawn in the plain colour, since the script's colours on a selection fall to about 3:1.  Tab types two spaces and Enter keeps the line's indent.  Lines don't wrap, and a script reads left to right in every interface language.

The colouring is by the reader's rules (`setup\Edit\ScriptColours.cs`), for eight kinds of run: a section's heading; a directive's or a parameter's name; a constant; a comment; a preprocessor line and each `{#Name}`; and in `[Code]` Pascal's own words, strings, numbers and comments.  It colours what a line is, not whether it is supported, which the compiler reports.  A file another script includes has lines before any heading, and each of those is coloured by its own form.  The whole script is read again at each change: the longest of the projects' scripts has under 300 lines.

**The bar** (`Ui\FindBar.cs`).  Find selects the first match as the text is typed, with the keyboard left in the bar, and has match case, whole word, next, previous and the count of matches.  The match is marked so that it stands out as a plain selection doesn't: a fill behind it in the palette's colour for matches (`Highlight`, its characters in `OnHighlight`), and a pointer in the same colour before its line's number.  The mark lasts for as long as the match is the selection, so it stays when Esc gives the keyboard back to the editor and goes when the caret moves or the text changes.  A test reads the palettes for the characters on the fill, 4.5:1 or better, and for the fill and the pointer on their backgrounds, 3:1 or better.  Replace adds the replacement, Replace, and Replace all, which Undo takes back in one step.  Go to line takes a line number.  What is looked for is plain text, with no patterns.  Esc closes the bar and gives the keyboard back to the editor.  The searching is the library's (`setup\Edit\ScriptSearch.cs`).

**Compile.**  Compile is in the top bar and the menu.  The compiler reads the script's file, so the script is saved first, with a question about where for one never saved, and nothing is compiled when that is cancelled.  The compile is the library's `CompileOutput.Run` (section 7.3) on another thread, so the editor stays usable, and a change made while it runs is not in the installer.  While it runs the button and the menu's item are Stop.  Stop cancels it, and the compiler leaves no installer, whole or part (section 7.1); it takes effect in well under a second, since the compiler looks every 256 KB inside a block it is compressing (`PackageWriter`).  Seven stops of a compile of 96 MB each took under a third of a second (1 January 2027).  Closing the window stops a compile too, after the question about unsaved changes, and the window closes once the compile has ended.  The status bar announces the compile starting, the installer made, whether there were warnings, how many errors there were, and a stop.  What the script names is found from the script's own folder, and the installer goes where the script puts it: the application gives the compiler no defines and no other output folder.

**The engine.**  Every installer is a copy of the setup engine, which the application looks for beside itself and nowhere else, with Inno Setup's message files, as the command-line compiler does (section 7.3).  `dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release` makes that folder in one step: it publishes the engine as well and copies it in.  A build that is not a publish has no engine beside it, and Compile then reports in the output that it is missing; `--engine <file>` on the command line names one, for development and the checks (section 9.2).

**The output** (`Ui\OutputPane.cs`) is below the editor, with a splitter between them that Tab reaches and the arrow keys move.  It opens at the first compile and can be closed, with its button or the menu's Output item, which brings it back too.  Its height is kept in the settings when the splitter has changed it, and it opens no taller than half of what the window has.  Its lines are the ones the command-line compiler prints, in the same English, as a list in the code font: the script, `Compressing: nn %` at each tenth, then the installer with its size and the time taken, or each error and how many there were.  Errors and the line for why there is no installer are in the colour for errors, and a warning in the colour for warnings; the word `Warning:` tells it apart without the colour.  A long line wraps.  Ctrl+C copies the selected lines, and Copy copies them all.  The header has a progress bar with the percentage and Stop while a compile runs, then Run the installer and Show in folder once one is made.  Run starts the installer as Windows starts a program, so one that needs an administrator can ask; Show in folder opens its folder in Explorer with the file selected.

**Going to an error.**  Enter or a double-click on an error's line goes to it, and the first error is selected when a compile ends, with the keyboard left where it was.  For an error in the script in the editor the caret goes to its line, and a pointer in the colour for errors is drawn before the line's number, until the caret leaves the line or the text changes.  An error about the script as a whole has no line and gives the keyboard to the editor.  An error in another file, one the script includes, opens that file in a window of its own at the line: a second start of the program with the file and `--line <n>`, so the script that was compiled stays where it is with its output.  An error about the setup engine or the installer as a whole names a file that is not a script, and choosing it does nothing.  A warning is gone to in the same way, and is never the line selected when a compile ends.

Against an earlier prototype of the application, which needed Inno Setup's compiler to be installed:

| The prototype has | Here |
|---|---|
| Script editor with colouring | Exists |
| Compile, with the output pane | Exists; errors go to their line.  No keys for the next and previous error yet |
| Find and replace | Exists, as part of the editor |
| Light and dark themes | In scope (section 8.1); no "classic" theme |
| Recent scripts | Exists |
| Options window | Later: theme, zoom and shortcuts need a Settings window |
| A menu bar and a toolbar | Not used: the top bar and menu of section 8.5 |
| Welcome window, Script Wizard | Not planned |
| Files, registry and message box generators | Not planned |
| Sign tools | Not planned: an installer is signed after it is built, by whatever builds it.  Nothing signs the projects' installers yet.  A signed uninstaller is made with the command-line compiler alone (section 7.1) |
| Debugger, printing, autocomplete, folding (greyed out in the prototype) | Not planned |

## 9. Build and checks

### 9.1 Build and tests

`dotnet build multifariousInstaller.sln -c Debug -v minimal --nologo`.  The engine is published with `dotnet publish engine\multifariousInstaller.Engine.csproj -c Release`.

Unit tests cover the library: every one of the 25 scripts parses and its languages load; constants; the preprocessor; message files; the compiler and an installer's data (below); installing (below); the wizard's pages, texts and checks (below); uninstalling (below); silent installation (below); the Pascal subset (below); the command-line compiler and a compile's output (below); the editor's file, colouring and search (below); and where the application's windows go among monitors (below).  They use `xunit.v3` 4.0.4, `xunit.runner.visualstudio` 4.0.2 and `Microsoft.NET.Test.Sdk` 18.13.0, the packages and versions vocabula's tests use (agreed 30 December 2026).  The project is an `Exe`, and a `global.json` at the root sets the test runner to `Microsoft.Testing.Platform`, so the tests run with `dotnet test --project tests\multifariousInstaller.Tests`.  What runs an installer (the wizard, an installation, an uninstallation) is checked on a clean account, by hand or in a virtual machine, from the lists in sections 6.8 and 10.

The sample scripts in `tests\multifariousInstaller.Tests\Scripts\` were written for the tests.  Together they have every feature of section 4, with a sample message file in `Scripts\Messages\`, and a test fails when a directive, a constant, or a type, support function, constant or event of `[Code]` is added without a sample.  The real scripts are not in the repository: one test reads every `.iss` file under the folders named in the `MFI_TESTSCRIPTS` environment variable, with semicolons between them, loads its languages and reads and checks its `[Code]`, and is skipped without it, so it never runs on GitHub.  A second test there does what the editor does with each of them: its file read and written back has the same bytes, and it is coloured whole.

**The editor's tests** (section 8.5) are of the library's half, `setup\Edit\`: the runs of each kind of line, with the preprocessor's replacements inside constants, quoted values, comments over lines and a file with no heading; every sample script coloured whole, each line's runs inside the line, in order and none over another, and every line outside `[Code]` with a run; a file read and written back with the same bytes, for each byte-order mark and line ending, with and without a last line ending; a file with more than one line ending; a file that isn't UTF-8; find and replace in each direction and with each option.  One set reads the application's palette files, which the build copies beside the tests: a colour for every kind of run in all three, and each at 4.5:1 or better on the editor's background in light and dark.  One reads the project's icon (section 8.1), which the build copies beside the tests too: a square picture at each of its nine sizes from 16 to 256 pixels, each a PNG of that size with 32 bits a pixel.  The editor itself is the application's, and is checked by its pictures and the accessibility report (section 9.2) and by hand.

**The window placing's tests** (section 8.1) are of `WindowPlacing`, with monitors given as plain values, a main one at 225 %, one at 100 % above it and a laptop's screen: a saved place that comes back as it was on each monitor, whichever is listed first; a monitor whose scaling changed; a monitor that has gone, and the nearest of those left; a place over two monitors; a window larger than its monitor; a place or a scaling that is not one; a window with no saved place on each monitor, and on one smaller than it; a window moved inside a working area from each side; and the largest a dialog may be.  What needs real monitors is checked by hand: on two at different scaling, in both directions, the application closed and opened again, the About window and a message box at zoom 300 %, and setup's language dialog dragged from one to the other.

The bundled message files (section 11) are copied beside the tests by the build.  The tests read every one of them, and compare each file's SHA-256 with `BundledFiles.sha256` in the tests project.

**The compiler's tests** compile the sample script `Scripts\Compile.iss`, and scripts they write, in a folder of their own in the temporary folder, and delete it afterwards.  They add what a repository can't hold: an icon drawn in code, a hidden file and folders with nothing in them.  The tests' own program stands in for the setup engine, since any Windows program can be the front of an installer.  They check every file read back byte for byte, the model and languages of every sample script written and read back, the version details and icon in the installer's resources, the file version from each form of `AppVersion`, the warning for a script with no publisher, data cut short or with a byte changed (refused wherever the cut or the byte is), bytes added after the data as signing adds them, a file longer than two blocks, progress, cancelling, and each error.

**The signed uninstaller's tests** (sections 5.3 and 7.1) sign with a stand-in, `TestSignature`, which changes what signing changes and needs no certificate, so there is none in the repository.  They check a signature read and put back, with and without zeros before it, and each thing that isn't one; the uninstaller written, the same as the one an installer without a signature installs, with every check of a compile made, no installer left, and none of the files it is made from written over; the signed one installed byte for byte, with its copy, over an unsigned one and the other way, and from an installer that is signed too; what it adds to an installer; each uninstaller that is refused: not there, not signed, with a byte changed, another program's, another version's and another engine's; and a signed engine, which gives the installer the unsigned one gives.  That Windows finds the signatures good is checked by hand.

Thirteen tests run the published engine, named in the `MFI_ENGINE` environment variable.  One compiles the sample with it and runs the result with `/CHECK` (section 9.2), whole, cut short, with a byte changed and with bytes added after it.  One runs the sample's installer cut short and with a byte changed, and the engine alone, very silently (section 6.5): with `/LOG="file"`, for the log's first lines, the line for why setup can't start and the exit code; without `/LOG`, for the log left in the temporary folder; with a log that can't be made; and with `/CHECK` and `/HELP`, which write none.  One reads the icon in the engine's resources, and in two installers made with it: from a script that names no icon, which keeps the engine's nine pictures and has no other, and from the sample, which has its own two and none of the engine's.  One compiles the sample `Scripts\Wizard.iss` with it and runs the result with `/CHECKPAGES` in English at 100 % and 150 %, Dutch, and Arabic at 100 % and 150 %: it checks that there is a picture of the language dialog, of every page, Preparing to Install among them, and of a `/SILENT` installation's window, as wide as the wizard at that scale, that no control Tab stops at is without a name, and, in English, the texts of the list.  Two more run `/CHECKPAGES` for an installation for all users (section 5.4), which asks Windows for nothing: one on the sample `Scripts\InstallMode.iss`, in the same languages and scales, for the question of who to install for, its picture after the language dialog's and its three buttons in order, the recommended one first; one on the sample `Scripts\AllUsers.iss`, for pages with everyone's Program Files and no question.  No test installs from a script for all users with the published engine, since Windows' question takes a person.  One makes an installation in its own folder, with registry values under the tests' own key, a record that lists them and the engine as `unins000.exe`, and runs that with `/VERYSILENT /SUPPRESSMSGBOXES`, with its temporary folder the test's too: exit code 1 and nothing removed with a byte of the record changed, then exit code 0 with what the record lists gone when the code comes back, the folder gone soon after, the copy left in the temporary folder, and that copy cleared by the next uninstaller.  One runs such an uninstaller with `/CHECKPAGES` in English and Arabic at 100 % and 150 %.  One runs it with `/HELP` and `/?` and nothing shown: nothing is removed and no copy is made.  One installs silently, and was the first test to make a real installation: a script of its own, with no shortcuts and no programs to run, compiled with the engine and installed into the test's folder with `/DIR`, its registry values under the tests' own key and its temporary folder the test's.  Its uninstall entry is in the registry of whoever runs it, under an id made for that run; the installation's own silent uninstall removes it, and the test removes it again whatever happened.  It checks `/HELP` with nothing shown; exit code 1 and nothing installed while the script's mutex is held, for a log that can't be made and for a folder Windows can't use, with a log left in the temporary folder for the last; an installation by `/DIR`, `/NOICONS`, `/TASKS`, `/LANG` and `/LOG` with what the log holds; a `/SILENT /NOCANCEL` run over it with no choice given, which keeps the folder, the language and the tasks and numbers its log after the one there; and the uninstaller's `/LOG`.  One installs a signed uninstaller from a signed installer, with stand-in signatures, and makes a real installation in the same way: the file installed and the copy it leaves in the temporary folder are both the one that was signed, and it uninstalls.  One runs a script's code, and makes a real installation in the same way: the sample `Scripts\Code.iss`, given an id, a registry key and a mutex made for that run, installed very silently and uninstalled, with the events read from the two logs.  It checks `InitializeSetup` giving False; the mutex held, which the code finds through its import before setup does; every event of an installation in order, with a command the code runs and the tasks it ticks; an earlier installation found in the registry; the uninstaller stopped by `InitializeUninstall` while the mutex is held; and the uninstaller's events, with what a person wrote left.  One closes a running program and starts it again (section 6.3), through Windows' Restart Manager with nothing standing in for it, and makes a real installation in the same way.  The program is the engine itself: a copy of it is one of the files a script of the test's own installs, and the test starts it from the installation folder with `/CHECKRUNNING` (section 9.2), so the only program closed is the test's own.  It checks that a first installation looks for no program; that an installation over it finds the program, closes it before its file is replaced and starts it again, from the log and from what the program wrote; that with `/NORESTARTAPPLICATIONS` the program is closed and none is started; and that the uninstaller then takes the whole folder away.  With `MFI_PAGES` naming a folder, the pictures, the lists and the installer are kept there to look at.  All twelve are skipped without `MFI_ENGINE`, so they don't run on GitHub, where the check doesn't publish the engine.

**The command-line compiler's tests** (section 7.3) read command lines: each switch in each form and case, a define with and without a value, a switch given twice or after the script, each switch that is refused, each that isn't known or lacks what it needs, no script and two.  A second set runs `CompilerRun` with the tests' own program as the engine: what is printed and to which output, with `/Q` and `/Qp`; what a define, an output folder and an output name change; every error of a script with its file and line; a warning, and that neither `/Q` nor `/Qp` prints it; a script that isn't there; each exit code; the engine missing; and a compile that is cancelled.  One more test runs the published program, named in the `MFI_COMPILER` environment variable and skipped without it: from another folder it compiles the sample, has the engine read the installer back with `/CHECK`, and checks a relative script and output folder, the two runs for a signed uninstaller, an error's line and the exit codes 0, 1 and 2.

**The tests of a compile's output** (sections 7.3 and 8.5) run the library's `CompileOutput.Run`, which the command-line compiler and the application both call, with the tests' own program as the engine: the lines of a compile that works, with a tenth at most once and in order and every report of progress passed on; each error of a script with its line, in the script, in a file it includes and for the script as a whole, with the error itself on its line of the output, which is how the application goes to it; one error counted as one; a warning before the installer, and beside errors without being counted; a compile stopped while it compresses; the engine missing; and a compiler that fails.  The application's half, the button, the pane and going to an error, is checked by its pictures and the accessibility report (section 9.2) and by hand.

**The wizard's tests** take the library's half of the wizard (section 5.1) with plain values: the pages a script calls for with and without an earlier installation, the language from `/LANG`, an earlier installation and Windows' language, the texts, the choices and the Ready page's list, each thing wrong with a folder or a Start menu folder's name, the two questions, the exit codes and the command line.  One compiles `Scripts\Wizard.iss`, installs what the choices ask for into the test's own places, and checks what a second run starts from.

**The install mode's tests** (section 5.4) take `InstallMode` with a script's directives, a command line and an earlier installation given as plain values: each script's own way, each switch allowed and not, both switches, an earlier installation under either root and under both, `UsePreviousPrivileges=no`, the question and the recommended choice in its place, the log's line for each, and that the registry is looked in only where it settles the way.  They compile the samples `Scripts\AllUsers.iss` and `Scripts\InstallMode.iss`, and check the compile error for a constant in `AppId`.  The log's hand-over is tested with a file and with kept lines: one file with both setups' lines, nothing written by the first afterwards, and a log taken back.  The two setups' talk is tested over a real pipe in one process: the language and the log told, each program asked for and its answer, the first setup stopping when the pipe closes, no program started once the first has gone, and what is not a first setup's word refused.  The code's tests check that `ExecAsOriginalUser` goes to the first setup where there is one and that `ParamStr` leaves out `/ELEVATEDBY`.  Nothing in the tests asks Windows for administrator rights: that, the second setup and the uninstaller's request are checked by hand.  The window itself is the engine's, and is checked by the pictures and lists above and by hand.

**The silent installation's tests** (section 6) read each switch, in any case, with the values that can't be used and the switches that do nothing; give the folder, the Start menu folder and the tasks from a command line, with `expand:`, a path that is not a full one, and an earlier installation; and run `SilentSetup` on the sample `Scripts\Install.iss` in the test's own places, with what it would show and ask taken by the test: the defaults, the switches and what the next run keeps, a folder and a Start menu folder's name that can't be used, a folder that is there, too little room with each answer, a file that can't be written with and without message boxes, a failure, a program that can't be started, a script setup won't install from, and each exit code.  `AppMutex` is tested with a mutex the test holds, and with each answer.  The log's tests check its names in the temporary folder, a named file replaced, a file that can't be made, the first lines without a password, what a silent installation and an uninstallation write, and that a log is left without `/LOG` only by a silent installation that fails.

**The running programs' tests** (section 6.3) take `RunningPrograms` with a stand-in for the Restart Manager, so no program is really closed: what the script and each switch have setup do, and which of two switches is followed; the files looked at, over an earlier version and on a first installation; the look, with what it logs; an installation that closes before anything is written and starts again after `[Run]`, forced and not, with each answer where a program doesn't close; a silent installation with each switch and each value of `CloseApplications`, and one stopped by a program that doesn't close, with and without message boxes; the record's mutexes, and the uninstaller's question with each answer.  One test asks the real Restart Manager about a file nothing uses.  That a real program is found, closed and started again is a test of the published engine's, above, with the engine as the program.  What that test doesn't reach is checked by hand, with a program written for the check (section 6.8): the wizard's page with a program running, a program that refuses to close, and closing by force.

**The installation's tests** install the sample script `Scripts\Install.iss`, and scripts they write, with the real code and nothing of the computer's touched: every constant's folder is a folder under the test's own in the temporary folder, and `HKCU` and `HKLM` are keys under `HKCU\Software\multifariousInstaller.Tests`, removed when the test ends.  The files are real files, the shortcuts real shortcuts read back with the shell link object, and the registry the real registry.  No `[Run]` program is started: the test takes the request to start one.  They check the files byte for byte with their dates, the shortcuts and registry entries with and without their tasks, the uninstall entry's values, the uninstaller and the record, what a second installation finds of the first, `[InstallDelete]`, the version rules with programs given version details for the test, a file in use and a read-only file with each answer, that a cancelled or failed installation leaves everything as it was (alone, and over an earlier installation), each refusal, a silent installation's `[Run]`, an installation for all users, Windows' own folders, and an installation over a folder and an uninstall entry made to look like Inno Setup's (section 10), done and undone.

**The uninstaller's tests** install the same sample into the test's own places and remove it with the real code: nothing of the installation left, files, folders, shortcuts and registry; an upgrade removed with what its earlier version made; the registry flags and their order; each type of `[UninstallDelete]`, with a wildcard; a file in use and a read-only file left and reported; what a person added left with its folder; a link to a folder elsewhere removed as a link, with what it points at untouched; an entry that names another folder left; a record of another layout, cut short or changed read as no record; the texts in the installation's language; the copy in the temporary folder made and cleared; progress; and the switches.

**The temporary folders' tests** (section 5.4) check the permissions of a folder made as a program with administrator rights makes one, that a folder already there is refused, that one the account owns is not cleared, and the ordinary folder of a program without the rights.  That administrators own the folder, a copy made and cleared in Windows' own temporary folder, and `{tmp}` there take administrator rights: those two tests are skipped without them.

**The Pascal subset's tests** (section 4.6) run code written in the test against a host of the test's own: each statement, operator, type and support function with the values an installer Inno Setup made gave for it, `var` parameters, imports that call Windows' own functions, each failure while running, and each compile error with its id and line, the `Check:` rule and the constants in a text for `ExpandConstant` among them.  A second set runs the events in setup and the uninstaller with the real code in the test's own places: the sample `Scripts\Code.iss` installed silently and uninstalled, with its events read from the log and its message box answered each way; the order of the steps, the checks and the programs; what a False or a failure in each event does, with the exit code; the tasks the code ticks and asks about; what the code can and can't have before the wizard is there and in the uninstaller; the record with its code, custom messages and Start menu folder; the compiler's errors from code; and the code's own functions on real files, links, registry values and programs.

The library has `IsAotCompatible` set, which turns the trim and AOT analysers on at every build.  The engine uses the library to read its data, for the wizard, to install and to run a script's code, so publishing the engine compiles those parts with NativeAOT, and it must publish with no trim or AOT warning.  The script reader and the compiler are not in the engine: they are compiled with NativeAOT when the command-line compiler is published (section 7.3), which must give no trim or AOT warning either, and the test of the published program runs them.  For the installation code, before the engine called it, that check was made on 31 December 2026, with a program written for it and the engine's own settings: the sample compiled, installed, undone and read back, the shortcuts made, Windows' folders asked for and a program started, with no trim or AOT warning.  It found one fault the unit tests could not: Windows' words for an error were not reached, so a person would have seen .NET's name for it.

On GitHub the "Build and test" check (`.github\workflows\ci.yml`) builds `multifariousInstaller.sln` in Release with warnings as errors, then runs the unit tests with `-p:TreatWarningsAsErrors=true`.  A change that only touches documents skips both.  The release workflow publishes the engine project alone.

### 9.2 Switches for checking

The application:

| Switch | Effect |
|---|---|
| `--screenshot file.png` | Open behind other windows, draw, save the window's picture, exit.  Reads no settings and writes no log |
| `--a11y-report file.txt` | The same, writing what screen readers are given and the Tab order |
| `--size 1280x820`, `--scale 2` | The picture's window size and resolution |
| `--theme light\|dark\|system`, `--high-contrast` | The theme for this run |
| `--language code`, `--zoom 125` | The language and zoom for this run |
| `--settings file` | Read and write the preferences in that file, not the person's own |
| A script's path | Open the script in the window.  One that can't be opened fails a check's run |
| `--line 12` | Go to that line of the script named, counted from 1, with the pointer an error has (section 8.5).  It is how a window opened for an error in an included file starts |
| `--engine file` | The setup engine to compile with, for a build that has none beside it (section 8.5) |
| `--show compile` | Compile the script named, for real: the picture or the report waits for the compile to end, and shows the output |
| `--show error` | The same, and then go to the first error in the script, as Enter on it does |
| `--show find\|replace\|goto` | Open the bar above the editor for that use, with a match selected as it is while the keyboard is in the bar |
| `--show layer` | The check of the editor's colouring layer (section 8.5): the text box's own text in the colour for errors beneath the layer, and a selection.  Where the layer is in step with the box, none of that colour shows |
| `--show about` | The picture or the report is of the About window, in place of the main one, at the size the window gives itself.  `--size` is the main window's and is not used |
| `--show message` | The same for a message box: the question asked about unsaved changes, for a script with no name yet |

The engine: `/CHECK` loads Windows' controls, makes its window with a button and a progress bar without showing it, and ends with exit code 0, or 1 if any part failed.  It shows the published NativeAOT program starts and can make its interface.  Run on an installer, it also reads every file in the data through to the end, as an installation does, and ends with 1 if the data is damaged or a file doesn't read back.  It shows nothing.

`/CHECKRUNNING="file"` has the engine be a program that stays open, for the test that setup closes a running program and starts it again (sections 6.3 and 9.1): a test may close nothing of the computer's own, and the repository has no other program to run.  It is acted on before anything else, so a copy of the engine in an installation's folder is not that installation's uninstaller.  The engine makes a window and never shows it, since Windows tells a program to end through its windows, asks Windows to start it again with the same switch (`RegisterApplicationRestart`), and adds the line `started` and its process's number to the file.  When it ends it adds `closed` and the number where Windows told it to end, as the Restart Manager does, and `ended` otherwise.  It ends when the file has gone, which is how a test ends it, when its window is closed, and after two minutes whatever happens, so a test that fails leaves nothing running.  Its exit code is 0, or 1 if it could not start, write the file or ask to be started again.  It installs nothing and reads no installer's data.

An installer, for its pages:

| Switch | Effect |
|---|---|
| `/CHECKPAGES="folder"` | Make the language dialog (when the installer has more than one language), the question of who to install for (when the script allows `dialog`, section 5.4) and every page the wizard has, whatever the script would hide, as a first installation shows them.  Save a picture of each in the folder, numbered in that order, `00-language.png` to `08-finished.png`, then `09-silent.png`, the window of a `/SILENT` installation, and `pages.txt`.  The question is `installmode.png` after the language dialog, and the pictures after it are numbered one higher.  The pages are those of the script's own way of installing, and the question is shown with Windows' shield on its button for all users, whoever runs the check: nothing asks Windows for rights.  Install nothing, and end with exit code 0, or 1 if anything could not be saved |
| `/LANG=name` | The language of the pages |
| `/CHECKSCALE=150` | Draw at this scale in per cent, 100 to 500, whatever the monitor's.  The title bar stays at the monitor's own |

The windows are shown behind the others and never take the keyboard.  Preparing to Install is shown as it is when a program is found, with the application's own name in its list and nothing looked for.  Installing is shown part-way, and Finished with the script's `postinstall` entries.  `pages.txt` lists each window's controls in the order Tab takes and a screen reader reads: what each is, the name a screen reader is given, the key marked in its text, whether it is ticked or chosen, whether Tab stops at it, and what a box holds.  A control Tab stops at with no name is marked `NO NAME`, and the last line counts them.  The Select Destination Location page shows a folder in the profile of whoever ran the check, so a picture or list is looked at before it goes anywhere public.

An uninstaller takes the same three switches.  `/CHECKPAGES="folder"` saves a picture of its window part-way, `00-uninstalling.png`, and `pages.txt`, in the language of its record, and removes nothing.

The picture is Windows' own drawing of the window (`PrintWindow`), written as a PNG by the engine's own code, since the engine has no imaging library.  Windows draws a right-to-left window into the picture the other way round, so its rows are turned back.

## 10. Installations made by Inno Setup

The projects' users have installations made by Inno Setup.  An installer made here must upgrade them in place, and their existing shortcuts, uninstall entries and updaters must go on working.

- **The uninstall entry** is `Software\Microsoft\Windows\CurrentVersion\Uninstall\<AppId>_is1`, under `HKCU` or `HKLM`, with the values Windows shows (`DisplayName`, `DisplayVersion`, `DisplayIcon`, `Publisher`, `InstallLocation`, `UninstallString`, `QuietUninstallString`, `InstallDate`, `EstimatedSize`, the URLs, `NoModify`, `NoRepair`) and Inno Setup's own: `Inno Setup: App Path`, `Inno Setup: Icon Group`, `Inno Setup: User`, `Inno Setup: Selected Tasks`, `Inno Setup: Deselected Tasks`, `Inno Setup: Language`, `Inno Setup: Setup Version`.  Setup reads these for the previous folder, group, tasks and language, and writes them, so a later installer of either kind finds them.  The names and forms written are those of 20 entries Inno Setup 6.5.4 made, looked at on 31 December 2026: the tasks as names with commas between them, `InstallDate` as `yyyyMMdd`, `InstallLocation` with a backslash at its end, `EstimatedSize` in kilobytes, `MajorVersion`, `MinorVersion`, `VersionMajor` and `VersionMinor` from the first two numbers of `AppVersion`, `QuietUninstallString` as the uninstaller's path in quotes and `/SILENT`, and `DisplayName` as `UninstallDisplayName`, else `AppVerName`, else the language's "name version number" text.  `Inno Setup: Setup Version` is written as `6.5.4`, the version whose messages and documented behaviour an installer follows (section 11).  `HelpLink`, `URLUpdateInfo` and `Comments` are taken to come from `AppSupportURL`, `AppUpdatesURL` and `AppComments`: the entries looked at had them only sometimes, and the scripts behind those entries were not compared.  An installation for all users has its entry under `HKLM` and one for a person under `HKCU` (section 5.4), so setup finds an installation Inno Setup made either way.
- **The uninstaller** is `unins000.exe` in the installation folder, taking the switches of section 6.7.  IT documents and scripts name that path.
- **Switches and exit codes** are section 6.

**The takeover** (decided 31 December 2026).  Inno Setup keeps its record in `unins000.dat`, in a format that isn't documented, and its uninstaller's texts in `unins000.msg` where it has any.  An installer made here installs over an installation Inno Setup made, which it knows by `unins000.dat` in the folder with no `unins000.mfi` beside it.  It replaces `unins000.exe`, writes its own record, deletes `unins000.dat` and `unins000.msg`, and writes the same uninstall entry; a takeover that fails or is cancelled puts all of them back.  From then the installation is what installers made here have put in it.  Uninstalling removes what the record lists: the files, shortcuts and registry entries the new installer installs, its `[UninstallDelete]`, and the folders it put something in though the older installation made them.  A file the older version installed and the newer one doesn't is left, and the installation folder with it; a script that wants such a file gone names it in `[InstallDelete]` or `[UninstallDelete]`.  The other options were to record every file in the folder at the takeover as the installation's own, which would take a person's own files with it, and to read Inno Setup's record, which means working its format out.

**Checked on 31 December 2026**, with the sample `Wizard.iss` compiled here and by Inno Setup 6.5.4:

- *Ours over Inno Setup's.*  The wizard starts from the entry's folder, Start menu folder and tasks and passes the two folder pages over.  Afterwards the folder has `unins000.exe` and `unins000.mfi` and no `unins000.dat`, there is one uninstall entry, and `unins000.exe /VERYSILENT` leaves nothing: no folder, Start menu folder, shortcut, registry key or entry.  Inno Setup made no `unins000.msg` for this sample.
- *Inno Setup's over ours.*  Its installer leaves `unins000.exe` and `unins000.mfi` as they are, adds `unins001.exe` and `unins001.dat`, and changes the entry's `UninstallString` to `unins001.exe`.  Its uninstaller then removes what it installed and the entry, and leaves `unins000.exe`, `unins000.mfi` and a folder that was there before it ran.  That `unins000.exe` still works: run, it removes the rest and the folder.  So a project that goes back to an Inno Setup-made installer has two uninstallers in its folder, and Windows lists Inno Setup's.

**Checks still to make:** for each script, install the last Inno Setup-made release, run the new installer over it (wizard and silent), confirm the folder and tasks carried over, run the program's updater, and uninstall from Settings › Apps.

## 11. Third-party content

Inno Setup's message files are bundled unmodified, laid out as Inno Setup has them: `Default.isl` beside the compiler and the 28 official translations in `Languages\`, so `compiler:Default.isl` and `compiler:Languages\German.isl` in a script keep working.  Vocabula's script adds Chinese (Simplified) from its own folder.  Inno Setup's `license.txt` goes with them as `Languages\license.txt`, so it isn't taken for the program's own licence, and `ThirdPartyNotices.txt` beside the program credits Jordan Russell, Martijn Laan and the translators, who are named at the top of each file.

The files are those of Inno Setup 6.5.4, the version the projects compiled with, so the texts of their installers stay as they are (decided 30 December 2026).  They are in `setup\Bundled\`, and the library's project copies them beside whatever uses it.  Nothing may change a byte of them:

- `setup\Bundled\.gitattributes` has Git keep them as they are, with no line ending changed, and `setup\Bundled\.editorconfig` stops the repository's editor settings reaching them.
- `tests\multifariousInstaller.Tests\BundledFiles.sha256` has each file's SHA-256 from when it was brought in, and a test compares them (section 9.1).  Bringing in a newer version means replacing the files, that list and the version in `ThirdPartyNotices.txt` together.
- The copies were compared with an installation of 6.5.4, not with a download from jrsoftware.org.

The engine has no need of these files beside it, because an installer carries its languages' texts in its data (section 7.2), so the engine's project leaves them out of its build output and of what it is published with.

Inno Setup's licence (the `license.txt` installed with 6.5, and the copy on jrsoftware.org read on 30 December 2026) permits use "for any purpose, including commercial applications", alteration and redistribution, provided the notices are kept, the origin is not misrepresented and modified versions are marked.  The request on jrsoftware.org that commercial users buy a licence is about using Inno Setup's own compiler and IDE, and is not a term of `license.txt`.  Not read: the terms of unofficial translations, which are not bundled.

multifariousInstaller itself is under the MIT licence (`LICENSE`), which allows commercial use.  The bundled message files stay under Inno Setup's licence.

## 12. Risks

- **Antivirus and SmartScreen.**  Inno Setup's setup stub is widely known; this engine is new, so its installers start with no reputation.  Signing the installers is the mitigation, and the first public release made with it should be watched.
- **Behaviour not written down.**  Inno Setup's documentation doesn't cover every default.  Where a script depends on one, the check is the behaviour of an installer Inno Setup made, on a clean account, recorded in the issue.
- **The .NET SDK on the build machine.**  SDK 10.0.100 publishes the engine with runtime 10.0.0, which has a known fault in its Brotli decoder (GHSA-p3jp-9v83-76w9, fixed in 10.0.14).  The engine carries that decoder (section 7.2), so installers for release must be built with an updated SDK.  Until then the build shows warning NU1903 for the engine, and publishing the command-line compiler shows it for that program too (section 7.3).
