# Installing and uninstalling

What an installer made with multifariousInstaller does when it is run: its wizard, its switches, a silent installation, its exit codes, its log, its uninstaller, and how it treats an installation Inno Setup made.  This page is for people who deploy such an installer, and for anyone writing an updater that runs one.

The switches and exit codes are Inno Setup's, so a command line or a deployment script written for an installer Inno Setup made works unchanged.  Two exit codes are known to differ from what an installer Inno Setup 6.5.4 made gives, and each is marked below.

## What it installs for

An installer installs one of two ways, and its script decides which:

- **For the person who runs it** (`PrivilegesRequired=lowest`): into their own Programs folder, their Start menu and `HKCU`, with no elevation.
- **For all users** (`PrivilegesRequired=admin`, or a script without the line): into Program Files, everyone's Start menu and `HKLM`.  That takes administrator rights.  Setup started without them starts itself again with them, and Windows asks the person to allow it.

A script can let the choice be changed (`PrivilegesRequiredOverridesAllowed`):

- **With `dialog`**, setup asks who to install for, after the language dialog: two buttons, the script's own way first and marked as recommended, and Cancel.  It asks nothing when the application is already installed, and takes the way that installation was made.
- **With `commandline` or `dialog`**, `/ALLUSERS` and `/CURRENTUSER` choose, and nothing is asked.

What happens with administrator rights:

- **Windows' question answered No** ends setup with exit code 2 and nothing changed.  What an installer Inno Setup made gives there has not been checked.
- **A program ticked on the last page** starts as the person who ran setup, without the rights Windows gave setup.  So does what a script's code starts with `ExecAsOriginalUser`.  A `[Run]` program without `postinstall` runs with setup's rights.
- **The log is one file**, with the lines of the setup the person started and then those of the one that installs.
- **The uninstaller** of an installation for all users needs the rights too, and has Windows ask in the same way.  Answered No, it removes nothing and ends with exit code 2.

For a deployment tool:

- **An installer for one person must be run as that person.**  Run elevated or as SYSTEM, it installs into that account's profile.  In Intune, set the install behaviour to User.
- **An installer for all users must be run with administrator rights**, as SYSTEM or elevated.  Without them Windows asks, and no switch answers for a person who isn't there.
- **Where a script allows `dialog`**, give `/ALLUSERS` or `/CURRENTUSER`, or `/SUPPRESSMSGBOXES`, which takes the recommended choice.  A silent installation is asked the question otherwise, as it is by an installer Inno Setup made.

The log's first lines name the account and whether it is elevated, a later one who the installation is for, and another the folder it installs into, so a wrong context shows at once.

## The wizard

<p align="center">
  <img src="images/setup-wizard.png" width="452" alt="A setup wizard on its Select Additional Tasks page: three tick boxes under two headings and a fourth below them, with Back, Next and Cancel">
</p>

