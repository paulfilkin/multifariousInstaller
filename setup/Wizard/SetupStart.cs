using System.Globalization;
using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Install;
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
        _ => NotStarted,
    };
}

/// <summary>What setup looks at before it shows anything (TDD 5.1), and how it begins and ends its log (TDD 6.5).</summary>
[SupportedOSPlatform("windows")]
public static class SetupStart
{
    /// <summary>
    /// Why setup won't install from a script yet, whatever the computer: it has <c>[Code]</c> or a <c>Check</c>,
    /// which nothing runs, or it is not <c>PrivilegesRequired=lowest</c>, and setup can't ask for administrator
    /// rights yet.  Inno Setup's default for <c>PrivilegesRequired</c> is <c>admin</c>, so a script without the
    /// directive is refused too.
    /// </summary>
    public static InstallRefusal Refusal(ScriptModel script)
    {
        var refusal = Installer.Refusal(script);
        if (refusal != InstallRefusal.None) return refusal;

        return string.Equals(script.Directive("PrivilegesRequired"), "lowest", StringComparison.OrdinalIgnoreCase)
            ? InstallRefusal.None
            : InstallRefusal.Privileges;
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
        Func<string, bool>? exists = null)
    {
        var mutexes = Mutexes(script);
        while (mutexes.FirstOrDefault(exists ?? MutexExists) is { } found)
        {
            log.Line($"The application is running: its mutex {found} is there (AppMutex)");
            if (ask is null)
            {
                log.Line("Nothing is asked, so setup ends");
                return false;
            }

            if (!ask(texts.Message("SetupAppRunningError", texts.AppName), texts.Message("SetupAppTitle")))
            {
                log.Line("Answered: Cancel");
                return false;
            }

            log.Line("Answered: OK, so setup looks again");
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
