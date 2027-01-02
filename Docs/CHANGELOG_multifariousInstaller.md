# multifariousInstaller changelog

## 0.1.0 - unreleased

- An installer's file version comes from `AppVersion` when its script has no `VersionInfoVersion`, where that is one to
  four numbers: `AppVersion=1.2.3` gives 1.2.3.0.  Before, it was 0.0.0.0, which is Inno Setup's default and still what
  a version such as `1.2.3-beta` gives.
- A compile warns when a script has no `AppPublisher`, since the installer then has no company name in its version
  details.  The installer is made all the same, and the exit code is 0.  `mic.exe` prints the warning to its output, and
  the application shows it in its output and in the status bar.
- An installer can carry a signed uninstaller.  `mic --write-uninstaller=<file>` writes the script's uninstaller to be
  signed, and `mic --signed-uninstaller=<file>` makes the installer with it: setup installs the file that was signed,
  byte for byte.  A file with no signature, or that isn't the uninstaller of the script and the setup engine, stops the
  compile.  Before, `unins000.exe` never had a signature, even where the installer did.
- A setup engine that is signed can be compiled with.  Its signature is left out of the installer.  Before, the
  compiler refused it.
- With administrator rights, the uninstaller's copy and a script's `{tmp}` are in folders made in Windows' own
  temporary folder, which only administrators and the system can write to.  Before, they were in the person's temporary
  folder, where a program without the rights could have replaced what was about to run with them.
- An installer installs for all users: a script with `PrivilegesRequired=admin`, or with no `PrivilegesRequired`,
  which is Inno Setup's default.  Setup started without administrator rights starts itself again with them, and
  Windows asks the person to allow it; answered No, setup ends with exit code 2 and nothing changed.  The two setups
  write one log.  A program ticked on the last page, and what a script's code starts with `ExecAsOriginalUser`, runs
  as the person who started setup and not with those rights.  The uninstaller of such an installation asks for the
  rights in the same way.  Before, setup refused any script that was not `PrivilegesRequired=lowest`.
- `PrivilegesRequiredOverridesAllowed`: with `dialog`, setup asks who to install for, the script's own way first
  and marked as recommended, and takes an earlier installation's way without asking; with `commandline` or `dialog`,
  `/ALLUSERS` and `/CURRENTUSER` choose.  A silent installation is asked too unless it has `/SUPPRESSMSGBOXES`, as by
  an installer Inno Setup made.  Cancel in the question ends setup with exit code 1.  `UsePreviousPrivileges` is
  read, and a script that allows `dialog` with a constant in its `AppId` needs it set to `no`, or the compile stops.
  Before, the directive and the switches were read and chose nothing.
- `/CHECKPAGES` saves a picture of the question of who to install for, `01-installmode.png`, for a script that
  allows `dialog`, and the pictures after it are numbered one higher.
- An installer that is damaged, such as a download that was cut short, writes a log before it ends: with `/LOG`, and
  in the temporary folder when it is run silently without it.  Before, it was the one failure that left nothing to
  read.
- `CloseApplications`: setup finds the running programs that use a file it is about to replace or delete, closes
  them through Windows' Restart Manager, and starts them again afterwards where they asked Windows for that.  The
  wizard stops at a Preparing to Install page that lists them, with a choice to close them or not; a silent
  installation closes them without a question.  `/CLOSEAPPLICATIONS`, `/NOCLOSEAPPLICATIONS`,
  `/FORCECLOSEAPPLICATIONS`, `/NOFORCECLOSEAPPLICATIONS`, `/RESTARTAPPLICATIONS`, `/NORESTARTAPPLICATIONS` and
  `/LOGCLOSEAPPLICATIONS` are acted on, and `/HELP` lists them.  A program that could not be closed is asked about,
  and with no message boxes ends setup with exit code 5 and nothing changed.  Before, the directive and the switches
  were read and nothing was closed.
- The uninstaller checks `AppMutex`: while the program is running it asks for it to be closed, and Cancel, or a
  silent uninstallation with `/SUPPRESSMSGBOXES`, ends with exit code 1 and nothing removed.  An installation made
  before this has no mutex in its record, and its uninstaller checks none until the application is installed again.
- Tab and Shift+Tab leave the list on the wizard's Ready to Install page.  Before, the keyboard stayed in the list
  once it was there.
- `/CHECKRUNNING="file"` has the setup engine stay open as a program with no window shown, for the test that setup
  closes a running program and starts it again.  It installs nothing.
- `/CHECKPAGES` saves a picture of the Preparing to Install page too, so the pictures after it are numbered one
  higher: `06-preparing.png`, `07-installing.png`, `08-finished.png` and `09-silent.png`.
