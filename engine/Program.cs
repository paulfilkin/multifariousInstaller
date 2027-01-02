using MultifariousInstaller.Engine.Ui;
using MultifariousInstaller.Setup.Code;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The setup engine's start (TDD 5).  The compiler makes an installer by adding the installer's data to the end of a
/// copy of this program.  At every start the program looks for that data in its own file and checks all of it
/// (TDD 7.2).  With good data it chooses who the installation is for and setup's language, asking each where the
/// script calls for it, and shows the wizard (TDD 5.1), which installs; with <c>/SILENT</c> or <c>/VERYSILENT</c> it
/// installs with no wizard (TDD 6.2).  An installation for all users needs administrator rights, and a setup
/// without them starts itself again with them (TDD 5.4).  With no data, or with data that is damaged, it reports
/// why, in its log too (TDD 6.5), and ends with Setup's exit code for failing to start (TDD 6.4).  A script's
/// <c>[Code]</c> is told of setup's start once all that is chosen, in the setup that installs, and of its end
/// however it ends (TDD 4.6).  With no data and an installation's record beside it, it is that installation's
/// uninstaller (TDD 5.3).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Before anything else: an installer is run from a downloads folder, where anybody's file can be, so what is
        // loaded from here on comes from Windows' system folder alone (TDD 5.4).  What is loaded before this line is
        // the project file's part.
        Win32.SetDefaultDllDirectories(Win32.LoadLibrarySearchSystem32);

        var line = SetupCommandLine.Parse(args);
        var state = Open(out var package);
        using (package)
        {
            if (line.Check) return Check(state, package);

            // The engine as a program that stays open, for a check (TDD 9.2): before anything else, since a copy of
            // it in an installation's folder would otherwise be that installation's uninstaller.
            if (line.CheckRunning is { } mark) return RunningCheck.Run(mark);

            // With no installer's data, beside an installation's record, it is that installation's uninstaller, which
            // answers /HELP with its own switches (TDD 6.7).
            if (state == PackageState.None && UninstallProgram.Find(line) is { } uninstaller) return UninstallProgram.Run(uninstaller, line, args);
            if (line.Help) return Help(line);

            var program = Environment.ProcessPath ?? "";
            if (state != PackageState.Good || package is null)
            {
                // The log has why, as it has for every other reason setup can't start (TDD 6.5): a download that
                // was cut short is a likely one, and a silent installation shows nothing.
                var damaged = state == PackageState.Damaged;
                return Logged(line, program, log =>
                {
                    log.Line(damaged ? "The installer's data is damaged, so setup can't start" : "This program holds no installer's data, so there is nothing to install");
                    return Stop(line, damaged ? EngineTexts.Damaged : EngineTexts.NoInstaller);
                });
            }

            if (line.CheckPages is not null) return PagePictures.Run(package, line, program);

            var data = package;
            if (line.ElevatedBy is { } by) return Elevated(data, line, program, by);

            return Logged(line, program, log => Install(data, line, program, log, original: null));
        }
    }

    /// <summary>
    /// The second of two setups (TDD 5.4): the one a setup without administrator rights started with them, to
    /// install for all users.  It goes on with the first one's log, in the language chosen there, and asks
    /// nothing that was asked there.  One that can't reach the first has neither, and ends.
    /// </summary>
    private static int Elevated(InstallerPackage package, SetupCommandLine line, string program, string by)
    {
        using var original = Elevation.Join(by);
        if (original is not null)
        {
            return Logged(line, program, log => Install(package, line, program, log, original), () => SetupLog.Continue(original.HandOver.Log));
        }

        // The file the command line names is the first setup's log too, so it is added to and not begun again.
        return Logged(line, program, log =>
        {
            log.Line("The setup that started this one with administrator rights can't be reached, so setup ends");
            return SetupExit.NotStarted;
        }, line.LogFile is { } file ? () => SetupLog.Continue(new LogHandOver(file, [], Keeps: false)) : null);
    }

    /// <summary>Setup itself, with its log round it (TDD 6.5): the log's first lines, the installation, the exit
    /// code.  A log that can't be made ends setup before anything else, as it does an installer Inno Setup made.
    /// What ends setup for its data, none or damaged, has the same log round it.</summary>
    /// <param name="open">Opens the log; left out, the one the command line calls for.</param>
    private static int Logged(SetupCommandLine line, string program, Func<SetupLog, int> setup, Func<SetupLog>? open = null)
    {
        var temporary = Path.GetTempPath();
        SetupLog log;
        try
        {
            log = open is null ? SetupStart.OpenLog(line, temporary, SetupLog.Setup) : open();
        }
        catch (IOException error)
        {
            // The file and Windows' own words for what went wrong: setup has no text of its own for this.
            return Stop(line, (line.LogFile ?? temporary) + "\r\n\r\n" + error.Message);
        }

        using (log)
        {
            SetupStart.Begin(log, SetupLog.Setup, program, line);
            return SetupStart.End(log, line, setup(log), temporary);
        }
    }

    /// <summary>
    /// Who the installation is for and its language, with administrator rights asked for where that needs them
    /// (TDD 5.4); then a running copy of the program, and the wizard or a silent installation.  The script's code is
    /// told of setup's start after all that is chosen, so it runs once, in the setup that installs.
    /// </summary>
    /// <param name="original">The setup that started this one with administrator rights, which chose the language
    /// and who to install for; null for a setup a person started.</param>
    private static int Install(InstallerPackage package, SetupCommandLine line, string program, SetupLog log, OriginalSetup? original)
    {
        var script = package.Script;

        // A very silent installation makes no window.
        if (!line.VerySilent && !Windows.Register()) return Stop(line, EngineTexts.CannotStart);

        // What earlier uninstallers left in the temporary folder: a program can't delete its own file (TDD 5.3).
        Uninstaller.ClearCopies(TemporaryFolders.ForThisProgram);

        bool allUsers;
        Language language;
        if (original is null)
        {
            if (Chosen(package, line, program, log, out allUsers, out language) is { } ended) return ended;
        }
        else
        {
            allUsers = true;
            language = package.Languages.FirstOrDefault(each => each.Name.Equals(original.HandOver.Language, StringComparison.OrdinalIgnoreCase))
                       ?? package.Languages[0];
            log.Line($"Install mode: {InstallMode.Described(allUsers)}, as the setup that started this one chose");
            log.Line($"Language: {language.Name}");

            // Windows gave none: its question about them is turned off, and this account has none of its own.
            if (!Environment.IsPrivilegedProcess) return Elevation.NoRights(line, language, log);
        }

        using var places = new WindowsPlaces(allUsers, program);

        // An application's id is the same in every language, so any language finds the installation before this one.
        var appId = UninstallEntry.AppId(script, new SetupConstants(places, package.Languages[0], line.Parameters));
        var previous = UninstallEntry.Read(places, appId);

        // The programs that run as the person who started setup, which a setup with administrator rights has the
        // setup that started it start: a [Run] entry marked postinstall, and the code's ExecAsOriginalUser.
        Func<ProgramToRun, ProgramStart>? start = original is null ? null : run =>
        {
            if (!run.AsOriginalUser) return Installer.Start(run);

            log.Line($"Asking the setup that started this one to start {run.Filename}, as the person who started it");
            return original.Start(run);
        };

        // The script's code (TDD 4.6).  The compiler makes no installer from code with an error in it.
        var boxes = new CodeBoxes(language.Message("SetupAppTitle"), SilentUi.Reading(language));
        SetupCode? code;
        try
        {
            code = SetupStart.Code(script, places, language, line, program, log, boxes.Ask, line.SuppressMessageBoxes ? null : boxes.Failure);
            if (code is not null && original is not null) code.Host.ExecAsOriginalUser = original.Exec;
        }
        catch (InvalidDataException error)
        {
            log.Line("The installer's [Code] can't be read: " + SetupLog.OneLine(error.Message));
            return Stop(line, EngineTexts.Damaged);
        }

        try
        {
            // InitializeSetup comes before the look for a running copy, and is not reported when it gives False.
            if (code is not null && !code.InitializeSetup())
            {
                log.Line("InitializeSetup did not give True, so setup ends");
                return SetupExit.NotStarted;
            }

            // A running copy of the program (TDD 6.3).
            var texts = new WizardTexts(script, language, new SetupConstants(places, language, line.Parameters));
            Func<string, string, bool>? ask = line.SuppressMessageBoxes
                ? null
                : (text, caption) => Win32.MessageBox(0, text, caption, Win32.MbOkCancel | Win32.MbIconError | Win32.MbSetForeground | SilentUi.Reading(language)) == Win32.IdOk;
            if (!SetupStart.NoCopyRuns(script, texts, ask, log)) return SetupExit.NotStarted;

            // What finds the running programs that use the installation's files, closes them and starts them again
            // (TDD 6.3): Windows' Restart Manager, for as long as setup runs.
            using var programs = new RestartManager();
            if (line.Silent)
            {
                return SilentSetup.Run(new SilentInstallation(package, places, language, previous, line, program) { Code = code, Programs = programs, Start = start },
                    new SilentUi(package, places, language, previous, line, program, log, boxes), log);
            }

            var wizard = new WizardWindow(package, places, language, previous, line, program, log, code: code, programs: programs, start: start);
            boxes.Owner = wizard.Window;
            return wizard.Run();
        }
        finally
        {
            // DeinitializeSetup, however setup ends, once InitializeSetup was called.
            boxes.Owner = 0;
            code?.DeinitializeSetup();
        }
    }

    /// <summary>
    /// What a setup a person started chooses before it installs (TDD 5.4), in this order: who the installation is
    /// for, from the script, the command line and an earlier installation (<see cref="InstallMode"/>); the language,
    /// asked for where the script calls for it; who the installation is for, asked where the script has it asked,
    /// in that language.  An installation for all users by a setup without administrator rights is then made by a
    /// copy of it started with them, and this setup ends with that one's exit code.
    /// </summary>
    /// <returns>Setup's exit code when it ends here; null when it goes on to install.</returns>
    private static int? Chosen(InstallerPackage package, SetupCommandLine line, string program, SetupLog log, out bool allUsers, out Language language)
    {
        var script = package.Script;
        language = package.Languages[0];

        // An earlier installation is looked for under both roots, by the application's id.
        using var looking = new WindowsPlaces(allUsers: false, program);
        var appId = UninstallEntry.AppId(script, new SetupConstants(looking, package.Languages[0], line.Parameters));
        var mode = InstallMode.Choose(script, line, everyone => UninstallEntry.Read(looking, appId, everyone) is not null);
        foreach (var text in mode.Log) log.Line(text);
        allUsers = mode.AllUsers;

        // A silent installation asks nothing about the language: it takes the one the dialog would have started on,
        // which is the earlier installation's where there is one.
        var earlier = UninstallEntry.Read(looking, appId, allUsers);
        var choice = SetupLanguage.Choose(script, package.Languages, line.Language, earlier?.Language, Win32.GetUserDefaultUILanguage());
        language = choice.Language;
        if (choice.Ask && !line.Silent)
        {
            var dialog = new LanguageDialog(choice.DialogLanguage, package.Languages, choice.Language);
            var chosen = dialog.Ask();
            dialog.Close();
            if (chosen is null)
            {
                log.Line("Cancelled in the language dialog");
                return SetupExit.CancelledBefore;
            }

            language = chosen;
        }

        log.Line($"Language: {language.Name}");

        // The question is asked of a silent installation too, as an installer Inno Setup made asks it (checked 1
        // January 2027), so a very silent one makes a window for it after all.
        if (mode.Ask)
        {
            if (!Windows.Register()) return Stop(line, EngineTexts.CannotStart);

            var name = new WizardTexts(script, language, new SetupConstants(looking, language, line.Parameters)).AppName;
            var question = new InstallModeDialog(language, name, mode.AllUsers, elevates: !Environment.IsPrivilegedProcess);
            var answer = question.Ask();
            question.Close();
            if (answer is null)
            {
                log.Line("Cancelled in the install mode question");
                return SetupExit.NotStarted;
            }

            allUsers = answer.Value;
            log.Line($"Answered: {InstallMode.Described(allUsers)}");
        }

        return allUsers && !Environment.IsPrivilegedProcess ? Elevation.Setup(program, line, language, log) : null;
    }

    /// <summary><c>/HELP</c> and <c>/?</c>: setup's switches, in English, and exit code 0 (TDD 6.1).</summary>
    private static int Help(SetupCommandLine line)
    {
        if (!line.SuppressMessageBoxes) Win32.MessageBox(0, EngineTexts.Help, EngineTexts.Title, Win32.MbOk | Win32.MbIconInformation);
        return SetupExit.Installed;
    }

    /// <summary>Reports why setup isn't starting, unless message boxes are not shown, and gives its exit code for
    /// that (TDD 6.4).</summary>
    private static int Stop(SetupCommandLine line, string text)
    {
        if (!line.SuppressMessageBoxes) Win32.MessageBox(0, text, EngineTexts.Title, Win32.MbOk | Win32.MbIconError);
        return SetupExit.NotStarted;
    }

    /// <summary>
    /// <c>/CHECK</c> (TDD 9.2): the self-check, and for an installer a read of every file in its data through to the
    /// end, as an installation would read them.  Nothing is shown.
    /// </summary>
    private static int Check(PackageState state, InstallerPackage? package)
    {
        var result = SelfCheck.Run();
        if (result != 0) return result;

        // An installer's code is read too: setup runs it from the lines in the data (TDD 4.6).
        return state switch
        {
            PackageState.None => 0,
            PackageState.Good => package!.ReadsBack() && ScriptCode.Read(package.Script).Program is not null ? 0 : 1,
            _ => 1,
        };
    }

    /// <summary>This program's own file, looked through for an installer's data.  A file that can't be read is
    /// reported as damaged.</summary>
    private static PackageState Open(out InstallerPackage? package)
    {
        package = null;
        var path = Environment.ProcessPath;
        if (path is null) return PackageState.Damaged;

        try
        {
            return InstallerPackage.Open(path, out package);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PackageState.Damaged;
        }
    }
}
