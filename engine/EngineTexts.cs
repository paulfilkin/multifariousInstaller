using MultifariousInstaller.Setup.Install;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The engine's own texts, in English.  Everything else it shows comes from the installer's message files.  These
/// are what it reports when it has no installer's data to take a text from, and why it won't install from an
/// installer yet: each of those goes when the part it names is built (TDD 5.1), and its text with it.
/// </summary>
internal static class EngineTexts
{
    public const string Title = "Setup";
    public const string NoInstaller = "This program holds no installer.";
    public const string Damaged = "This installer is damaged, or was not downloaded completely. Download it again.";
    public const string CannotStart = "Setup could not make its window.";

    public const string CannotUninstallYet =
        "This version of setup can't uninstall yet. To remove the application, delete its folder and its shortcuts.";

    /// <summary>Why setup won't install from an installer, or over an installation, yet.</summary>
    public static string Refusal(InstallRefusal refusal) => refusal switch
    {
        InstallRefusal.Code or InstallRefusal.Check =>
            "This installer's script has a [Code] section, which this version of setup can't run yet.",
        InstallRefusal.InnoSetupInstallation =>
            "The application is installed already, by an installer made with Inno Setup. " +
            "This version of setup can't upgrade that installation yet.",
        InstallRefusal.Privileges =>
            "This installer installs for all users, which needs administrator rights. " +
            "This version of setup can't ask for them yet.",
        _ => "Setup can't install from this installer.",
    };
}
