# multifariousInstaller changelog

## 0.1.0 - unreleased

- The application opens with its top bar, menu (About, Exit) and status bar, in light, dark and high-contrast themes,
  with zoom.  Scripts can't be opened or compiled yet.
- The application has an icon of its own: a cube of blocks in a roundel with a ribbon round it.
- An installation can be uninstalled.  `unins000.exe` asks first, removes what the installation made (files,
  shortcuts, registry entries by their `uninsdelete` flags, `[UninstallDelete]`, the uninstall entry, the folders
  that are empty), and then itself and the installation folder, in the installation's language.  `/SILENT` asks
  nothing, `/VERYSILENT` shows nothing, and `/SUPPRESSMSGBOXES`, `/NORESTART` and `/LOG` are accepted.  Exit code 0
  when uninstalled, 2 when the answer was No, 1 when the installation's record is missing or damaged.  A file that
  can't be deleted is left and the rest still goes.  `[Code]` is not run, and an installation for all users is not
  made yet.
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
  chooses the language.  Setup doesn't yet install for all users or from a script with `[Code]`: it names the reason
  and ends with exit code 1.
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
