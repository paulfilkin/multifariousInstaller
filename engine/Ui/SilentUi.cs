using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// What a silent installation shows (TDD 6.2).  What it does and when it asks is the library's
/// (<see cref="SilentSetup"/>); this is the showing: Windows' own message boxes, and for <c>/SILENT</c> the wizard's
/// window with the Installing page alone.  A <c>/VERYSILENT</c> installation has no window, and runs where it stands.
/// </summary>
/// <param name="boxes">The message boxes of the script's code, which belong to the window while it is there.</param>
internal sealed class SilentUi(InstallerPackage package, IInstallPlaces places, Language language, PreviousInstallation? previous,
    SetupCommandLine line, string setupProgram, SetupLog log, CodeBoxes? boxes = null) : ISilentUi, IInstallEvents
{
    private readonly string title = new WizardTexts(package.Script, language, new SetupConstants(places, language, line.Parameters)).WindowTitle;

    public void Tell(string text, bool error) =>
        Win32.MessageBox(0, text, title, Win32.MbOk | (error ? Win32.MbIconError : Win32.MbIconWarning) | Win32.MbSetForeground | Reading(language));

    public bool Ask(string text, string caption) =>
        Win32.MessageBox(0, text, caption, Win32.MbYesNo | Win32.MbIconQuestion | Win32.MbDefaultButton2 | Win32.MbSetForeground | Reading(language)) == Win32.IdYes;

    public InstallResult Install(Func<IInstallEvents, CancellationToken, InstallResult> installation)
    {
        if (!line.VerySilent)
        {
            var window = new WizardWindow(package, places, language, previous, line, setupProgram, log, [WizardPage.Installing]);
            if (boxes is not null) boxes.Owner = window.Window;
            try
            {
                return window.RunAlone(installation);
            }
            finally
            {
                if (boxes is not null) boxes.Owner = 0;
            }
        }

        try
        {
            return installation(this, CancellationToken.None);
        }
        catch (Exception error)
        {
            // Nothing the installation doesn't deal with should get here; if something does, it is reported
            // like any other failure.
            return new InstallResult(InstallOutcome.Failed) { Error = error.Message };
        }
    }

    // What a very silent installation tells and asks: it has nothing to show how far it is on.

    void IInstallEvents.Status(string text)
    {
    }

    void IInstallEvents.Writing(string path)
    {
    }

    void IInstallEvents.Progress(InstallProgress progress)
    {
    }

    FileAnswer IInstallEvents.Ask(FileProblem problem) => AboutFile(0, problem, title, language);

    void IInstallEvents.Notice(string message) => Tell(message, error: false);

    /// <summary>
    /// A file that can't be written: Windows' own three buttons, as Inno Setup had them for years.  Retry tries
    /// again (and takes the read-only mark off a file that has it), Ignore leaves the file out, Abort cancels.  A
    /// running program that can't be closed is asked about the same way, with no file to name (TDD 6.3).
    /// </summary>
    /// <param name="owner">The window the box belongs to, or 0 for none.</param>
    public static FileAnswer AboutFile(nint owner, FileProblem problem, string title, Language language)
    {
        var text = problem.Path.Length > 0 ? problem.Path + "\r\n\r\n" + problem.Message : problem.Message;
        var type = Win32.MbAbortRetryIgnore | Win32.MbIconWarning | Win32.MbDefaultButton2 | Reading(language) | (owner == 0 ? Win32.MbSetForeground : 0);
        return Win32.MessageBox(owner, text, title, type) switch
        {
            Win32.IdRetry => FileAnswer.TryAgain,
            Win32.IdIgnore => FileAnswer.Skip,
            _ => FileAnswer.Cancel,
        };
    }

    /// <summary>A right-to-left language's message boxes read right to left too.</summary>
    public static uint Reading(Language language) => language.Options.RightToLeft ? Win32.MbRtlReading | Win32.MbRight : 0;
}
