using System.Globalization;
using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>How setup ends: its exit codes (TDD 6.4), which are Inno Setup's.</summary>
public static class SetupExit
{
    public const int Installed = 0;

    /// <summary>Setup could not start, or won't install from this installer yet: also a folder it can't install
    /// into, a log it can't make, and a copy of the program that is running and was not closed.</summary>
    public const int NotStarted = 1;

    /// <summary>Cancelled before installing began.</summary>
    public const int CancelledBefore = 2;

    /// <summary>A fatal error while moving on to installing: the script's code failed in
    /// <c>CurStepChanged(ssInstall)</c>, as in an installer Inno Setup made (checked 31 December 2026).</summary>
    public const int FailedPreparing = 3;

    /// <summary>A fatal error while installing.</summary>
    public const int FailedInstalling = 4;

    /// <summary>Cancelled while installing, which the fixed answer to a file that can't be written does too.</summary>
    public const int CancelledInstalling = 5;

    /// <summary>The exit code for the way an installation ended.</summary>
    public static int For(InstallOutcome outcome) => outcome switch
    {
        InstallOutcome.Installed => Installed,
        InstallOutcome.Cancelled => CancelledInstalling,
        InstallOutcome.Failed => FailedInstalling,
        InstallOutcome.StoppedByCode => FailedPreparing,
        _ => NotStarted,
    };
}

/// <summary>What setup looks at before it shows anything (TDD 5.1), and how it begins and ends its log (TDD 6.5).</summary>
[SupportedOSPlatform("windows")]
public static class SetupStart
{
    /// <summary>
    /// Why setup won't install from a script yet, whatever the computer: it is not
    /// <c>PrivilegesRequired=lowest</c>, and setup can't ask for administrator rights yet.  Inno Setup's default for
    /// <c>PrivilegesRequired</c> is <c>admin</c>, so a script without the directive is refused too.
    /// </summary>
    public static InstallRefusal Refusal(ScriptModel script) =>
        string.Equals(script.Directive("PrivilegesRequired"), "lowest", StringComparison.OrdinalIgnoreCase)
            ? InstallRefusal.None
            : InstallRefusal.Privileges;

    /// <summary>
    /// The script's code for setup to run (TDD 4.6), with what it has of setup before the wizard's choices are
    /// there: the command line, the log, and constants without an installation folder.  Null for a script without
    /// code.
    /// </summary>
    /// <param name="messageBox">Shows what <c>MsgBox</c> is given, with Windows' numbers for the buttons, and gives
    /// the number of the one pressed.</param>
    /// <param name="show">Shows a failure in the code; null when message boxes are not shown.</param>
    /// <exception cref="InvalidDataException">The code has an error, so the installer's data is not what the
    /// compiler made.</exception>
    public static SetupCode? Code(ScriptModel script, IInstallPlaces places, Language language, SetupCommandLine line, string program,
        SetupLog log, Func<string, int, int> messageBox, Action<string>? show)
    {
        var host = new SetupCodeHost(places, program, line.Arguments)
        {
            Silent = line.Silent,
            Expand = text => new SetupConstants(places, language, line.Parameters).Expand(text),
            MessageBox = messageBox,
            Log = text => log.Line("[Code] " + text),
            MutexExists = MutexExists,
        };
        return SetupCode.From(script.Code, host, log.Line, show);
    }

    /// <summary>
    /// The script's code for the uninstaller to run (TDD 4.6), from the installation's record: <c>{app}</c>,
    /// <c>{group}</c> and the custom messages are the record's.  Null for a record without code.
    /// </summary>
    /// <param name="line">The uninstaller's command line.  The two switches an uninstaller gives its copy are not
    /// among what <c>ParamCount</c> counts.</param>
    /// <param name="program">The uninstaller in the installation folder, which is <c>ParamStr(0)</c>.</param>
    /// <exception cref="InvalidDataException">The code has an error, so the record is not one setup wrote.</exception>
    public static SetupCode? UninstallCode(UninstallRecord record, IInstallPlaces places, SetupCommandLine line, string program,
        SetupLog log, Func<string, int, int> messageBox, Action<string>? show)
    {
        string[] own = ["/" + SetupCommandLine.CopyOfSwitch + "=", "/" + SetupCommandLine.StartedBySwitch + "="];
        var host = new SetupCodeHost(places, program,
            [.. line.Arguments.Where(argument => !own.Any(mark => argument.StartsWith(mark, StringComparison.OrdinalIgnoreCase)))])
        {
            Uninstalling = true,
            Silent = line.Silent,
            Expand = Uninstaller.Expander(record, places, line.Parameters),
            MessageBox = messageBox,
            Log = text => log.Line("[Code] " + text),
            MutexExists = MutexExists,
        };
        return SetupCode.From(record.Code, host, log.Line, show);
    }

