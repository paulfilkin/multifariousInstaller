using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>How setup ends: its exit codes (TDD 6.4), which are Inno Setup's.</summary>
public static class SetupExit
{
    public const int Installed = 0;

    /// <summary>Setup could not start, or won't install from this installer yet.</summary>
    public const int NotStarted = 1;

    /// <summary>Cancelled before installing began.</summary>
    public const int CancelledBefore = 2;

    /// <summary>A fatal error while installing.</summary>
    public const int FailedInstalling = 4;

    /// <summary>Cancelled while installing.</summary>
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

/// <summary>What setup looks at before it shows anything (TDD 5.1).</summary>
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
}
