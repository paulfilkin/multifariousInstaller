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
/// (TDD 7.2).  With good data it chooses setup's language, asking where the script calls for it, and shows the
/// wizard (TDD 5.1), which installs; with <c>/SILENT</c> or <c>/VERYSILENT</c> it installs with no wizard (TDD 6.2).
/// With no data, with data that is damaged, or with an installer it can't install from yet, it reports why, in its
/// log too (TDD 6.5), and ends with Setup's exit code for failing to start (TDD 6.4).  A script's <c>[Code]</c> is told of setup's start once
/// the language is chosen, which is after the language dialog where there is one, and of its end however it ends
/// (TDD 4.6).  With no data and an installation's record beside it, it is that installation's uninstaller (TDD 5.3).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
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
            return Logged(line, program, log => Install(data, line, program, log));
        }
    }

    /// <summary>Setup itself, with its log round it (TDD 6.5): the log's first lines, the installation, the exit
    /// code.  A log that can't be made ends setup before anything else, as it does an installer Inno Setup made.
    /// What ends setup for its data, none or damaged, has the same log round it.</summary>
    private static int Logged(SetupCommandLine line, string program, Func<SetupLog, int> setup)
    {
        var temporary = Path.GetTempPath();
        SetupLog log;
        try
        {
            log = SetupStart.OpenLog(line, temporary, SetupLog.Setup);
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

    /// <summary>What stops setup before anything is shown, the language, a running copy of the program, then the
    /// wizard or a silent installation.</summary>
    private static int Install(InstallerPackage package, SetupCommandLine line, string program, SetupLog log)
    {
        var script = package.Script;
        if (SetupStart.Refusal(script) is var refusal and not InstallRefusal.None)
        {
            log.Line($"Setup won't install from this installer: {refusal}");
            return Stop(line, Application(package) + "\r\n\r\n" + EngineTexts.Refusal(refusal));
        }

        // A very silent installation makes no window.
        if (!line.VerySilent && !Windows.Register()) return Stop(line, EngineTexts.CannotStart);

        // What earlier uninstallers left in the temporary folder: a program can't delete its own file (TDD 5.3).
        Uninstaller.ClearCopies(Path.GetTempPath());

        using var places = new WindowsPlaces(allUsers: false, program);

        // An application's id is the same in every language, so any language finds the installation before this one.
        var appId = UninstallEntry.AppId(script, new SetupConstants(places, package.Languages[0], line.Parameters));
        var previous = UninstallEntry.Read(places, appId);

        // A silent installation asks nothing: it takes the language the dialog would have started on.
        var choice = SetupLanguage.Choose(script, package.Languages, line.Language, previous?.Language, Win32.GetUserDefaultUILanguage());
        var language = choice.Language;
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

        // The script's code (TDD 4.6).  The compiler makes no installer from code with an error in it.
        var boxes = new CodeBoxes(language.Message("SetupAppTitle"), SilentUi.Reading(language));
        SetupCode? code;
        try
        {
            code = SetupStart.Code(script, places, language, line, program, log, boxes.Ask, line.SuppressMessageBoxes ? null : boxes.Failure);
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
                return SilentSetup.Run(new SilentInstallation(package, places, language, previous, line, program) { Code = code, Programs = programs },
                    new SilentUi(package, places, language, previous, line, program, log, boxes), log);
            }

            var wizard = new WizardWindow(package, places, language, previous, line, program, log, code: code, programs: programs);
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

    /// <summary>The application's name and version as the script has them.</summary>
    private static string Application(InstallerPackage package) =>
        package.Script.Directive("AppVerName")
        ?? $"{package.Script.Directive("AppName")} {package.Script.Directive("AppVersion")}".Trim();
}