    /// <summary>The mutexes <c>AppMutex</c> names, which can be several with commas between them.</summary>
    public static IReadOnlyList<string> Mutexes(ScriptModel script) =>
        (script.Directive("AppMutex") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Whether a mutex of this name is there: a program that makes one is running.  One that is there and
    /// can't be opened is there all the same.</summary>
    public static bool MutexExists(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out var mutex)) return false;

            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or WaitHandleCannotBeOpenedException)
        {
            // No mutex can have this name, or something else has it.
            return false;
        }
    }

    /// <summary>
    /// <c>AppMutex</c> (TDD 6.3): while a mutex the script names is there, the program is running, and setup asks
    /// the person to close it: OK looks again, Cancel leaves setup.  With no question to ask, which is a silent
    /// installation with <c>/SUPPRESSMSGBOXES</c>, a running copy ends setup at once.  Either way setup then ends
    /// with exit code 1 and has changed nothing, as an installer Inno Setup made does (checked 31 December 2026).
    /// </summary>
    /// <param name="ask">Shows the text with OK and Cancel, and gives true for OK; null when nothing may be asked.</param>
    /// <param name="exists">Whether a mutex is there, for a test; left out, Windows is asked.</param>
    /// <returns>True when no copy is running and setup can go on.</returns>
    public static bool NoCopyRuns(ScriptModel script, WizardTexts texts, Func<string, string, bool>? ask, SetupLog log,
        Func<string, bool>? exists = null) =>
        NoCopyRuns(Mutexes(script), texts.Message("SetupAppRunningError", texts.AppName), texts.Message("SetupAppTitle"), "setup", ask, log, exists);

    /// <summary>
    /// The same look for the uninstaller (TDD 5.3), from the mutexes, the text and the title its record has.  It
    /// ends with exit code 1 and has removed nothing, as an uninstaller Inno Setup made does (checked 1 January
    /// 2027).
    /// </summary>
    /// <param name="mutexes">The mutexes to look for.</param>
    /// <param name="text">What is asked, in the installation's language.</param>
    /// <param name="who">What ends or looks again, for the log: "setup" or "the uninstaller".</param>
    /// <param name="ask">Shows the text with OK and Cancel, and gives true for OK; null when nothing may be asked.</param>
    /// <param name="exists">Whether a mutex is there, for a test; left out, Windows is asked.</param>
    /// <returns>True when no copy is running.</returns>
    public static bool NoCopyRuns(IReadOnlyList<string> mutexes, string text, string title, string who, Func<string, string, bool>? ask,
        SetupLog log, Func<string, bool>? exists = null)
    {
        while (mutexes.FirstOrDefault(exists ?? MutexExists) is { } found)
        {
            log.Line($"The application is running: its mutex {found} is there (AppMutex)");
            if (ask is null)
            {
                log.Line($"Nothing is asked, so {who} ends");
                return false;
            }

            if (!ask(text, title))
            {
                log.Line("Answered: Cancel");
                return false;
            }

            log.Line($"Answered: OK, so {who} looks again");
        }

        return true;
    }

    /// <summary>
    /// The log a command line calls for.  <c>/LOG</c> opens a file.  Without it a silent installation keeps its
    /// lines in case it fails (<see cref="End"/>), and anything else keeps no log.
    /// </summary>
    /// <param name="kind"><see cref="SetupLog.Setup"/> or <see cref="SetupLog.Uninstall"/>.</param>
    /// <exception cref="IOException">The log's file could not be made.  Its message is Windows' own words for why.</exception>
    public static SetupLog OpenLog(SetupCommandLine line, string temporaryFolder, string kind)
    {
        if (line.Log) return SetupLog.Open(line.LogFile, temporaryFolder, kind);
        return line.Silent && kind == SetupLog.Setup ? SetupLog.Kept() : SetupLog.None();
    }

    /// <summary>The log's first lines: the program, its switches, and the account it runs as, so an installation
    /// made in the wrong account shows at once (TDD 6.6).  A password on the command line is not written.</summary>
    public static void Begin(SetupLog log, string kind, string program, SetupCommandLine line)
    {
        log.Line($"{kind} started: {program}");
        log.Line("Command line: " + (line.Arguments.Count > 0 ? string.Join(" ", line.Arguments.Select(Shown)) : "(none)"));
        log.Line($"Account: {Environment.UserName}, {(Environment.IsPrivilegedProcess ? "elevated" : "not elevated")}");
        log.Line($"Windows: {Environment.OSVersion.Version}");
    }

    /// <summary>
    /// The log's last line, the exit code.  A silent installation that fails without <c>/LOG</c> writes the lines
    /// it kept to a file in the temporary folder, so a failed deployment always leaves a log.
    /// </summary>
    /// <returns>The exit code, as it was given.</returns>
    public static int End(SetupLog log, SetupCommandLine line, int exitCode, string temporaryFolder)
    {
        log.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {exitCode}"));
        if (exitCode != SetupExit.Installed && line.Silent) log.Save(temporaryFolder, SetupLog.Setup);
        return exitCode;
    }

    private static string Shown(string argument) =>
        argument.StartsWith("/PASSWORD=", StringComparison.OrdinalIgnoreCase) ? argument[..10] + "***"
        : argument.Contains(' ') ? "\"" + argument + "\""
        : argument;
}
