namespace MultifariousInstaller.Engine;

/// <summary>
/// The engine's own texts, in English.  Everything else it shows comes from the installer's message files.  These
/// are what it reports when it has no installer's data or record to take a text from, and the lists of setup's
/// switches and the uninstaller's (TDD 5).
/// </summary>
internal static class EngineTexts
{
    public const string Title = "Setup";

    /// <summary>What <c>/HELP</c> and <c>/?</c> show (TDD 6.1): the switches that do something, and the ones that
    /// are accepted for the tools that pass them.</summary>
    public const string Help =
        "Setup's switches:\r\n\r\n" +
        "/SILENT, /VERYSILENT\r\n" +
        "Install without the wizard: with the progress window, or with no window.\r\n\r\n" +
        "/SUPPRESSMSGBOXES\r\n" +
        "With one of those, show no message box.\r\n\r\n" +
        "/LOG, /LOG=\"file\"\r\n" +
        "Write a log: in the temporary folder, or to the file.\r\n\r\n" +
        "/DIR=\"folder\"\r\n" +
        "The folder to install into.\r\n\r\n" +
        "/GROUP=\"name\", /NOICONS\r\n" +
        "The Start menu folder's name, or no Start menu folder.\r\n\r\n" +
        "/TASKS=\"a,b\"\r\n" +
        "Tick these tasks and no others.\r\n\r\n" +
        "/MERGETASKS=\"a,!b\"\r\n" +
        "Tick these tasks as well, and untick the ones after an exclamation mark.\r\n\r\n" +
        "/LANG=name\r\n" +
        "The language.\r\n\r\n" +
        "/NOCANCEL\r\n" +
        "The installation can't be cancelled once it has begun.\r\n\r\n" +
        "/CLOSEAPPLICATIONS, /NOCLOSEAPPLICATIONS\r\n" +
        "Close the running programs that use the files to be installed, or leave them running.\r\n\r\n" +
        "/FORCECLOSEAPPLICATIONS, /NOFORCECLOSEAPPLICATIONS\r\n" +
        "Close a program that doesn't close when asked, or don't.\r\n\r\n" +
        "/RESTARTAPPLICATIONS, /NORESTARTAPPLICATIONS\r\n" +
        "Start the closed programs again afterwards, or start none.\r\n\r\n" +
        "/LOGCLOSEAPPLICATIONS\r\n" +
        "List in the log each file looked at for a program using it.\r\n\r\n" +
        "/ALLUSERS, /CURRENTUSER\r\n" +
        "Install for everyone who uses this computer, or for you only, where the installer allows the choice.\r\n\r\n" +
        "/NORESTART, /RESTARTEXITCODE=number, /SP-\r\n" +
        "Accepted. This version of setup has nothing for them to change.\r\n\r\n" +
        "/HELP, /?\r\n" +
        "Show this list.";

    /// <summary>What <c>/HELP</c> and <c>/?</c> show from an uninstaller (TDD 6.7): its own switches.</summary>
    public const string UninstallHelp =
        "The uninstaller's switches:\r\n\r\n" +
        "/SILENT, /VERYSILENT\r\n" +
        "Uninstall without the question: with the progress window, or with no window.\r\n\r\n" +
        "/SUPPRESSMSGBOXES\r\n" +
        "With one of those, show no message box.\r\n\r\n" +
        "/LOG, /LOG=\"file\"\r\n" +
        "Write a log: in the temporary folder, or to the file.\r\n\r\n" +
        "/NORESTART\r\n" +
        "Accepted. This version of the uninstaller has nothing for it to change.\r\n\r\n" +
        "/HELP, /?\r\n" +
        "Show this list.";

    public const string NoInstaller = "This program holds no installer.";
    public const string Damaged = "This installer is damaged, or was not downloaded completely. Download it again.";
    public const string CannotStart = "Setup could not make its window.";

    /// <summary>An uninstaller with no record it can read has no text in the installation's language either.</summary>
    public const string CannotUninstall =
        "The record of this installation is missing or damaged, so it can't be uninstalled. " +
        "To remove the application, delete its folder and its shortcuts.";

    /// <summary>An installation that was asked for without what it needs, which setup always gives.</summary>
    public const string CannotInstall = "Setup can't install from this installer.";
}
