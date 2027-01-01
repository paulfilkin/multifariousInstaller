using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>Who an installation is for, and whether to ask.</summary>
/// <param name="AllUsers">True for everyone who uses the computer, false for the person running setup.  With
/// <paramref name="Ask"/> it is the recommended choice, which the question puts first.</param>
/// <param name="Ask">Show the question.</param>
/// <param name="Log">Lines for the log (TDD 6.5), in English: what was taken and why.</param>
public sealed record InstallModeChoice(bool AllUsers, bool Ask, IReadOnlyList<string> Log);

/// <summary>
/// Who an installation is for (TDD 5.4).  The script's own way is <c>PrivilegesRequired</c>: <c>lowest</c> for the
/// person running setup, <c>admin</c> for everyone who uses the computer, which is Inno Setup's default, so a script
/// without the directive installs for everyone.  <c>PrivilegesRequiredOverridesAllowed</c> lets that be changed:
/// <c>commandline</c> by <c>/ALLUSERS</c> and <c>/CURRENTUSER</c>, and <c>dialog</c> by those and by a question.
/// In order: a switch the script allows; the way an earlier installation was made, where the question is allowed
/// and <c>UsePreviousPrivileges</c> is not <c>no</c>; the question, or with <c>/SUPPRESSMSGBOXES</c> its recommended
/// choice, which is the script's own way; the script's own way.  A silent installation is asked too, as by an
/// installer Inno Setup made (checked 1 January 2027).
/// </summary>
public static class InstallMode
{
    /// <summary>The script's own way: true for everyone who uses the computer.</summary>
    public static bool ScriptsOwn(ScriptModel script) =>
        !string.Equals(script.Directive("PrivilegesRequired"), "lowest", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the script lets the person be asked (<c>dialog</c>).</summary>
    public static bool AllowsQuestion(ScriptModel script) => Allows(script, "dialog");

    /// <summary>Whether the script lets <c>/ALLUSERS</c> and <c>/CURRENTUSER</c> choose: <c>commandline</c>, and
    /// <c>dialog</c>, which allows them too.</summary>
    public static bool AllowsSwitches(ScriptModel script) => Allows(script, "commandline") || AllowsQuestion(script);

    /// <summary>Whether an earlier installation's way is taken without asking (<c>UsePreviousPrivileges</c>, which
    /// is <c>yes</c> where a script doesn't set it).</summary>
    public static bool UsesEarlier(ScriptModel script) => script.Flag("UsePreviousPrivileges", whenNotSet: true);

    /// <summary>The words the log has for a way of installing.</summary>
    public static string Described(bool allUsers) => allUsers ? "for all users" : "for the person running setup";

    /// <param name="installed">Whether an earlier installation of the application is there: given true, one for
    /// everyone who uses the computer; given false, one of the person running setup.  Asked only where the answer
    /// is needed.</param>
    public static InstallModeChoice Choose(ScriptModel script, SetupCommandLine line, Func<bool, bool> installed)
    {
        var own = ScriptsOwn(script);
        var log = new List<string>();

        // Both switches together: the first in Inno Setup's list of them.
        if (line.AllUsers || line.CurrentUser)
        {
            var given = line.AllUsers ? "/ALLUSERS" : "/CURRENTUSER";
            if (AllowsSwitches(script))
            {
                log.Add($"Install mode: {Described(line.AllUsers)} ({given})");
                return new InstallModeChoice(line.AllUsers, false, log);
            }

            log.Add($"{given} is passed over: the script doesn't allow it (PrivilegesRequiredOverridesAllowed)");
        }

        if (AllowsQuestion(script))
        {
            if (UsesEarlier(script))
            {
                // The script's own way first, where the application is installed both ways.
                foreach (var way in new[] { own, !own })
                {
                    if (!installed(way)) continue;

                    log.Add($"Install mode: {Described(way)}, as the earlier installation is");
                    return new InstallModeChoice(way, false, log);
                }
            }

            if (!line.SuppressMessageBoxes)
            {
                log.Add($"Install mode: the script has the person asked, and recommends {Described(own)}");
                return new InstallModeChoice(own, true, log);
            }

            log.Add($"Install mode: {Described(own)}, the recommended choice, as message boxes are not shown");
            return new InstallModeChoice(own, false, log);
        }

        log.Add($"Install mode: {Described(own)} (the script's PrivilegesRequired)");
        return new InstallModeChoice(own, false, log);
    }

    private static bool Allows(ScriptModel script, string word) =>
        (script.Directive("PrivilegesRequiredOverridesAllowed") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Contains(word, StringComparer.OrdinalIgnoreCase);
}
