# multifariousInstaller - project instructions

multifariousInstaller builds Windows installers from Inno Setup scripts (`.iss`) without Inno Setup.  It is for multifarious's own projects: it reads their existing scripts and supports what they use.  It has an application (script editor, compile, output), a command-line compiler for build and release tools, and a setup engine that is the program inside every installer.

Read `Docs/Design/TDD_multifariousInstaller.md` before changing anything structural.  The research is in `Docs/Research/` (local only).  A `CLAUDE.local.md` beside this file, where there is one, adds instructions for this computer.

## Constraints

- Written from Inno Setup's public documentation and the behaviour of its installers.  Never read, copy or decompile Inno Setup's source or binaries.  The only Inno Setup content in the product is its message files, unmodified (TDD 11).
- Nothing may need Inno Setup installed, at build time or run time.
- The setup engine and anything it references must compile with NativeAOT: no WPF, no reflection, no code made at run time, Windows functions through `LibraryImport`.
- An installer made here upgrades an Inno Setup-made installation in place: the same uninstall key, `unins000.exe`, switches and exit codes (TDD 6 and 10).
- A script feature that isn't supported stops the compile with the line and the feature.  Never pass one over.

## Repository layout

```
multifariousInstaller.sln
multifariousInstaller\            the application: WPF, net10.0-windows
  App.xaml(.cs)                   start-up order and the command line (CommandLine)
  MainWindow.xaml(.cs)            top bar, body, status bar; the script, its commands and the menu; Compile, Stop and going to an error; zoom; window placement
  multifariousInstaller.iss       the script of this program's own installer (TDD 13)
  Core\Log.cs                     the log, %LocalAppData%\multifariousInstaller\Logs
  Core\SelfCheck.cs               --check: the published program checks itself, mic.exe and the engine (TDD 9.2)
  Resources\Strings.resx          every interface string
  Resources\multifariousInstaller.ico   the program's icon, the About window's mark and the setup engine's icon (TDD 8.1)
  Ui\ThemeManager.cs, ThemeFonts.cs, Theme.xaml, Themes\   palettes, styles, type
  Ui\UiKit.cs, MessageDialog.cs, AboutWindow.cs            building blocks and windows
  Ui\ScriptEditor.cs              the script editor: WPF's text box with the colouring drawn over it, and line numbers (TDD 8.5)
  Ui\FindBar.cs                   the bar above the editor: Find, Replace and Go to line
  Ui\OutputPane.cs                the compiler's output below the editor: its lines, progress, Stop, Run and Show in folder (TDD 8.5)
  Ui\LanguageManager.cs, Zoom.cs, WindowFit.cs, Shortcuts.cs, ShortcutTable.cs, AppSettings.cs
  Ui\ScreenPlace.cs               the monitors as Windows has them, and a window moved among them, in screen pixels (TDD 8.1)
  Ui\ScreenshotRunner.cs, AccessibilityReport.cs           the checks' pictures and report
engine\                           the setup engine: NativeAOT, no packages; uses the setup library
  Program.cs                      start; its installer's data found and checked; the log; who the installation is for; the language; the wizard or a silent installation
  UninstallProgram.cs             the engine as an uninstaller: the copy in the temporary folder, the script's code, the question (TDD 5.3)
  Elevation.cs                    setup and the uninstaller started again with administrator rights; the pipe between the two setups (TDD 5.4)
  EngineTexts.cs                  the engine's own texts, in English (TDD 5)
  SelfCheck.cs, Win32.cs          the self-check (/CHECK); Windows functions
  RunningCheck.cs                 the engine as a program that stays open, for the test of closing and starting again (/CHECKRUNNING, TDD 9.2)
  Ui\WizardWindow.cs              the wizard: header, a page's controls, buttons; the look for running programs; the installation's thread (TDD 5.1)
  Ui\LanguageDialog.cs            the language dialog
  Ui\InstallModeDialog.cs         the question of who to install for (TDD 5.4)
  Ui\SilentUi.cs                  what a silent installation shows: message boxes, the wizard's Installing page alone (TDD 6.2)
  Ui\UninstallWindow.cs           the uninstaller's window: header, status, progress bar
  Ui\CodeBoxes.cs                 the message boxes a script's code asks for, and the one for code that fails
  Ui\Windows.cs, Look.cs          window classes, message loop, controls; fonts, colours and sizes at one scale
  Ui\ScrollPanel.cs, FolderPicker.cs   the tasks' scrolling panel; Windows' folder picker
  Ui\PagePictures.cs, Picture.cs  /CHECKPAGES: each page's picture and pages.txt; a window as a PNG (TDD 9.2)
setup\                            the setup library: no UI, no packages, NativeAOT-safe (IsAotCompatible)
  Script\ScriptReader.cs          reads a script into a ScriptModel, or gives every error (TDD 4)
  Script\Preprocessor.cs, ParameterLine.cs, SetupDirectives.cs, Constants.cs, Condition.cs
  Script\ScriptModel.cs, Origin.cs, ScriptError.cs, ScriptText.cs
  Script\ScriptErrors.cs          every script error's and warning's id and text
  Code\ScriptCode.cs              reads a script's [Code] into a program, or gives every error (TDD 4.6)
  Code\CodeLexer.cs, CodeParser.cs, CodeTree.cs, CodeChecker.cs   the code's words, its tree and its checks
  Code\CodeSupport.cs, CodeOperators.cs   the types, support functions, constants and events; the operators
  Code\CodeRunner.cs, ICodeHost.cs, CodeFailure.cs   the interpreter, what it asks of setup, code that fails while it runs
  Messages\SetupLanguages.cs      gives a script's languages their texts, or every error (TDD 4.5)
  Messages\MessageFile.cs, Language.cs, LanguageOptions.cs
  Edit\ScriptColours.cs           the runs the editor colours in each line of a script, by the reader's rules (TDD 8.5)
  Edit\ScriptFile.cs              a script's file as the editor holds it: its byte-order mark and line ending kept
  Edit\ScriptSearch.cs            find and replace in the editor's text
  Edit\WindowPlacing.cs           where the application's windows go among monitors at different scaling (TDD 8.1)
  Compile\SetupCompiler.cs        makes an installer from a script, or gives every error (TDD 7.1)
  Compile\CompileOutput.cs        a compile with its output: the lines mic.exe prints and the application shows (TDD 7.3)
  Compile\SourceFiles.cs          the files a [Files] entry names
  Compile\ExeResources.cs, IconFile.cs, VersionResource.cs, Native.cs   the installer's icon and version details
  Package\InstallerPackage.cs     finds, checks and reads the data in an installer (TDD 7.2)
  Package\PackageWriter.cs, PackageFormat.cs, ContentsList.cs, PackagedFile.cs
  Package\PeImage.cs              where a program's image ends; its signature read, and put on the uninstaller (TDD 5.3 and 7.2)
  Install\Installer.cs            installs from an installer's data, or puts everything back (TDD 5.2)
  Install\InstallRequest.cs, InstallPlaces.cs, SetupConstants.cs, InstallDefaults.cs
  Install\Undo.cs, ShellLink.cs, FileVersion.cs, Native.cs   the journal, shortcuts, file versions, Windows functions
  Install\UninstallEntry.cs, UninstallRecord.cs               the uninstall entry (TDD 10) and unins000.mfi (TDD 5.3)
  Install\Uninstaller.cs          removes an installation from its record; the copy in the temporary folder (TDD 5.3)
  Install\TemporaryFolders.cs     where the uninstaller's copy and {tmp} go, and who can write to them (TDD 5.4)
  Install\SetupLog.cs             the log setup and the uninstaller write (TDD 6.5)
  Install\SetupCode.cs            a script's code in setup and the uninstaller: what it is given, its events, its log lines (TDD 5.2)
  Install\RunningPrograms.cs      the running programs an installation closes and starts again: what is asked for, the files looked at, Windows' Restart Manager (TDD 6.3)
  Wizard\WizardPages.cs, WizardChoices.cs, WizardTexts.cs     the pages a script calls for, what is chosen, the texts (TDD 5.1)
  Wizard\DestinationFolder.cs     the checks of a folder and of a Start menu folder's name
  Wizard\SetupLanguage.cs, SetupCommandLine.cs, SetupStart.cs   setup's language, its switches (TDD 6.1), AppMutex and exit codes
  Wizard\InstallMode.cs           who an installation is for: the script's way, the switches, an earlier installation, the question (TDD 5.4)
  Wizard\ElevatedSetup.cs         what the two setups of an installation for all users tell each other over their pipe (TDD 5.4)
  Wizard\SilentSetup.cs           a silent installation: its checks, fixed answers and exit codes (TDD 6.2)
  Bundled\                        Inno Setup's Default.isl, translations and licence, unmodified (TDD 11)
cli\                              the command-line compiler, mic.exe: NativeAOT, no packages; uses the setup library (TDD 7.3)
  Program.cs                      start: UTF-8 output, Ctrl+C, the engine beside the program
  CommandLine.cs                  reads a command line: the switches acted on and the ones refused by name
  CompilerRun.cs                  one run: compiles, prints, gives the exit code
  CliTexts.cs                     the switches and what is wrong with a command line, in English; a compile's lines are the library's
tests\multifariousInstaller.Tests\   unit tests for the library and the command-line compiler; the palettes come beside them
  Scripts\                        sample scripts written for the tests, and a sample message file
  Scripts\Compile\                the files the sample script Compile.iss makes an installer from
  Scripts\Install\                the files the sample script Install.iss installs
  Scripts\Wizard\                 the files the sample script Wizard.iss installs
  Scripts\Code\                   the files the sample script Code.iss installs
  Scripts\AllUsers\               the file the sample script AllUsers.iss installs, for all users
  Scripts\InstallMode\            the file the sample script InstallMode.iss installs, which has the person asked who for
  TestInstaller.cs                a folder in the temporary folder for a test that compiles; the stand-in engine
  TestInstallation.cs             folders and a registry key of a test's own, for a test that installs
  BundledFiles.sha256             each bundled file's SHA-256
Directory.Build.props             for every project: no path of the build computer in a released program (TDD 13)
global.json                       sets the test runner to Microsoft.Testing.Platform, and the oldest SDK that will do
ThirdPartyNotices.txt             what is bundled, its version and its licence, and .NET's
Docs\Design\TDD_multifariousInstaller.md
Docs\Design\Artwork\              the icon's source: Make-Icon.ps1, with the SVG and the PNG it draws (TDD 8.1)
Docs\CHANGELOG_multifariousInstaller.md
README.md                         what it is and does, with a link to every help page
Docs\*.md                         the help pages: Getting started, The application, Compiling from the command line,
                                  What a script can use, Installing and uninstalling; and Working with Git
Docs\images\                      the readme's icon and the help pages' pictures
Releases\                         installers; untracked
```


