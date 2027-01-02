# The application

`multifariousInstaller.exe` is where a script is edited and compiled.  [Getting started](Getting%20started.md) has how to build it.

<p align="center">
  <img src="images/application.png" alt="The application with a sample script open: the top bar with the script's name and the Open, Save, Compile and menu buttons; the script with line numbers and colours; the compiler's output below it; and the status bar with the caret's line and column">
</p>

## The window

| Part | What is in it |
|---|---|
| Top bar | The program's name, the script's name, then Open, Save, Compile and the menu |
| The bar above the editor | Find, Replace or Go to line, when one of them is open |
| The editor | The script, with line numbers |
| The output | The compiler's lines, once a compile has opened it |
| Status bar | What last happened, the caret's line and column, and the program's version |

The menu has New, Open, Recent, Save, Save as, Find, Replace, Go to line, Compile, Output, About and Exit.

## One script to a window

A window holds one script, and there are no tabs.  It opens on a new script that has not been saved.

Opening another script takes its place: from the menu, the Recent list, a file dropped on the window, or a path given when the program is started.  Where the script in the window has unsaved changes, the application asks first, with Save, Don't save and Cancel.  Closing the window asks the same.

To have two scripts open, start the program twice.

The script's name is in the top bar and the title bar, with a mark while it has unsaved changes.  Recent keeps the ten scripts opened or saved last.

## Opening and saving

- **A script is UTF-8**, with or without a byte-order mark.  Any other file is refused with the compiler's own error, since the compiler would refuse it too.
- **A save keeps the file as it was found**: its byte-order mark, and its line ending.  A file with more than one line ending is saved with the one most of its lines have.
- **A save asks first** when another program has written the file since it was opened or saved here.

## The editor

The script is coloured by the compiler's own rules, in eight kinds:

| Kind | Example |
|---|---|
| A section's heading | `[Setup]` |
| A directive's or a parameter's name | `AppName`, `Source` |
| A constant | `{app}`, `{cm:LaunchProgram}` |
| A comment | `; for the wizard` |
| A preprocessor line, and each `{#Name}` | `#define AppName "Sample Notes"` |
| In `[Code]`: Pascal's own words | `begin`, `if`, `function` |
| In `[Code]`: strings | `'Sample Notes'` |
| In `[Code]`: numbers | `42`, `$0002` |

The colouring shows what a line is, not whether it is supported.  The compiler reports that.

Tab types two spaces, and Enter keeps the line's indent.  Lines don't wrap.  Undo, the clipboard and selection work as they do in any Windows text box, and a screen reader reads the script as one.

## Find, Replace and Go to line

<p align="center">
  <img src="images/find-and-replace.png" alt="The bar above the editor with Replace open: a box for the text to find and one for the replacement, Match case, Whole word, previous and next, a count of 21 matches, Replace and Replace all.  In the script the match is filled in orange, with a pointer beside its line number">
</p>

| Command | Key | What it does |
|---|---|---|
| Find | Ctrl+F | Selects the next match from the caret as you type, going round at the end, and counts the matches |
| Find next, Find previous | F3, Shift+F3 | Moves between matches, from the bar or from the editor |
| Replace | Ctrl+H | Adds a replacement, with Replace and Replace all |
| Go to line | Ctrl+G | Takes a line number |

- The match is filled in a colour of its own, with a pointer beside its line's number, so it stands out from an ordinary selection.
- **Match case** and **Whole word** narrow the search.  What is looked for is plain text: there are no patterns.
- **Replace all** is one step to Undo.
- Esc, with the keyboard in the bar, closes it and gives the keyboard back to the editor.

## Compile

Compile is the triangle in the top bar, the menu's Compile, and Ctrl+F9.

1. The script is saved first, because the compiler reads the file.  A script that has never been saved is asked about, and nothing is compiled if you cancel.
2. The compile runs on another thread.  The editor stays usable, but a change made while it runs is not in the installer.
3. While it runs, the button is Stop.  Stop cancels the compile, and no new installer is made, whole or part.  One from an earlier compile is left as it was.  The compile ends within a moment.
4. The status bar reports the result: the installer made, with or without warnings, or how many errors there were.

The installer goes where the script puts it: the `Output` folder beside the script, unless `OutputDir` names another.  What the script names is found from the script's own folder.

## The output

The output opens below the editor when a compile starts.  Its lines are the ones `mic.exe` prints:

```
Compiling C:\Work\Sample\SampleNotes.iss
Compressing: 100 %
Installer: C:\Work\Sample\Output\SampleNotesSetup.exe (3,868,584 bytes, 0.2 s)
```

Your size and time will differ.

- **While a compile runs** the header has a progress bar, the percentage and Stop.
- **Once an installer is made** it has **Run the installer**, which starts it, and **Show in folder**, which opens its folder in Explorer with the file selected.
- The copy button in the header copies every line.  Ctrl+C copies the selected ones.
- The bar between the editor and the output is reached with Tab and moved with the arrow keys, or dragged.  The height is remembered.
- The output's close button closes it, and the menu's Output item brings it back.

## Going to an error

Errors are in the colour for errors, each as `file(line): message`, followed by how many there were.  The first is selected when the compile ends, and the keyboard stays where it was, so you can go on typing.

Double-click an error, or press Enter on it once the keyboard is in the output, which F6 moves it to:

- **An error in the script in the window** moves the caret to its line, with a pointer beside the line's number until the caret leaves the line or the text changes.
- **An error in a file the script includes** opens that file at the line, in a window of its own.  The script that was compiled stays where it is, with its output.
- **An error about the script as a whole**, such as a directive that is missing, has no line and gives the keyboard to the editor.

A warning is in a colour of its own, as `file(line): Warning: message`, and is gone to in the same way.  It doesn't stop the installer being made.  There is one: a script with no `AppPublisher`, whose installer has no company name in its version details.

## Zoom and themes

- **Zoom** goes from 50 % to 300 %, with Ctrl+Plus, Ctrl+Minus and Ctrl+0, or Ctrl with the mouse wheel.  It covers everything between the top bar and the status bar, and every other window, and is remembered.  Windows' own text size is applied on top of it.
- **The theme** is light or dark, as Windows is set when the application starts.  With one of Windows' contrast themes on, the application takes Windows' own colours, and follows a change to them while it runs.
- **The window's place and size** are remembered, on a computer with several monitors too.

There is no settings window yet, and the interface is in English.

## The keyboard

| Command | Key |
|---|---|
| New, Open, Save, Save as | Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S |
| Find, Replace, Go to line | Ctrl+F, Ctrl+H, Ctrl+G |
| Find next, Find previous | F3, Shift+F3 |
| Compile | Ctrl+F9 |
| Move on to the next part of the window | F6 |
| Zoom in, out, to 100 % | Ctrl+Plus, Ctrl+Minus, Ctrl+0 |

Each works wherever the keyboard is in the window.

Tab types in the editor, so F6 is how the keyboard leaves it: from the editor to the top bar, then to the bar above the editor when it is open, then to the output when that is open, then back to the editor.  Shift+Tab leaves the editor backwards.

## Starting it with a script

```powershell
multifariousInstaller.exe C:\Work\Sample\SampleNotes.iss
```

| Argument | What it does |
|---|---|
| A script's path | Opens the script |
| `--line <n>` | Goes to that line of it |
| `--engine <file>` | Uses that setup engine, in place of the one beside the program.  For a build that was not published, which has none |
| `--check` | Shows nothing, and ends with exit code 0 when the application, `mic.exe` and the setup engine beside it work, or 1 when one doesn't.  It compiles a small script with each in the temporary folder, and deletes what it made |
