using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>
/// What a silent installation shows, when it shows anything (TDD 6.2).  The engine gives Windows' own message
/// boxes and, for <c>/SILENT</c>, the wizard's Installing page; a test gives its own answers.
/// </summary>
public interface ISilentUi
{
    /// <summary>A message with an OK button.</summary>
    /// <param name="error">True for something that stopped setup, false for a warning.</param>
    void Tell(string text, bool error);

    /// <summary>A question with Yes and No.</summary>
    /// <returns>True for Yes.</returns>
    bool Ask(string text, string title);

    /// <summary>
    /// Runs the installation and gives what it gave: with the progress window and on a thread of its own for
    /// <c>/SILENT</c>, where it stands for <c>/VERYSILENT</c>.  The installation is handed what shows how far it
    /// is, asks about a file that can't be written, and reports a program that could not be started.
    /// </summary>
    InstallResult Install(Func<IInstallEvents, CancellationToken, InstallResult> installation);
}

/// <summary>A silent installation to make.</summary>
/// <param name="Previous">The installation before this one, or null.</param>
/// <param name="Line">Setup's command line.</param>
/// <param name="SetupProgram">The setup exe's full path.</param>
[SupportedOSPlatform("windows")]
public sealed record SilentInstallation(InstallerPackage Package, IInstallPlaces Places, Language Language, PreviousInstallation? Previous,
    SetupCommandLine Line, string SetupProgram)
{
    /// <summary>The room on the drive a path is on, for a test; left out, Windows is asked.</summary>
    public Func<string, long?>? Free { get; init; }

    /// <summary>Changes the installation asked for before it is made, for a test.</summary>
    public Func<InstallRequest, InstallRequest>? Change { get; init; }

    /// <summary>The script's <c>[Code]</c> (TDD 4.6), whose <c>InitializeSetup</c> has been called; null for a
    /// script without code.</summary>
    public SetupCode? Code { get; init; }

    /// <summary>What finds the running programs that use the installation's files, closes them and starts them
    /// again (TDD 6.3); null to look for none.</summary>
    public IProgramCloser? Programs { get; init; }

    /// <summary>Starts a <c>[Run]</c> program (<see cref="InstallRequest.Start"/>); null for the installation's own
    /// way.</summary>
    public Func<ProgramToRun, ProgramStart>? Start { get; init; }
}

