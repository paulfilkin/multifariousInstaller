using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>The wizard's pages (TDD 5.1), in Inno Setup's order.</summary>
public enum WizardPage
{
    Welcome,
    SelectDir,
    SelectProgramGroup,
    SelectTasks,
    Ready,

    /// <summary>Preparing to Install: shown only when a running program uses a file the installation replaces or
    /// deletes (TDD 6.3).</summary>
    Preparing,
    Installing,
    Finished,
}

/// <summary>
/// Which pages a script's wizard shows (TDD 5.1), by the conditions of Inno Setup's help (Wizard Pages, read 31
/// December 2026) and its defaults for the directives a script doesn't set.  Preparing to Install is not among the
/// pages a script calls for: the wizard stops at it, between Ready to Install and Installing, only when it finds a
/// running program to ask about.
/// </summary>
public static class WizardPages
{
    /// <summary>Every page the wizard has.</summary>
    public static IReadOnlyList<WizardPage> All { get; } =
    [
        WizardPage.Welcome, WizardPage.SelectDir, WizardPage.SelectProgramGroup, WizardPage.SelectTasks, WizardPage.Ready,
        WizardPage.Preparing, WizardPage.Installing, WizardPage.Finished,
    ];

    /// <summary>A page's number as <c>CurPageChanged</c> is given it (TDD 4.6): its <c>wp</c> constant.</summary>
    public static long CodeId(WizardPage page) => page switch
    {
        WizardPage.Welcome => CodePages.Welcome,
        WizardPage.SelectDir => CodePages.SelectDir,
        WizardPage.SelectProgramGroup => CodePages.SelectProgramGroup,
        WizardPage.SelectTasks => CodePages.SelectTasks,
        WizardPage.Ready => CodePages.Ready,
        WizardPage.Preparing => CodePages.Preparing,
        WizardPage.Installing => CodePages.Installing,
        _ => CodePages.Finished,
    };

    /// <summary>The pages shown, in order.</summary>
    /// <param name="previous">The installation before this one, or null.</param>
    public static IReadOnlyList<WizardPage> For(ScriptModel script, PreviousInstallation? previous)
    {
        var pages = new List<WizardPage>();

        // Hidden unless the script asks for it: DisableWelcomePage is yes when it isn't set.
        if (!script.Flag("DisableWelcomePage", whenNotSet: true)) pages.Add(WizardPage.Welcome);
        if (ShowsDir(script, previous)) pages.Add(WizardPage.SelectDir);
        if (ShowsGroup(script, previous)) pages.Add(WizardPage.SelectProgramGroup);
        if (script.Tasks.Count > 0) pages.Add(WizardPage.SelectTasks);

        pages.Add(WizardPage.Ready);
        pages.Add(WizardPage.Installing);
        pages.Add(WizardPage.Finished);
        return pages;
    }

    /// <summary><c>DisableDirPage</c>: <c>auto</c>, its default, hides the page when an earlier installation's
    /// folder is found, which <c>UsePreviousAppDir=no</c> stops setup looking for.</summary>
    public static bool ShowsDir(ScriptModel script, PreviousInstallation? previous) => Setting(script, "DisableDirPage") switch
    {
        "yes" => false,
        "no" => true,
        _ => previous is null || !script.Flag("UsePreviousAppDir", whenNotSet: true),
    };

    /// <summary><c>DisableProgramGroupPage</c>: shown only when the script has shortcuts, and <c>auto</c>, its
    /// default, hides it when an earlier installation's Start menu folder is found.</summary>
    public static bool ShowsGroup(ScriptModel script, PreviousInstallation? previous) =>
        script.Icons.Count > 0 && Setting(script, "DisableProgramGroupPage") switch
        {
            "yes" => false,
            "no" => true,
            _ => previous?.GroupName is not { Length: > 0 },
        };

    private static string Setting(ScriptModel script, string directive) => (script.Directive(directive) ?? "auto").ToLowerInvariant();
}