- The application opens with its top bar, menu and status bar, in light, dark and high-contrast themes, with zoom.
- The application edits a script.  Sections, directive and parameter names, constants, comments and preprocessor
  lines are coloured, and in `[Code]` Pascal's own words, strings, numbers and comments, with line numbers beside the
  text.  New, Open, Save and Save as are in the menu with Ctrl+N, Ctrl+O, Ctrl+S and Ctrl+Shift+S, and Open and Save
  in the top bar; a script can be dropped on the window or named on the command line, and the menu lists the ten
  opened last.  A script is UTF-8, as the compiler takes it, and a save keeps its byte-order mark and its line
  ending.  Unsaved changes are asked about with Save, Don't save and Cancel, and a save asks first when another
  program has changed the file.  One bar above the editor is Find (Ctrl+F, F3 and Shift+F3 for next and previous,
  with match case and whole word), Replace (Ctrl+H) and Go to line (Ctrl+G).  A match that is found has a fill
  behind it and a pointer beside its line's number.  Tab types two spaces and Enter keeps the indent, so F6 moves
  the keyboard between the editor and the top bar.  The status bar shows the caret's line and column.
- A script with as many lines ending in a line feed as in a carriage return, and fewer in both, is saved with
  Windows' line ending, as any other tie is.  Before, it was saved with line feeds.
- The application compiles the script: Compile in the top bar and the menu, or Ctrl+F9.  It saves the script first,
  and the editor stays usable while it compiles.  The compiler's output opens below the editor, with the lines
  `mic.exe` prints, a progress bar, and Stop, which leaves no installer.  Once an installer is made, Run the
  installer starts it and Show in folder opens its folder with the file selected.  Enter or a double-click on an
  error goes to its line, which gets a pointer beside its number; an error in a file the script includes opens that
  file in a window of its own.  Ctrl+C copies the selected lines of the output and Copy all of them, the splitter
  above the output changes its height, and F6 takes in the output.  The status bar announces the compile, the
  installer, the errors and a stop.  The setup engine goes beside the application, as it does beside `mic.exe`, and
  publishing the application puts it there.
- The application has an icon of its own: a cube of blocks in a roundel with a ribbon round it.  The About window
  shows it above the program's name.
- An installer from a script with no `SetupIconFile` has that icon too, in Explorer, on the taskbar and in setup's
  windows: the wizard's header, the language dialog and the uninstaller.  A script's own icon takes its place.
- Windows keep their size and place on a computer whose monitors have different scaling.  The application opens
  again where it was closed, on the same monitor at the same size, maximised if it was, and on a monitor that is
  still there when its own has gone.  The first time, it opens at its own size on whichever monitor Windows puts it
  on.  The About window and a message box open at their monitor's scaling and inside its working area at any zoom;
  where one is held to less than its content, the content scrolls and the buttons stay in view.  Setup's language
  dialog is drawn again at the new scale when it is moved to another monitor, as the wizard is.
- `mic.exe` compiles a script from the command line, for build and release tools that call Inno Setup's compiler
  today: `mic script.iss`.  `/D<name>[=<value>]` defines a name before the script is read, `/O<folder>` and
  `/F<name>` take the place of the script's output folder and file name, `/Q` prints errors only, `/Qp` errors and
  progress, and `/?` the switches, each in the forms Inno Setup's help gives.  Any other switch of Inno Setup's
  compiler is refused by name.  Every error is printed as `file(line): message`.  Exit code 0 for an installer, 1 for
  a command line that can't be used, 2 for a script that doesn't compile.  It needs no .NET where it runs; the setup
  engine and the message files go beside it.
- A script's `[Code]` is run, in setup and in the uninstaller: the Pascal the projects' scripts use, with the events
  `InitializeSetup`, `DeinitializeSetup`, `CurPageChanged`, `CurStepChanged`, `InitializeUninstall` and
  `CurUninstallStepChanged`, `Check:` functions on `[Run]` entries, functions imported from Windows' own libraries,
  and the support functions those scripts call, in the order an installer Inno Setup made calls them.  So a script
  can tick tasks from its own switches in a silent installation, close its running program before setup looks for
  it, and ask its own question when it is uninstalled.  The compiler checks the code: a name, statement, function or
  event that isn't supported stops the compile with its line.  Code that fails while it runs is reported with its
  line and logged; when that happens as installing begins, setup ends with exit code 3 and nothing installed.
  `/LOG` has a line for each event, each `Log()`, each message box and each program the code starts.
