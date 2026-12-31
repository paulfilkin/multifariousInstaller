using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// The choices an installation starts from (TDD 5.2): those of the installation before it where there is one, the
/// script's otherwise.  They are what the wizard's pages show first, and what a silent installation takes.
/// </summary>
[SupportedOSPlatform("windows")]
public static class InstallDefaults
{
    /// <summary>Inno Setup's name for the Start menu folder of a script that has no <c>DefaultGroupName</c>.</summary>
    private const string NoGroupName = "(Default)";

    /// <summary>The installation folder: the earlier installation's unless the script has
    /// <c>UsePreviousAppDir=no</c>, else <c>DefaultDirName</c>.</summary>
    public static string AppFolder(ScriptModel script, SetupConstants constants, PreviousInstallation? previous) =>
        previous is not null && script.Flag("UsePreviousAppDir", whenNotSet: true)
            ? previous.AppFolder
            : constants.Expand(script.Directive("DefaultDirName") ?? "");

    /// <summary>The Start menu folder's name: the earlier installation's, else <c>DefaultGroupName</c>.</summary>
    public static string GroupName(ScriptModel script, SetupConstants constants, PreviousInstallation? previous) =>
        previous?.GroupName is { Length: > 0 } earlier
            ? earlier
            : constants.Expand(script.Directive("DefaultGroupName") ?? NoGroupName);

    /// <summary>
    /// The tasks that start ticked: a task the earlier installation had is as it was there, and any other is ticked
    /// unless the script marks it <c>unchecked</c>.
    /// </summary>
    public static IReadOnlyList<string> Tasks(ScriptModel script, PreviousInstallation? previous)
    {
        var ticked = new List<string>();
        foreach (var task in script.Tasks)
        {
            bool Among(IReadOnlyList<string> names) => names.Contains(task.Name, StringComparer.OrdinalIgnoreCase);

            if (previous is not null && Among(previous.SelectedTasks)) ticked.Add(task.Name);
            else if (previous is not null && Among(previous.DeselectedTasks)) continue;
            else if (!task.Unchecked) ticked.Add(task.Name);
        }

        return ticked;
    }
}