| Page | Shown |
|---|---|
| The language dialog | When the installer has more than one language, and the script's `ShowLanguageDialog` calls for it |
| The question of who to install for | When the script allows `dialog`, unless a switch answers it or the application is already installed.  See [What it installs for](#what-it-installs-for) |
| Welcome | Only with `DisableWelcomePage=no` |
| Select Destination Location | Unless `DisableDirPage=yes`.  With `auto`, the default, not over an earlier installation, unless the script has `UsePreviousAppDir=no` |
| Select Start Menu Folder | When the script has shortcuts, unless `DisableProgramGroupPage=yes`.  With `auto`, the default, not over an earlier installation that recorded one |
| Select Additional Tasks | When the script has tasks |
| Ready to Install | Always |
| Preparing to Install | Only when a running program uses a file that will be replaced or deleted ([A program that is running](#a-program-that-is-running)) |
| Installing | Always |
| Finished | Always, with a tick box for each program the script offers to start |

- **An upgrade** starts from the earlier installation's folder, Start menu folder and tasks.  With `UsePreviousAppDir=no` it starts from the script's folder.
- **The language** is the one `/LANG` names, else the earlier installation's, else the one matching Windows' display language, else the script's first.
- **Cancel** asks first on every page before Installing.  On Installing it asks, then undoes what was installed.
- **An installation that fails** is undone too: replaced files are put back and registry values restored.
- **A file that can't be replaced**, most often because it is in use, is tried for a few seconds, and then asked about with Abort, Retry and Ignore.  A read-only file is asked about before it is replaced.
- **Every text** comes from the language's message file.  A right-to-left language mirrors the window.
- **The keyboard** reaches everything: Tab, Enter for Next, Escape for Cancel, and Alt with a marked letter.  The pages are Windows' own controls, so a screen reader reads them.

## Switches

Switches start with `/` and are not case-sensitive.

| Switch | What it does |
|---|---|
| `/SILENT` | No wizard.  The progress window and error messages are shown |
| `/VERYSILENT` | No window at all.  Error messages are still shown unless suppressed |
| `/SUPPRESSMSGBOXES` | Setup's own message boxes are not shown and take a fixed answer.  Only with one of the two above |
| `/DIR="path"` | The installation folder.  After `expand:`, constants in it are given their values |
| `/GROUP="name"` | The Start menu folder.  Ignored with `DisableProgramGroupPage=yes` |
| `/NOICONS` | No Start menu folder.  Only with `AllowNoIcons=yes`.  A shortcut in `{group}` that has a `Tasks` parameter is still made, and the folder with it |
| `/TASKS="a,b"` | These tasks and no others.  `/TASKS=""` ticks none |
| `/MERGETASKS="a,!b"` | These changes to the default or remembered tasks: a name ticks, a name after `!` unticks |
| `/LANG=name` | The language, by its name in the script's `[Languages]` |
| `/LOG`, `/LOG="file"` | Writes a log, in the temporary folder or to the file named |
| `/NOCANCEL` | The installation can't be cancelled once it has begun |
| `/ALLUSERS`, `/CURRENTUSER` | Install for all users, or for the person running setup, where the script allows `commandline` or `dialog`.  Passed over, with a line in the log, where it allows neither |
| `/CLOSEAPPLICATIONS`, `/NOCLOSEAPPLICATIONS` | Close the running programs that use the files to be installed, or leave them running, whatever the script's `CloseApplications` |
| `/FORCECLOSEAPPLICATIONS`, `/NOFORCECLOSEAPPLICATIONS` | Close a program that doesn't close when asked, or don't, whatever the script has |
| `/RESTARTAPPLICATIONS`, `/NORESTARTAPPLICATIONS` | Start the closed programs again afterwards, which setup does without either, or start none |
| `/LOGCLOSEAPPLICATIONS` | The log lists each file looked at for a program using it |
| `/Name=value` | Any other switch is kept for the script, which reads it with `{param:Name\|default}` |
| `/HELP`, `/?` | Lists the switches, in English, and ends with exit code 0 |

`/DIR`, `/GROUP`, `/NOICONS`, `/TASKS` and `/MERGETASKS` work with the wizard too: its pages start from them.  So do the switches about closing programs.  Of two switches for one thing, the one that turns it on is followed.

Accepted, with nothing for them to change yet:

| Switch | Why |
|---|---|
| `/NORESTART`, `/RESTARTEXITCODE=n` | Nothing restarts Windows |
| `/SP-` | There is no opening question to turn off |
| `/LOADINF`, `/SAVEINF`, `/TYPE`, `/COMPONENTS`, `/PASSWORD`, `/NOSTYLE`, `/REDIRECTIONGUARD`, `/NOREDIRECTIONGUARD` | The scripts have nothing for them to act on |

An unknown switch is not an error.  Nor is a value that can't be used: a `/LANG` that names none of the installer's languages is passed over, and so is a task in `/TASKS` that the script doesn't have.  An installer Inno Setup made does the same.

## A silent installation

```powershell
SampleNotesSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="C:\Logs\SampleNotes.log"
```

- It shows no wizard and no language dialog.  `/SILENT` shows the Installing page alone; `/VERYSILENT` shows no window.
- It is still asked who to install for, where the script allows `dialog`, unless the command line has `/SUPPRESSMSGBOXES`, `/ALLUSERS` or `/CURRENTUSER`, or the application is already installed.  Windows' own question about administrator rights is not setup's to silence.
- It takes what a person would get by pressing Next on every page: the earlier installation's folder and tasks on an upgrade, the script's defaults otherwise, then the switches.
- `[Run]` entries marked `skipifsilent` are skipped.  The others run, and that includes a `postinstall` entry without `skipifsilent`, since there is no last page to offer it on.
- The script's `[Code]` is told of each page a wizard would show, so code that ticks tasks on the tasks page does it here too.
- A `MsgBox` in the script's `[Code]` is shown whatever the switches.  That is the script's to avoid, by testing `WizardSilent`.
- With `/SUPPRESSMSGBOXES`, setup's own boxes never wait for a person.  An installation that can't go on ends with an exit code.

Where a wizard would stop and ask:

| What happens | A silent installation | With `/SUPPRESSMSGBOXES` |
|---|---|---|
| The folder, or the Start menu folder's name, can't be used | The message, then exit code 1 | Exit code 1 |
| The folder is there already | Nothing: it installs | The same |
| The drive has less room than the files need | The question.  No ends with exit code 2 | Yes |
| A running program uses a file that will be replaced | Nothing: it is closed, and started again afterwards | The same |
| A program could not be closed | Windows' Abort, Retry and Ignore box | Abort: nothing is changed, exit code 5 |
| A file can't be replaced, or is read-only | Windows' Abort, Retry and Ignore box | Abort: the installation is undone, exit code 5 |
| A `[Run]` program can't be started | A message, and the installation stands | No message |
| The installation fails | The error, then exit code 4 | Exit code 4 |
| Setup can't start, or can't get the administrator rights an installation for all users needs | The reason, then exit code 1 | Exit code 1 |
| The program is running (`AppMutex`) | The question, below | Exit code 1 |
| The script's `InitializeSetup` gives False | Exit code 1, and nothing is shown | The same |

## A program that is running

Setup has two ways of dealing with one, and a script can use both.

### `AppMutex`

A script can name the mutexes its program holds, in `AppMutex`.  While one of them is there, setup asks the person to close the program: OK looks again, and Cancel ends setup with exit code 1.  Nothing has been changed by then.

A silent installation shows the same box.  With `/SUPPRESSMSGBOXES` it ends at once with exit code 1.

The check comes after the script's `InitializeSetup`, so a script that closes its own program there has closed it by then.

The uninstaller checks the same mutexes, after its question and before it removes anything.  OK looks again, and Cancel ends it with exit code 1 and nothing removed.  `/SILENT` and `/VERYSILENT` show the same box, and with `/SUPPRESSMSGBOXES` the uninstaller ends at once with exit code 1.

### `CloseApplications`

Setup finds the running programs that use a file it is about to replace or delete, closes them, and starts them again afterwards.  It does this unless the script has `CloseApplications=no`, through Windows' Restart Manager.

- **The files looked at** are the programs, libraries and help files (`.exe`, `.dll`, `.chm`) that are there already and that the installation replaces or deletes.  A first installation has none.
- **The wizard** stops at a Preparing to Install page when it finds a program, after Install on Ready to Install.  The page lists the programs and has two choices: "Automatically close the applications", which is chosen, and "Do not close the applications".
- **A silent installation** closes them without a question.
- **Closing** asks each program to close, as Windows does when it shuts down.  With `CloseApplications=force`, or `/FORCECLOSEAPPLICATIONS`, a program that refuses or doesn't answer is ended, which can take half a minute.
- **A program that could not be closed** is asked about with Abort, Retry and Ignore: Retry closes again, Ignore goes on with it running, and Abort ends setup with exit code 5 and nothing changed.  With `/SUPPRESSMSGBOXES` a silent installation takes Abort.
- **Starting again** happens after the script's `[Run]` programs, and after an installation that is cancelled or fails.  Windows starts only the programs that asked it to (`RegisterApplicationRestart`).  A program that didn't stays closed, and a script starts its own from `[Run]`.
- **The switches** change what the script has: `/NOCLOSEAPPLICATIONS` leaves every program running, `/CLOSEAPPLICATIONS` closes them where the script has `no`, and `/NORESTARTAPPLICATIONS` starts none again.

A program left running goes on running the version it started from until it is closed.  Setup replaces its files where Windows allows, and asks about any it can't replace, as above.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Installed |
| 1 | Setup could not start: the installer is damaged, the log can't be made, Cancel in the question of who to install for, administrator rights that an installation for all users can't get, the folder or the Start menu folder's name can't be used in a silent installation, `InitializeSetup` gave False, or the program is running and was not closed |
| 2 | Cancelled in the language dialog, or in the wizard before installing began; No to the question about room on the drive in a silent installation; No to Windows' question about administrator rights |
| 3 | The script's code failed as installing began.  Nothing was installed |
| 4 | A failure while installing.  What was installed is undone |
| 5 | Cancelled while installing, or Abort chosen for a file that could not be replaced or a program that could not be closed.  What was installed is undone |

One case differs from an installer Inno Setup 6.5.4 made: a folder that can't be used, given with `/DIR` over an earlier installation, ends with 1 here and with 3 there.

Any code but 0 means setup did not finish.  Treat a code you don't know that way too: Inno Setup has 7 and 8 for an installation that can't go ahead, which nothing here gives yet.

## The log

`/LOG` makes a new file in the temporary folder, named as Inno Setup names its own: `Setup Log 2026-12-31 #001.txt`, with the day and the first number no file has.  `/LOG="file"` writes that file, over one that is there.

- It is UTF-8, one thing to a line with the time before it, written as it happens.  A run that is stopped leaves what it had done.
- Its lines are English, whatever setup's language.  An error's own text inside a line is in setup's language, or Windows'.
- It has the program and its switches, the account and whether it is elevated, Windows' version, who the installation is for and why, the language, the folder, the Start menu folder and the tasks, each file written, replaced or left, each shortcut and registry entry made or left out and why, each program run with its exit code, every event of the script's `[Code]` with what it gave, and last the exit code.
- A password on the command line is written as `***`.
- **Without `/LOG`**, a silent installation that ends with any exit code but 0 still writes its log to the temporary folder, so a failed deployment leaves one.  An installer that is damaged, such as a download that was cut short, writes its log too, with a line for why setup can't start.
- **A log that can't be made** ends setup with exit code 1 before anything else.

## Uninstalling

The uninstaller is `unins000.exe` in the installation folder, and Windows' list of installed apps starts it.

```powershell
& "$env:LOCALAPPDATA\Programs\Sample Notes\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES
```

| Switch | What it does |
|---|---|
| none | The question, the window, the closing message |
| `/SILENT` | No question and no closing message.  The window is shown |
| `/VERYSILENT` | No question, no window and no closing message |
| `/SUPPRESSMSGBOXES` | With one of the two above, the message for a missing or damaged record is not shown either, and a program that is running ends the uninstaller without a question |
| `/LOG`, `/LOG="file"` | Writes a log, named `Uninstall Log` and the day |
| `/NORESTART` | Accepted.  Nothing restarts Windows |
| `/HELP`, `/?` | Lists these switches, in English, and ends with exit code 0.  Nothing is removed.  With one of the silent switches and `/SUPPRESSMSGBOXES` nothing is shown |

An uninstaller Inno Setup made has no `/HELP`: it passes the switch over and uninstalls, asking first unless it is silent.  This one differs by choice.

| Code | Meaning |
|---|---|
| 0 | Uninstalled.  A file that could not be deleted doesn't change it.  Also what `/HELP` ends with, nothing removed |
| 1 | Nothing was removed: the installation's record is missing or damaged, the log can't be made, the script's `InitializeUninstall` gave False, the script's code failed before anything was removed, the program is running and was not closed (`AppMutex`), or the installation is for all users and the uninstaller can't get administrator rights |
| 2 | The person answered No to the question, or to Windows' question about administrator rights.  An uninstaller Inno Setup 6.5.4 made gives 1 for a No to its own question |

- **What it removes** is what the installation's record lists: the files and shortcuts that were installed, the registry keys and values the script marked with an `uninsdelete` flag, the script's `[UninstallDelete]` entries, and the folders, each only when it is empty.  A registry entry with no such flag is installed and stays.
- **What stays** is anything a person put in the installation folder, and the folder with it.  A file that is in use or read-only is left, and the closing message then reports that not everything was removed.
- **An upgrade adds to the record.**  There is never a second uninstaller.
- **The exit code comes back when the installation is removed**, before the uninstaller's own file and folder go.  A deployment tool that checks the folder the moment `unins000.exe` ends can still find it there for a second or so.
- **Two files** make the uninstaller: `unins000.exe` and its record, `unins000.mfi`.  Without the record nothing can be uninstalled, and the uninstaller reports that and ends with exit code 1.
- **A signature** is on `unins000.exe` when the installer was made with a signed uninstaller ([Signing](Compiling%20from%20the%20command%20line.md#signing)), and then on the copy it runs from the temporary folder too.  Otherwise neither has one, even where the installer itself is signed.

## Over an installation Inno Setup made

An installer made here upgrades an installation Inno Setup made, in place:

- It finds the earlier installation by the same entry in Windows' list of installed apps, `<AppId>_is1`, and starts from its folder, Start menu folder, tasks and language.
- It replaces `unins000.exe`, writes its own record, and removes Inno Setup's record (`unins000.dat`, and `unins000.msg` where there is one).  The entry keeps its key, and its values are written again from the new installer.
- An upgrade that fails or is cancelled puts all of that back.
- From then on, uninstalling removes what installers made here have installed.  A file the older version installed and the newer one doesn't is left, and the installation folder with it.  A script that wants such a file gone names it in `[InstallDelete]` or `[UninstallDelete]`.

Shortcuts and the uninstall entry go on working, since the paths are the same.  A program's own updater that runs its installer with Inno Setup's switches has nothing to change, though that has not yet been checked with one.

Going back is possible and leaves more behind.  An installer Inno Setup made, run over an installation made here, adds `unins001.exe` beside `unins000.exe` and points Windows' list at it.  Its uninstaller removes what it installed, and the entry.  `unins000.exe` is still in the folder and still works: run by hand, it removes the rest.

## Not built yet

- Restarting Windows at the end of an installation, with `/NORESTART` and `/RESTARTEXITCODE`.
- Checking `MinVersion` and `ArchitecturesAllowed` when setup starts.