- An installer installs silently.  `/SILENT` shows the progress window alone and `/VERYSILENT` no window; with
  `/SUPPRESSMSGBOXES` no message box is shown and each question takes a fixed answer.  `/DIR`, `/GROUP`, `/NOICONS`,
  `/TASKS` and `/MERGETASKS` choose the folder, the Start menu folder and the tasks, over the earlier installation's
  or the script's, in the wizard too.  `/NOCANCEL` stops an installation from being cancelled once it has begun.
  `/HELP` lists the switches.  The other switches Inno Setup has are accepted.  A `[Run]` entry marked `skipifsilent`
  is left out, and a `postinstall` entry without it is run.  A folder that can't be used ends setup with exit code 1,
  and a file that can't be written, with no message boxes, undoes the installation and ends with exit code 5.
- `AppMutex`: while the program is running, setup asks for it to be closed, and Cancel, or a silent installation with
  `/SUPPRESSMSGBOXES`, ends with exit code 1 and nothing changed.
- `/LOG` writes a log of what setup or the uninstaller did, in English: `Setup Log` or `Uninstall Log` with the day
  and a number in the temporary folder, or `/LOG="file"`.  A silent installation that fails without `/LOG` leaves one
  in the temporary folder all the same.  A log that can't be made ends setup or the uninstaller with exit code 1.
- An installation can be uninstalled.  `unins000.exe` asks first, removes what the installation made (files,
  shortcuts, registry entries by their `uninsdelete` flags, `[UninstallDelete]`, the uninstall entry, the folders
  that are empty), and then itself and the installation folder, in the installation's language.  `/SILENT` asks
  nothing, `/VERYSILENT` shows nothing, and `/SUPPRESSMSGBOXES` and `/NORESTART` are accepted.  Exit code 0
  when uninstalled, 2 when the answer was No, 1 when the installation's record is missing or damaged.  A file that
  can't be deleted is left and the rest still goes.  An installation for all users is not made yet.
- `unins000.exe /HELP` and `/?` list the uninstaller's switches and remove nothing.  Before, the switch was passed
  over and the uninstaller asked its question, as one Inno Setup made does.
- An installer installs over an installation Inno Setup made and takes it over: the same folder, Start menu folder,
  tasks and uninstall entry, with its own uninstaller in place of Inno Setup's.  A file only the older version
  installed is left when the application is uninstalled.
- `/CHECKPAGES="folder"` on an uninstaller saves a picture of its window and a list of its controls, and removes
  nothing.
- An installer shows a setup wizard and installs: the language dialog, Welcome, Select Destination Location, Select
  Start Menu Folder, Select Additional Tasks, Ready to Install, Installing and Finished, each where the script calls
  for it, in the installer's languages, right-to-left ones included.  The pages are Windows' own controls: they scale
  with the monitor, work from the keyboard and are read by a screen reader.  Setup ends with Inno Setup's exit codes:
  0 installed, 2 cancelled before installing, 5 cancelled while installing, 4 failed, 1 not started.  `/LANG=name`
  chooses the language.  Setup doesn't yet install for all users: it names the reason and ends with exit code 1.
- `/CHECKPAGES="folder"` on an installer saves a picture of every page of its wizard and a list of each page's
  controls with the names a screen reader is given, and installs nothing.
- The setup library installs from an installer's data: `[InstallDelete]`, the files, the shortcuts, the registry
  entries, the uninstall entry with Inno Setup's values, `unins000.exe` and a record of what was installed
  (`unins000.mfi`), then `[Run]`.  A failure or a cancel puts everything back as it was.  A second installation finds
  the first one's folder, Start menu folder, tasks and language.  A script with `[Code]` or a `Check` is not
  installed yet.
- A script without `ArchitecturesInstallIn64BitMode` is a compile error.  Inno Setup would install it in 32-bit mode,
  which is not supported.
- The setup engine is published with NativeAOT.  It finds the installer's data in its own file and checks all of it
  at every start, and refuses an installer that is cut short or changed.
- The setup library compiles a script into one setup exe: the engine with the script's icon and version details,
  followed by the script, its languages' texts and its files, compressed.  A source file that is missing, a wildcard
  that finds nothing and a missing `AppName`, `AppVersion` or `DefaultDirName` are errors with the script's line.
  Only the tests use the compiler yet.
- The setup library reads a script: the preprocessor, the sections and their parameters, the `[Setup]` directives and
  the constants.  Anything in a script that isn't supported is an error with its file and line, and every error in the
  script is given, not only the first.
- Inno Setup's message files are bundled unmodified, from Inno Setup 6.5.4: `Default.isl` and 28 translations, with
  Inno Setup's licence and `ThirdPartyNotices.txt`.  The setup library gives each of a script's languages its texts:
  the bundled files, a message file of the script's own, and the script's `[CustomMessages]`.  A message file is
  UTF-8.  A `{cm:Name}` with no text in one of the script's languages is an error.
- Help pages in `Docs\`, linked from the readme: Getting started, The application, Compiling from the command line,
  What a script can use, and Installing and uninstalling.
