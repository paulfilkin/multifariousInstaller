using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>An installation to make: what to install, where, and the choices the wizard or the command line made.</summary>
/// <param name="Package">The installer's data.</param>
/// <param name="Places">Where things go.</param>
/// <param name="Language">Setup's language: one of the package's.</param>
/// <param name="SetupProgram">The setup exe's full path.  The uninstaller is a copy of its program.</param>
[SupportedOSPlatform("windows")]
public sealed record InstallRequest(InstallerPackage Package, IInstallPlaces Places, Language Language, string SetupProgram)
{
    /// <summary>The installation folder: <c>{app}</c>.</summary>
    public required string AppFolder { get; init; }

    /// <summary>The Start menu folder's name: <c>{group}</c> is this under the Start menu's programs.</summary>
    public required string GroupName { get; init; }

    /// <summary>No Start menu folder: the box <c>AllowNoIcons</c> puts on its page is ticked.</summary>
    public bool NoIcons { get; init; }

    /// <summary>The names of the tasks that are ticked.</summary>
    public IReadOnlyCollection<string> Tasks { get; init; } = [];

    /// <summary>The switches on setup's command line that are the script's, for <c>{param:Name|default}</c>.</summary>
    public IReadOnlyDictionary<string, string>? Parameters { get; init; }

    /// <summary>A silent installation (TDD 6.2).  It leaves out the <c>[Run]</c> entries marked
    /// <c>skipifsilent</c>, and runs the <c>postinstall</c> ones that are left, since it has no last page to offer
    /// them on.</summary>
    public bool Silent { get; init; }

    /// <summary>How long to wait before trying again to replace a file that is in use.  Inno Setup's help gives one
    /// second, four times.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Starts a <c>[Run]</c> program and, unless it is <c>nowait</c>, waits for it.  Left out,
    /// <see cref="Installer.Start"/>.  A setup with administrator rights gives one that has a program marked
    /// <see cref="ProgramToRun.AsOriginalUser"/> started by the setup that started it (TDD 5.4).</summary>
    public Func<ProgramToRun, ProgramStart> Start { get; init; } = Installer.Start;

    /// <summary>Takes a line for the log (TDD 6.5): what was written, what was left out and why.  The lines are
    /// English, whatever setup's language.  Called on the thread the installation runs on.</summary>
    public Action<string>? Log { get; init; }

    /// <summary>The script's <c>[Code]</c>, for the events while installing and the <c>Check</c> functions
    /// (TDD 4.6).  Null for a script that has neither.</summary>
    public SetupCode? Code { get; init; }

    /// <summary>The running programs to close before anything is written, and to start again once the
    /// installation has ended (TDD 6.3).  Null to close none.</summary>
    public ProgramsToClose? Close { get; init; }
}

/// <summary>How starting a <c>[Run]</c> program went.</summary>
/// <param name="Started">False when the program could not be started.</param>
/// <param name="ExitCode">The exit code of a program that was waited for; null for one that was not.</param>
public readonly record struct ProgramStart(bool Started, int? ExitCode = null);

/// <summary>How far an installation has got: how many of the files' bytes are written, of how many.</summary>
public readonly record struct InstallProgress(long Done, long Total)
{
    /// <summary>From 0 to 1.</summary>
    public double Fraction => Total <= 0 ? 1 : Math.Min(1, (double)Done / Total);
}

/// <summary>What went wrong with a file.</summary>
public enum FileProblemKind
{
    /// <summary>The file could not be written or replaced, after the tries Inno Setup's help gives.</summary>
    NotWritten,

    /// <summary>The file that is there is marked read-only.</summary>
    ReadOnly,

    /// <summary>No file: a running program that uses the installation's files could not be closed (TDD 6.3).  Trying
    /// again closes the programs again, and leaving it goes on with them running.</summary>
    NotClosed,
}

/// <summary>A file the installation could not write.</summary>
/// <param name="Path">The file's full path; empty for <see cref="FileProblemKind.NotClosed"/>.</param>
/// <param name="Message">What went wrong, in setup's language, with Windows' own words after it.</param>
public sealed record FileProblem(FileProblemKind Kind, string Path, string Message);

/// <summary>What to do about a file the installation could not write.</summary>
public enum FileAnswer
{
    /// <summary>Try again.  For a read-only file: take the mark off it and try again.</summary>
    TryAgain,

    /// <summary>Leave this file as it is and go on.</summary>
    Skip,

    /// <summary>Stop the installation and undo it.</summary>
    Cancel,
}

/// <summary>
/// What an installation tells whoever started it, and asks them.  The calls come on the thread the installation
/// runs on.
/// </summary>
public interface IInstallEvents
{
    /// <summary>What the installation is doing now, in setup's language: "Extracting files..." and the like.</summary>
    void Status(string text);

    /// <summary>The file about to be written, by its full path.</summary>
    void Writing(string path);

    void Progress(InstallProgress progress);

    /// <summary>A file could not be written, or a running program could not be closed.  The answer decides what
    /// happens next.</summary>
    FileAnswer Ask(FileProblem problem);

    /// <summary>Something went wrong that doesn't stop the installation: a <c>[Run]</c> program that could not be
    /// started.</summary>
    void Notice(string message);
}

/// <summary>A <c>[Run]</c> entry with its constants' values in.</summary>
/// <param name="Filename">The program's full path.</param>
/// <param name="Description">The text for its tick box on the last page.</param>
/// <param name="NoWait">Don't wait for the program to end.</param>
public sealed record ProgramToRun(string Filename, string Description, bool NoWait)
{
    /// <summary>The program runs as the person who started setup, also when setup has administrator rights: an
    /// entry marked <c>postinstall</c>, which is Inno Setup's default for one (TDD 5.4).  An entry without the mark
    /// runs as setup does.</summary>
    public bool AsOriginalUser { get; init; }
}

/// <summary>How an installation ended.</summary>
public enum InstallOutcome
{
    Installed,

    /// <summary>Cancelled part-way.  Everything it had done is undone.</summary>
    Cancelled,

    /// <summary>It failed part-way.  Everything it had done is undone, apart from what <see cref="InstallResult.NotUndone"/> lists.</summary>
    Failed,

    /// <summary>It was not started: see <see cref="InstallResult.Refusal"/>.</summary>
    Refused,

    /// <summary>The script's code failed in <c>CurStepChanged(ssInstall)</c>, which is before anything is
    /// installed.  Nothing is changed.</summary>
    StoppedByCode,
}

/// <summary>Why setup doesn't install from an installer.</summary>
public enum InstallRefusal
{
    None,

    /// <summary>The script has <c>[Code]</c>, or a <c>Check</c> that asks a function in it, and the installation
    /// was asked for without what runs the code (<see cref="InstallRequest.Code"/>).  Setup always gives it.</summary>
    Code,
}

/// <summary>What an installation gave.</summary>
public sealed record InstallResult(InstallOutcome Outcome)
{
    public InstallRefusal Refusal { get; init; }

    /// <summary>What went wrong, in setup's language, when the installation failed.</summary>
    public string? Error { get; init; }

    /// <summary>What could not be put back when a failed or cancelled installation was undone, in Windows' words.</summary>
    public IReadOnlyList<string> NotUndone { get; init; } = [];

    /// <summary>The <c>[Run]</c> entries marked <c>postinstall</c>, for the tick boxes on the last page.</summary>
    public IReadOnlyList<ProgramToRun> AfterInstall { get; init; } = [];

    /// <summary>Copies of replaced files that could not be removed when the installation finished, such as a
    /// program that was still running.</summary>
    public IReadOnlyList<string> LeftBehind { get; init; } = [];
}