The interface files under `Ui\` came from vocabula and are kept close to it.  A fix to one of them is worth making in both.

## Build

```
dotnet build multifariousInstaller.sln -c Debug -v minimal --nologo
```

0 errors and 0 warnings.  Warning NU1903 on the engine means an SDK with a runtime older than 10.0.14: update it, and make no installer for release with it (TDD 12).  `global.json` refuses an SDK older than 10.0.114.

The tests (TDD 9.1):

```
dotnet test --project tests\multifariousInstaller.Tests -p:TreatWarningsAsErrors=true
```

One test reads real scripts from the folders named in the `MFI_TESTSCRIPTS` environment variable, with semicolons between them, and is skipped without it.  `CLAUDE.local.md` has the value for this computer.  It reads and checks each script's `[Code]` too.  Run the tests with it set before saying a change to the reader or the Pascal subset is done, and report a skipped test as skipped.

Fourteen more tests run the published engine: four compile a sample with it and run the result, one with `/CHECK` and three with `/CHECKPAGES` (below), for the wizard's pages, the question of who to install for and a script that installs for all users, one runs a damaged installer and the engine alone for the log each writes, one reads the icon in the engine and in the installers made with it, three run it as an uninstaller, one removing an installation the test made in its own folder, one with `/CHECKPAGES` and one with `/HELP`, one installs silently and uninstalls, one does so with a signed uninstaller, one installs the sample `Code.iss` silently and uninstalls it, reading the code's events from the logs, one installs a copy of the engine, starts that copy with `/CHECKRUNNING` and installs over it, so that it is closed and started again (below), and one runs an installer and its uninstaller beside libraries that end any program loading them, so that the engine is seen to load none from its own folder (TDD 5.4).  They take the engine's path from the `MFI_ENGINE` environment variable and are skipped without it.  Publish the engine (below) and run the tests with it set before saying a change to the compiler, an installer's data, the wizard, a silent installation, the uninstaller, the Pascal subset or the engine is done.  The other compiler tests use the tests' own program as the engine, and compile in a folder of their own in the temporary folder.

One test runs the published command-line compiler, from another folder as a build tool does.  It takes the program's path from the `MFI_COMPILER` environment variable and is skipped without it.  Publish the program (below) and run the tests with it set before saying a change to `cli\`, the reader or the compiler is done.

Two tests of the temporary folders (TDD 5.4) need administrator rights and are skipped without them.  After a change to `setup\Install\TemporaryFolders.cs`, run the tests from an elevated terminal too, or read on the pull request's check that they were not skipped.

The installation and uninstallation tests install into folders under the temporary folder and registry keys under `HKCU\Software\multifariousInstaller.Tests`, and remove both.  They touch nothing of the computer's own.  Five tests are the exception, and run only with `MFI_ENGINE` set: the silent installations by the published engine are real ones, of four scripts written in the tests and of the sample `Code.iss`, each into the test's own folder with `/DIR`.  Each one's uninstall entry is in the registry of whoever runs it, under an id made for that run, and the test removes it whatever happens.  The engine calls the installation code, the uninstaller, the Pascal subset and the wizard's half of the library, so publishing the engine compiles them with NativeAOT: it must publish with no trim or AOT warning.

The wizard's window and the uninstaller's are checked by their pictures.  With `MFI_PAGES` naming a folder, the `/CHECKPAGES` tests keep each run's pictures and `pages.txt` there, in a folder named for the language and scale (`uninstall-` before them for the uninstaller's, `installmode-` for the question of who to install for, and `allusers-` for the script that installs for all users), with the sample installer beside them.  Look at the pictures, in English and Arabic at 100 % and 150 %, after a change to anything in `engine\Ui\`.  They show a folder in the profile of whoever ran them, so they stay out of the repository.

On GitHub the "Build and test" check builds the solution in Release with warnings as errors, then runs the tests (`.github\workflows\ci.yml`).  That file, `CONTRIBUTING.md` and `Docs\Working with Git.md` are written by Designated Driver from the answers in `.github\designated-driver.json`.  Its Check doesn't notice a project added later: when the projects change, change the answers and those files together, and run `DesignatedDriver.exe --check <folder>` to confirm it finds no difference.  There is no release workflow (below).

The engine, as it goes into installers:

```
dotnet publish engine\multifariousInstaller.Engine.csproj -c Release
engine\bin\Release\net10.0-windows\win-x64\publish\multifariousInstaller.Engine.exe /CHECK
```

`/CHECK` ends with exit code 0 when the published engine starts and can make its window.  Run on an installer, it also reads every file in the installer's data, and ends with 1 if the data is damaged.

The command-line compiler, as a build tool calls it (TDD 7.3):

```
dotnet publish cli\multifariousInstaller.Cli.csproj -c Release
cli\bin\Release\net10.0\win-x64\publish\mic.exe /?
```

That one command publishes the engine too and copies it beside `mic.exe`, where the message files are, with the licences: the folder is what a build tool is pointed at.  It must publish with no trim or AOT warning, which is the check that the reader and the compiler compile with NativeAOT.  `mic.exe` from a build that is not a publish has no engine beside it and ends with exit code 1.

The tests of a signed uninstaller (TDD 7.1) sign with a stand-in, so they don't show that Windows finds a signature good.  After a change to `setup\Package\PeImage.cs`, or to how the compiler or setup writes the uninstaller, check one by hand: `mic --write-uninstaller=<file>`, sign it, `mic --signed-uninstaller=<file>`, sign the installer, install, and read both files with `Get-AuthenticodeSignature`.  A self-signed certificate made in memory for `Set-AuthenticodeSignature` is enough, and is never saved: Windows then reports `UnknownError`, a root it doesn't trust, for a signature that fits the file, and `HashMismatch` for one that doesn't.

The application looks for the engine beside itself too (TDD 8.5), and publishing it puts it there, with `mic.exe` and the licences, so the folder is the whole product:

```
dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release
```

A build of the application that is not a publish has no engine, and Compile reports in the output that it is missing.  To compile from a development build, publish the engine (above) and name it:

```
dotnet run --project multifariousInstaller -- --engine engine\bin\Release\net10.0-windows\win-x64\publish\multifariousInstaller.Engine.exe
```

An installer's own switches for checking (TDD 9.2): `/CHECKPAGES="<folder>"` saves a picture of the language dialog, of the question of who to install for where the script has it asked, of every page of the wizard and of a `/SILENT` installation's window in the folder, with `pages.txt` listing each page's controls in Tab order and the name a screen reader is given, and installs nothing; `/LANG=<name>` chooses the language and `/CHECKSCALE=<percent>` the scale.  An uninstaller (`unins000.exe` beside its `unins000.mfi`) takes `/CHECKPAGES` and `/CHECKSCALE` too: one picture of its window, in the record's language, and nothing removed.  `/CHECKRUNNING="<file>"` has the engine, or any copy of it, stay open with no window shown, for the test of closing and starting again: it asks Windows to start it again, adds `started`, `closed` or `ended` with its process's number to the file, and ends when the file is deleted or after two minutes.

The application's command line (TDD 9.2): `--screenshot <file.png>`, `--a11y-report <file.txt>`, `--size <WxH>`, `--scale <n>`, `--theme <light|dark|system>`, `--high-contrast`, `--language <code>`, `--zoom <percent>`, `--settings <file>`, a script's path to open it, `--line <n>` to go to a line of it, `--engine <file>` for the setup engine, `--show <find|replace|goto|layer|compile|error|about|message>`, and `--check` (below, releases).  Check pictures go in `multifariousInstaller\shots\` (untracked):

```
dotnet run --no-build --project multifariousInstaller\multifariousInstaller.csproj -- --screenshot multifariousInstaller\shots\main-light.png --theme light tests\multifariousInstaller.Tests\Scripts\Code.iss --show replace
```

The editor's colouring is a layer drawn over a text box (TDD 8.5).  After a change to `Ui\ScriptEditor.cs`, take the picture with `--show layer` and a sample script at `--scale 1`, at `--scale 1.5` and at `--zoom 200`: the text box's own text is in the colour for errors beneath the layer, and none of it may show.  Look at the pictures with the bar open, in light, dark and `--high-contrast`, after a change to `Ui\FindBar.cs`, and run `--a11y-report` with `--show replace`: it must find no problem.

`--show compile` compiles the script named, for real, and the picture or report waits for it; `--show error` then goes to the first error in the script.  Both need `--engine`, and a script outside the repository: copy a sample and its folder from `tests\multifariousInstaller.Tests\Scripts\` to the temporary folder, since the installer goes where the script puts it.  After a change to `Ui\OutputPane.cs` or to Compile in the main window, look at the pictures of a compile that works, of one with a warning (a script with no `AppPublisher`) and of one with errors, in light, dark and `--high-contrast`, at `--scale 1`, `--scale 1.5` and `--zoom 200`, and run `--a11y-report` with `--show compile`: it must find no problem.  The progress bar and Stop are there only while a compile runs, so no picture shows them: check those by hand.

`--show about` makes the picture or the report of the About window, in place of the main one.  After a change to `Ui\AboutWindow.cs`, look at its pictures in light, dark and `--high-contrast`, at `--scale 1`, `--scale 1.5` and `--zoom 200`, and run `--a11y-report` with it: it must find no problem.

`--show message` does the same for a message box, the question asked about unsaved changes.  After a change to `Ui\MessageDialog.cs`, to `Zoom.Prepare` or to `UiKit.Scrolling`, look at both windows' pictures at `--zoom 300` as well, where the About window is held to its monitor and scrolls, and run `--a11y-report` with each at `--zoom 300`: it must find no problem, and the scrolling area is a stop for the Tab key only while it scrolls.

Where a window opens on monitors at different scaling can't be seen in a picture (TDD 8.1).  The arithmetic has unit tests.  After a change to `setup\Edit\WindowPlacing.cs`, `Ui\ScreenPlace.cs`, the main window's placement, `Zoom.Prepare` or `engine\Ui\LanguageDialog.cs`, check by hand on two monitors at different scaling, in both directions: the application closed and opened again, normal and maximised; the About window and a message box at zoom 300 %; setup's language dialog dragged from one to the other.  A script can do the first: start the application with `--settings` naming a scratch file that has a `WindowPlace`, read its window's rectangle, close it and read the file.

The help pages' pictures are in `Docs\images\`.  Those of the application are check pictures of a sample script, taken with `--theme light --scale 1.5 --size 1180x760`.  The output shows the script's path, so the script is opened from a path with no folder of anyone's profile in it: copy a sample to a scratch folder, give the folder a drive letter with `subst`, and take the drive away afterwards.  The wizard's is a `/CHECKPAGES` picture at `/CHECKSCALE=150`, of a page with no folder on it, from a script that names no icon.  The readme's icon, `Docs\images\multifariousInstaller.png`, is a 512-pixel copy of the stylised artwork cut to its roundel; the full-size file is not in the repository.

The icon is one file, `multifariousInstaller\Resources\multifariousInstaller.ico`: the application's, the About window's mark, and the setup engine's, which an installer keeps when its script names no `SetupIconFile` (TDD 8.1).  Its shapes are in `Docs\Design\Artwork\Make-Icon.ps1`.  To change it, change the shapes, draw the files again, look at the preview sheet, and copy the `.ico` over the one in `Resources\` with a command that copies bytes:

```
pwsh -File Docs\Design\Artwork\Make-Icon.ps1 -OutFolder Docs\Design\Artwork -PreviewFile multifariousInstaller\shots\icon\sheet.png
Copy-Item Docs\Design\Artwork\multifariousInstaller.ico multifariousInstaller\Resources\multifariousInstaller.ico
```

The SVG and the PNG beside the script are committed with it; the `.ico` it writes there is ignored.  Publish the engine and run the tests with `MFI_ENGINE` set afterwards, and look at the wizard's pictures of a script that names no icon.

The version is `<Version>` in `multifariousInstaller\multifariousInstaller.csproj`, `engine\multifariousInstaller.Engine.csproj` and `cli\multifariousInstaller.Cli.csproj`, and is written out on four lines of `multifariousInstaller\multifariousInstaller.iss`.  A test compares them.

### Releases

A release is an installer that this program makes of itself, for one person, with .NET in it (TDD 13).  The release tool makes it, with the version, the changelog's date, the tag and the GitHub release: none of those by hand, and no workflow on a tag.  It runs these steps, and they can be run by hand to check a change to the script, a project file or `--check`:

```
dotnet publish multifariousInstaller\multifariousInstaller.csproj -c Release -r win-x64 --self-contained true
multifariousInstaller\bin\Release\net10.0-windows\win-x64\publish\multifariousInstaller.exe --check
multifariousInstaller\bin\Release\net10.0-windows\win-x64\publish\mic.exe /O<folder> multifariousInstaller\multifariousInstaller.iss
```

- The application is a Windows program, so a terminal doesn't wait for `--check` or show what it prints: start it with its output sent to a file, and read the exit code.
- Empty the publish folder first: a publish leaves the files of the one before, and the installer takes everything in it.
- The release tool has one compiler for every project.  Point it at the `mic.exe` just published, and back afterwards.
- Try an installation with a copy of the script outside the repository that has another `AppId`, name and folder, as for any real script (below).

## Working rules for this project

- The repository is public, under the MIT licence.  Write every file, commit, issue and pull request to the public-repository rules from the start: no people's names, no local paths, no private projects by name, and real scripts stay off the repository.
- The engine loads Windows' libraries from Windows' system folder alone (TDD 5.4).  A Windows library it comes to use goes in the list in `EngineTests.cs`, and neither it nor the setup library uses `Environment.UserName`: `Native.AccountName` gives the name.
- No packages without asking.  The application, the engine and the library have none.  Agreed for the tests project only: `xunit.v3`, `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk` (TDD 9.1).
- A script error's text, and a warning's, goes in `setup\Script\ScriptErrors.cs` with an id of its own, never in the code that finds it.  It names the feature; its `Origin` names the file and line.
- A directive, parameter, flag or constant added to the reader goes into a sample script in `tests\multifariousInstaller.Tests\Scripts\` too, and a `[LangOptions]` entry into `Scripts\Messages\Sample.isl`.  A test fails when a directive or a constant has none.  A type, support function, constant or event added to the Pascal subset goes into `Scripts\Code.iss`, and a test fails when one has none.  Sample scripts are written for the tests: never copy from a real one.
- The files in `setup\Bundled\` are Inno Setup's, byte for byte: never edit, reformat or re-save one, and copy them only with a command that copies bytes.  A test compares each with `BundledFiles.sha256`.  A newer version replaces the files, that list and the version in `ThirdPartyNotices.txt` in one branch (TDD 11).
- Every interface string is in `Resources\Strings.resx`, keyed `Component_Purpose`.  The engine's texts come from the installer's message files, never from its own code, apart from the English ones in `engine\EngineTexts.cs`: what it reports when it has no installer data, what the uninstaller reports when its record is missing or damaged, the lists of switches `/HELP` shows, setup's and the uninstaller's, and one sentence for an installation asked for without what runs its script's code (TDD 5).  The uninstaller's other texts come from its record, where the installation saved them in its language.  The log's lines are English too, and are written where the thing they report is done (TDD 6.5), and so is what is reported when a script's `[Code]` fails while it runs, which is in `setup\Code\CodeFailure.cs` (TDD 4.6).  Add none without agreeing it.  A compile's lines are English too, in `setup\Compile\CompileOutput.cs`: the command-line compiler prints them and the application shows them in its output, so they are the same in both.  What else the command-line compiler prints is English, in `cli\CliTexts.cs`; a script error it prints is the library's.
- Colours only through `DynamicResource` from `Ui\Themes\*.xaml`; a new key goes in all three palettes.  The editor's colours are the keys `Code` and the name of a kind of run (`ColourKind` in `setup\Edit\ScriptColours.cs`): a kind added there gets a key in all three, and a test fails without one, or with one under 4.5:1 on `Surface` in light or dark.
- What the editor does that needs no interface goes in `setup\Edit\`, where the tests reach it: they can't reference the application.  The colouring follows the reader's rules, so a change to what the reader takes as a heading, a comment, a name or a constant, or to Pascal's words, is checked against `ScriptColours` too.
- Every window: `UiKit.Typeface(this)`, `LanguageManager.Prepare(this)`, `ThemeManager.ApplyTitleBar(this)`, and `Zoom.Prepare(this)` last.  Never set `FontFamily` to a face; use the `UiFont`, `DisplayFont` and `CodeFont` resources.
- A dialog takes its owner in its constructor and sets it before `Zoom.Prepare`, which holds the window to the owner's monitor (TDD 8.3).  Its content goes in `UiKit.Scrolling` with its buttons below, so everything can be reached when the window is held to less than its content.
- A window's place on the screen is worked out in screen pixels: the arithmetic in `setup\Edit\WindowPlacing.cs`, the monitors and the move in `Ui\ScreenPlace.cs`.  Never from `SystemParameters`, whose measures are the main monitor's, nor from a window's `Left`, `Top`, `Width` and `Height`, whose units are those of the monitor it is on.
- Messages through `MessageDialog.Show`, never `MessageBox.Show`.
- Shortcuts are defined in `ShortcutTable` and nowhere else.
- A control without text has an `AutomationProperties.Name`.
- Own graphics only.  Vocabula's mark is vocabula's.
- A change to what scripts can use, or to setup's switches or exit codes, changes TDD 4 or 6 in the same branch.  A change to the command-line compiler's switches or exit codes changes TDD 7.3.
- The readme and the help pages in `Docs\` describe what is on `main`, and a change to what one covers changes it in the same branch: what scripts can use (`What a script can use.md`); the wizard, setup's and the uninstaller's switches, and their exit codes (`Installing and uninstalling.md`); the command-line compiler (`Compiling from the command line.md`); the application and its shortcuts (`The application.md`); and the readme's Status when something it lists as not built is built.
- A switch of Inno Setup's compiler that isn't supported is refused by name in `cli\CommandLine.cs`, with a line in the tests.  Never pass one over.

## Things that will catch you out

- Publishing the engine or the command-line compiler fails at the link step with "'vswhere.exe' is not recognized" when Visual Studio's installer folder isn't on `PATH` (seen from the Claude desktop app's shell, 30 December 2026).  Add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH` for that command.
- The engine run with no switch shows a message box and waits for OK.  An installer run with no switch shows its wizard, with the language dialog and the question of who to install for before it where the script calls for them, and waits for a person.  An uninstaller run with no switch asks its question and waits.  In a script or a check, run the engine or an installer with `/CHECK`, an installer or an uninstaller with `/CHECKPAGES`, or an uninstaller with `/VERYSILENT /SUPPRESSMSGBOXES`, which uninstalls.  An installer with `/VERYSILENT /SUPPRESSMSGBOXES` installs, into the profile of whoever ran it unless `/DIR` names another folder, and without `/SUPPRESSMSGBOXES` it can still show a message box and wait.
- An installer for all users run without administrator rights has Windows ask for them, on the screen of whoever is at the computer, and waits for the answer: no switch of setup's answers it (TDD 5.4).  That is a script with `PrivilegesRequired=admin` or with no `PrivilegesRequired`, which the samples `AllUsers.iss`, `Compile.iss` and `Minimal.iss` are, any installer given `/ALLUSERS` where its script allows the switch, and the uninstaller of an installation for all users.  In a test, a script or a check, run those with `/CHECK` or `/CHECKPAGES` only, which ask Windows for nothing.  A script that allows `dialog` asks its own question first, of a silent installation too: give `/SUPPRESSMSGBOXES` or `/CURRENTUSER`.  After a change to `setup\Wizard\InstallMode.cs`, `setup\Wizard\ElevatedSetup.cs`, `engine\Elevation.cs`, `engine\Ui\InstallModeDialog.cs` or the start of `engine\Program.cs` or `engine\UninstallProgram.cs`, check by hand with the samples `AllUsers.iss` and `InstallMode.iss`: Windows' question answered Yes and No, for setup and for the uninstaller, a program ticked on the last page running without the rights, and one log for the two setups.
- Never run an installer made from a real script on a computer where that application is installed: it takes over the installation's uninstall entry and shortcuts, whatever `/DIR` is given, and uninstalling it then removes them.  Check with a copy of the script outside the repository that has another `AppId`, with `/DIR`, `/GROUP` and `/TASKS=""`, and confirm afterwards that the installed application's entry and shortcuts are as they were.
- An installation the wizard makes is a real one, in the profile of whoever ran it.  After a hand check of the sample `Wizard.iss`, uninstall it with the `unins000.exe` in its folder, then confirm that its folder, its Start menu folder, its desktop shortcut, `HKCU\Software\Example Works` and its uninstall entry, the key ending `{8F2B6C14-7A3D-4E59-9B0C-D1E5A7F3C926}_is1`, have gone.
- The only program a test closes is its own: the tests give `RunningPrograms` a stand-in for the Restart Manager and ask the real one about a file nothing uses, and one test of the published engine has the real one close and start a copy of the engine run with `/CHECKRUNNING`.  That test is silent, with a program that closes when told.  After a change to `setup\Install\RunningPrograms.cs`, or to the closing and starting again in `Installer.cs`, check the rest by hand with a small program of your own that stays open, run from the folder a sample installs into: one that refuses to close, `/NOCLOSEAPPLICATIONS` and `/FORCECLOSEAPPLICATIONS`, and the wizard's Preparing to Install page (TDD 6.3 and 6.8).  Windows starts a closed program again only when it called `RegisterApplicationRestart`.
- Windows lets a running program's own exe and libraries be renamed.  So an installation replaces them with the program left running, and what it set aside stays in the `.mfi-undo-` folder beside the installation folder (seen 1 January 2027).  A test of a file in use opens the file with no sharing, which a rename can't get past.
- An uninstaller leaves its copy in the temporary folder, `mfi-uninstall-` and eight characters, until the next setup or uninstaller made here with the same rights clears it (TDD 5.3).  With administrator rights that is `C:\Windows\Temp`, which takes an elevated terminal to look in (TDD 5.4).  After a check, delete the `unins000.exe` in it and then the folder.
- Windows keeps an ended program's file from being deleted for as long as anything still holds the ended process: a test, a script or a deployment tool reading its exit code.  A delete straight after a program ends can fail for that reason alone, so the uninstaller's copy tries again (TDD 5.3).
- A box of several lines (an `EDIT` with `ES_MULTILINE`) doesn't leave Tab to `IsDialogMessage`: it sends its parent `WM_NEXTDLGCTL`, which only a dialog answers.  The wizard's window answers it; a new window with such a box must too, or Tab stays in the box (seen 1 January 2027).  `pages.txt` can't show this: it lists the Tab stops, not whether Tab moves.  Post Tab to the window from a script and read which control has the keyboard (`GetGUIThreadInfo`), or press it by hand.
- A message box with only an OK button gives that button Cancel's number (2), not OK's.  A script that drives one presses the button by its text.
- Windows draws a right-to-left window into a picture mirrored, letters and all (`PrintWindow`).  `engine\Ui\Picture.cs` turns the rows back; a picture taken any other way needs the same.
- Never compile a real project's script into its own output folder: the installer replaces the one there.  Give the compiler another output folder (`CompileRequest.OutputFolder`).
- A script that drives an installer passes its switches as a list (`ProcessStartInfo.ArgumentList`), never as one string put together with quotes inside it.  A string built that way in PowerShell lost `/DIR` and `/LOG` (31 December 2026), and the installer installed into its default folder in the profile.  Check that the log, or the folder, is where it was asked for before the next step.
- A script whose `[Code]` ends a running program by name (`taskkill /IM`) ends the real one too.  A copy made for a check has another program name, mutex and settings folder as well as another `AppId`, and its desktop and start-up shortcuts moved into its own folder.
- An uninstaller's question is asked by its copy in the temporary folder, after the script's `InitializeUninstall` (TDD 5.3).  So a check that answers No leaves a copy there too.
- The tests reference `cli\`, so a warning in that project's build fails `dotnet test -p:TreatWarningsAsErrors=true`.  Its `PublishAot` is set only while publishing for that reason: set always, it brings a warning about the NativeAOT compiler's package into the tests' build (NU1903, seen 31 December 2026 with SDK 10.0.100).
- A project published from another one is published with `Exec` and `dotnet publish`, never the `MSBuild` task: restored and published in one run, `mic.exe` came out without NativeAOT when an ordinary build had restored the project before (seen 2 January 2027).
- Windows' resource functions rewrite the end of a program, so the compiler sets the icon and version details before it adds the installer's data, never after.
- A program started from the Claude desktop app's terminal sees a redirected `%AppData%`.  Use `--settings <file>` with a scratch file there, and never write the real settings from it.
- The shell Claude runs commands in, in the Claude desktop app, has a private copy of the registry under `HKCU` (seen 31 December 2026).  An installer or a test run from it writes its uninstall entry and its keys there, and the real registry is left alone.  It could not see an uninstall entry written by an installer run from a person's own terminal, though it saw the files.  So a check from that shell that an entry is there, has gone or is unchanged is a check of the copy: run `reg query` in the person's terminal for the real one.
- Inno Setup's help at `jrsoftware.org/ishelp/index.php?topic=<name>` returns an empty frame to a fetch.  The text is at `jrsoftware.org/ishelp/topic_<name>.htm`, for example `topic_setupexitcodes.htm` and `topic_setupcmdline.htm`.
- `--screenshot` and `--a11y-report` read no settings and write no log.  A run that fails writes `<file>.error.txt` beside the file asked for.
- A check picture's window never has the keyboard, and a text box that has never had it draws no selection.  `ScriptEditor.ShowSelectionForCheck` has the box draw one for a picture.
- Fluent's own text box drew nothing at all with `--high-contrast`, neither its frame nor its text (seen 31 December 2026).  A text box is given the palette's colours where it is made, as `FindBar` does.
- Fluent's own colour for a link follows the theme of Windows, not the palette in use: light blue on white with `--high-contrast` on a computer set to dark (seen 1 January 2027).  A `Hyperlink` is given the palette's `Link` where it is made, as the About window does.
- With `--high-contrast` on a computer set to dark, Fluent's scroll bars don't show in a picture: the editor's and a dialog's alike (seen 1 January 2027).  Not yet looked at in a contrast theme of Windows' own.
- A script that reads a window's rectangle or a monitor's is given scaled numbers unless its thread is aware of each monitor's scaling: call `SetThreadDpiAwarenessContext` with -4 round the calls.  A menu's popup is a window its owner owns too, so a script that waits for a dialog takes the owned window that is still there after a pause.
- Inside a class made from `Border`, `BackgroundProperty` is the border's.  For another control write `Control.BackgroundProperty`.
- WPF has a `TextSearch` of its own in `System.Windows.Controls`, which is why the library's is `ScriptSearch`.
- Designated Driver counts an untracked file as an uncommitted change and won't update branches until the tree is clean.  Keep a draft that isn't ready to commit in an ignored folder, or list it in `.git\info\exclude`.
- `grep` in Git Bash crashed with a core dump from the Claude desktop app's shell (30 December 2026), and a check built on it then reported every line as missing.  Run checks in PowerShell.
