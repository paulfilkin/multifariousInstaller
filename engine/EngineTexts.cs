using MultifariousInstaller.Setup.Install;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The engine's own texts, in English.  Everything else it shows comes from the installer's message files.  These
/// are what it reports when it has no installer's data or record to take a text from, and why it won't install from
/// an installer yet: each of those goes when the part it names is built (TDD 5.1), and its text with it.
/// </summary>
internal static class EngineTexts
{
    public const string Title = "Setup";
    public const string NoInstaller = "This program holds no installer.";
    public const string Damaged = "This installer is damaged, or was not downloaded completely. Download it again.";
    public const string CannotStart = "Setup could not make its window.";

    /// <summary>An uninstaller with no record it can read has no text in the installation's language either.</summary>
    public const string CannotUninstall =
        "The record of this installation is missing or damaged, so it can't be uninstalled. " +
        "To remove the application, delete its folder and its shortcuts.";

    /// <summary>Why setup won't install from an installer yet.</summary>
    public static string Refusal(InstallRefusal refusal) => refusal switch
    {
        InstallRefusal.Code or InstallRefusal.Check =>
            "This installer's script has a [Code] section, which this version of setup can't run yet.",
        InstallRefusal.Privileges =>
            "This installer installs for all users, which needs administrator rights. " +
            "This version of setup can't ask for them yet.",
        _ => "Setup can't install from this installer.",
    };
}