/// <summary>
/// A silent installation (TDD 6.2): no wizard and no language dialog.  It takes what a person would get by pressing
/// Next on every page, which is the earlier installation's folder, Start menu folder and tasks or else the script's,
/// then the command line's, and makes the checks the pages make.  What it does where a wizard would ask follows an
/// installer Inno Setup made (checked 31 December 2026) and Inno Setup's help:
/// <list type="bullet">
/// <item>A folder or a Start menu folder's name that can't be used ends setup with exit code 1.</item>
/// <item>A folder that is there already is used without a question.</item>
/// <item>Too little room on the drive is asked about, and No ends setup with exit code 2.  With
/// <c>/SUPPRESSMSGBOXES</c> the answer is Yes.</item>
/// <item>A file that can't be written is asked about.  With <c>/SUPPRESSMSGBOXES</c> the answer is to stop, which
/// undoes the installation and ends setup with exit code 5.</item>
/// <item>Running programs that use the installation's files are closed without a question, and started again
/// afterwards (TDD 6.3; checked 1 January 2027).  One that doesn't close is asked about as a file that can't be
/// written is, with the same fixed answer.</item>
/// <item>What stops setup is reported in a message box, and with <c>/SUPPRESSMSGBOXES</c> by the exit code alone.</item>
/// <item>The script's code is told of each page a wizard would show, in the wizard's order, and of Preparing to
/// Install before the Installing page (<c>CurPageChanged</c>), so code that ticks tasks on the tasks page does it
/// here too.  A page's check is made as the page is left, so the code is told of no page after one that setup
/// ends on.</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
public static class SilentSetup
{
    /// <returns>Setup's exit code (TDD 6.4).</returns>
    public static int Run(SilentInstallation what, ISilentUi ui, SetupLog log)
    {
        var script = what.Package.Script;
        var line = what.Line;
        var boxes = !line.SuppressMessageBoxes;
        var constants = new SetupConstants(what.Places, what.Language, line.Parameters);
        var texts = new WizardTexts(script, what.Language, constants);
        var choices = new WizardChoices(script, constants, what.Previous, line);

        log.Line(line.VerySilent ? "A very silent installation: no window" : "A silent installation: the progress window alone");
        log.Line(boxes ? "Message boxes are shown" : "Message boxes are not shown, and take their fixed answers");
        if (what.Previous is { } earlier) log.Line($"An earlier installation is in {earlier.AppFolder}");

        int Stop(string text)
        {
            log.Line("Setup can't go on: " + text);
            if (boxes) ui.Tell(text, error: true);
            return SetupExit.NotStarted;
        }

        // The checks the folder's page makes when Next is pressed.  An exit code when setup ends here.
        var folderChecked = false;
        int? Folder()
        {
            folderChecked = true;
            if (DestinationFolder.Problem(texts, choices.AppFolder) is { } wrong) return Stop(wrong);

            var needed = what.Package.Files.Sum(file => file.Size);
            if (DestinationFolder.SpaceQuestion(texts, choices.AppFolder, needed, what.Free) is { } room)
            {
                log.Line("The drive has less room than the installation needs");
                if (boxes && !ui.Ask(room, what.Language.Message("DiskSpaceWarningTitle")))
                {
                    log.Line("Answered: No");
                    return SetupExit.CancelledBefore;
                }

                log.Line(boxes ? "Answered: Yes" : "Fixed answer: Yes");
            }

            return null;
        }

        // The check the Start menu folder's page makes.
        var groupChecked = false;
        int? Group()
        {
            groupChecked = true;
            return choices.MakesGroup && StartMenuFolder.Problem(texts, choices.GroupName) is { } unusable ? Stop(unusable) : null;
        }

        // The pages up to Ready to Install, which the code can change the choices on.  Each page's check is made as
        // the page is left, so the code is told of no page after one that setup ends on.
        var code = what.Code;
        choices.GiveTo(code, what.Places, what.Language, line.Parameters);
        foreach (var page in WizardPages.For(script, what.Previous).TakeWhile(page => page != WizardPage.Installing))
        {
            code?.PageChanged(WizardPages.CodeId(page));
            if (page == WizardPage.SelectDir && Folder() is { } ended) return ended;
            if (page == WizardPage.SelectProgramGroup && Group() is { } stopped) return stopped;
        }

        // The checks of a page a wizard would not show, where the folder or the name came from the command line.
        if (!folderChecked && Folder() is { } refused) return refused;
        if (!groupChecked && Group() is { } unnamed) return unnamed;

        InstallRequest Asked()
        {
            var asked = choices.Request(what.Package, what.Places, what.Language, what.SetupProgram, line.Parameters) with
            {
                Silent = true,
                Log = log.Line,
                Code = code,
            };
            return what.Start is null ? asked : asked with { Start = what.Start };
        }

        // Preparing to Install: where a wizard would list the running programs that use the files and ask, they
        // are found here and closed by the installation without a question.
        code?.PageChanged(CodePages.Preparing);
        var closing = RunningPrograms.Choice(script.Directive("CloseApplications"), line.CloseApplications, line.ForceCloseApplications, line.RestartApplications);
        var programs = RunningPrograms.Look(Asked(), closing, what.Programs, line.LogCloseApplications, log.Line);
        code?.PageChanged(CodePages.Installing);

        var request = Asked() with { Close = programs };
        if (what.Change is not null) request = what.Change(request);

        var result = ui.Install((shown, cancellation) => Installer.Run(request, new Answers(shown, boxes, log), cancellation));
        switch (result.Outcome)
        {
            case InstallOutcome.Installed:
                code?.Done();
                break;

            case InstallOutcome.Failed when boxes:
                ui.Tell(string.Join("\r\n\r\n", new[] { result.Error, NotUndone(result), texts.Message("SetupAborted") }.Where(part => part is { Length: > 0 })),
                    error: true);
                break;

            case InstallOutcome.Cancelled when boxes && result.NotUndone.Count > 0:
                ui.Tell(NotUndone(result)!, error: false);
                break;

            case InstallOutcome.Refused:
                log.Line($"Setup won't install from this installer: {result.Refusal}");
                break;
        }

        return SetupExit.For(result.Outcome);
    }

    private static string? NotUndone(InstallResult result) =>
        result.NotUndone.Count > 0 ? string.Join("\r\n", result.NotUndone) : null;

    /// <summary>
    /// Between the installation and whatever shows it: how far it is always goes through, and a question or a
    /// report only when message boxes are shown.  Otherwise a file that can't be written, or a program that can't be
    /// closed, stops the installation, which is the fixed answer Inno Setup's help gives (Abort), and a report is
    /// left to the log.
    /// </summary>
    private sealed class Answers(IInstallEvents shown, bool boxes, SetupLog log) : IInstallEvents
    {
        public void Status(string text) => shown.Status(text);

        public void Writing(string path) => shown.Writing(path);

        public void Progress(InstallProgress progress) => shown.Progress(progress);

        public FileAnswer Ask(FileProblem problem)
        {
            if (boxes) return shown.Ask(problem);

            log.Line("Fixed answer, as message boxes are not shown: stop the installation");
            return FileAnswer.Cancel;
        }

        public void Notice(string message)
        {
            if (boxes) shown.Notice(message);
        }
    }
}
