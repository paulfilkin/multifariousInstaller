# Compiling from the command line

`mic.exe` compiles a script from a terminal, for a build or release tool.  It does the job Inno Setup's `ISCC.exe` does for the call such a tool makes: one script in, one installer out, and an exit code.

```
mic [switches] <script.iss>
```

## Getting it

`mic.exe` is installed with the application, in the same folder: `%LocalAppData%\Programs\multifariousInstaller` unless you chose another.  See [Getting started](Getting%20started.md#install-the-programs).

To build it from source without the application:

```powershell
dotnet publish cli\multifariousInstaller.Cli.csproj -c Release
```

The folder that makes is `cli\bin\Release\net10.0\win-x64\publish\`.  Point a build tool at that folder, or copy the folder whole:

| File | What it is |
|---|---|
| `mic.exe` | The compiler.  It needs no .NET where it runs |
| `multifariousInstaller.Engine.exe` | The setup engine, which every installer is a copy of |
| `Default.isl` and `Languages\` | Inno Setup's message files |
| `LICENSE` | multifariousInstaller's licence |
| `ThirdPartyNotices.txt`, `DotNet\` | What is included from others, with its licences: Inno Setup's message files, and .NET |

`mic.exe` looks for the engine and the message files beside itself and nowhere else.  Without the engine it ends with exit code 1.

## Switches

| Switch | Long form | What it does |
|---|---|---|
| `/D<name>[=<value>]` | `--define=<name>[=<value>]` | Defines a name before the script is read, as `#define` does |
| `/O<folder>` | `--output-dir=<folder>` | The folder for the installer, in place of the script's `OutputDir` |
| `/F<name>` | `--output-filename=<name>` | The installer's file name without `.exe`, in place of the script's `OutputBaseFilename` |
| `/Q` | `--quiet` | Prints errors only |
| `/Qp` | `--quiet-progress` | Prints errors and progress |
| `/?` | `--help` | Prints the switches and compiles nothing |
| | `--write-uninstaller=<file>` | Writes the script's uninstaller to the file, to be signed, and makes no installer |
| | `--signed-uninstaller=<file>` | Makes the installer with the uninstaller that was signed |

The last two are `mic.exe`'s own, and are explained under [Signing](#signing).

- A short form starts with `/` or `-`, in any case, with its value straight after it: `/DAppVersion=1.2.3`, `-oReleases`.
- A long form starts with `--`, in lower case, with its value after `=`.
- A switch can come before or after the script.  One given twice has its later value.
- A name defined with no value is there and empty, which is enough for `#ifndef`.

A script often leaves a value for the build to give:

```ini
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
```

```powershell
mic /DAppVersion=1.2.3 /OReleases /FSampleNotes-1.2.3 SampleNotes.iss
```

## Paths

- A script named without its folder is in the folder `mic` was started in.
- What the script names, its files, its icon and its included files, is found from the script's own folder, wherever `mic` was started.
- An output folder that is not a full path is taken from the folder `mic` was started in, and so is an uninstaller's file.
- An output name is taken as it is and `.exe` is added, so `/FSetup.exe` makes `Setup.exe.exe`.

## Signing

`mic.exe` signs nothing.  Sign the installer after it is made, with the tool that signs your programs.

That leaves the uninstaller, `unins000.exe`, which setup writes when it installs.  To have it signed too, compile in two runs and sign in between:

1. Write the uninstaller to a file.  Every check of a compile is made, and no installer is.

   ```powershell
   mic --write-uninstaller=Signing\unins000.exe SampleNotes.iss
   ```

2. Sign `Signing\unins000.exe`.
3. Make the installer with it.

   ```powershell
   mic --signed-uninstaller=Signing\unins000.exe SampleNotes.iss
   ```

4. Sign the installer.

Setup then installs the file you signed, byte for byte, and the copy the uninstaller runs from the temporary folder is the same file.  The installer grows by the size of the signature, a few kilobytes.

- **Give both runs the same switches**, and run them on the same computer with the same `mic.exe`.  The uninstaller has the script's icon and version details in it, so a new version needs a new one.
- **A file that doesn't fit is refused**, with exit code 2 and no installer: one that isn't there, one with no signature, and one that isn't this script's and this setup engine's uninstaller in everything but its signature.
- **Whether Windows trusts the signature is not checked.**  Check that with the tool that signs.
- **The setup engine can be signed** as well.  Its signature is left out of the installers made from it.
- The application can't do this.  It makes installers whose uninstaller is not signed.

## What it prints

To its output:

```
Compiling C:\Work\Sample\SampleNotes.iss
Compressing: 100 %
Installer: C:\Work\Sample\Output\SampleNotesSetup.exe (3,868,584 bytes, 0.2 s)
```

Your size and time will differ.  `Compressing` is printed each time the compressing passes another tenth.  With `--write-uninstaller` nothing is compressed, and the last line is `Uninstaller:` with that file.

A script with no `AppPublisher` has a warning just before the last line.  The installer is made and the exit code is 0:

```
C:\Work\Sample\SampleNotes.iss: Warning: [Setup] has no AppPublisher. The installer's version details have no company name.
```

To its error output, the script's errors together and then how many there were:

```
C:\Work\Sample\SampleNotes.iss(18): The [Setup] directive 'LicenseFile' is not supported.
C:\Work\Sample\SampleNotes.iss(34): The flag 'unticked' is not supported in [Tasks].
2 errors. No installer is made.
```

An error is `file(line): message`, or `file: message` for one about a file as a whole.  Both outputs are UTF-8, and the texts are English.

`/Q` prints nothing to the output.  `/Qp` prints the progress alone.  Neither prints a warning.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | An installer was made, the uninstaller was written, or `/?` printed the switches |
| 1 | The command line can't be used, the setup engine is not beside the program, or the compiler itself failed |
| 2 | The script doesn't compile, the script isn't there, the signed uninstaller can't be used, or Ctrl+C stopped the compile |

With exit code 2 no installer is left, whole or part.  An installer from an earlier compile is left as it was.

## Switches that are refused

Every other switch in Inno Setup's help for its compiler and its preprocessor is refused by name, with exit code 1.  None is passed over:

- sign tools, compiling without signing, and leaving out the check of signatures;
- compiling without compression;
- messages as JSON lines;
- the preprocessor's output alone, and turning the output on or off;
- the compiler's version alone;
- folders and files to include, and the preprocessor's options;
- a script read from standard input.

A switch that isn't known, no script, and more than one script are refused the same way:

```
/Sx=y: a sign tool is not supported.
mic /? lists the switches.
```

## Where it differs from ISCC.exe

Compared with `ISCC.exe` 6.5.4, given the same command lines.  The exit codes, where the installer goes, defines, `/O`, `/F` and `/Q` came out the same.  These differ:

| | `ISCC.exe` 6.5.4 | `mic.exe` |
|---|---|---|
| The long forms | Not known | Taken |
| `/?` | The switches on the error output, exit code 1 | The switches on the output, exit code 0 |
| Errors | The first one, as `Error on line n in file: message` | All that one compile finds, as `file(line): message` |
| A banner, and a line for each step and file | Printed | Not printed |

A tool that reads the compiler's output for errors needs to know the third row.  One that goes by the exit code needs no change.
