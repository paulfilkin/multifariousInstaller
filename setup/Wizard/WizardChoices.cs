using System.Runtime.Versioning;
using System.Text;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>A task as the Select Additional Tasks page shows it.</summary>
/// <param name="Name">Its name in <c>[Tasks]</c>.</param>
/// <param name="Description">Its tick box's text, which can mark a key with <c>&amp;</c>.</param>
public sealed record TaskChoice(string Name, string Description);

/// <summary>Tasks that follow one another in <c>[Tasks]</c> with the same <c>GroupDescription</c>, which the page
/// shows under that text.  <see cref="Description"/> is null for tasks that have none.</summary>
public sealed record TaskGroup(string? Description, IReadOnlyList<TaskChoice> Tasks);

/// <summary>
/// What a person chooses on the wizard's pages (TDD 5.1), starting from the earlier installation's choices or the
/// script's (<see cref="InstallDefaults"/>), and what the wizard shows of them.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WizardChoices
{
    /// <summary>What the Ready page's list is indented by, as Inno Setup's is.</summary>
    private const string Indent = "      ";

    private readonly ScriptModel script;
    private readonly SetupConstants constants;
    private readonly HashSet<string> ticked;

    public WizardChoices(ScriptModel script, SetupConstants constants, PreviousInstallation? previous)
    {
        this.script = script;
        this.constants = constants;
        AppFolder = InstallDefaults.AppFolder(script, constants, previous);
        GroupName = InstallDefaults.GroupName(script, constants, previous);
        ticked = new HashSet<string>(InstallDefaults.Tasks(script, previous), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The installation folder.</summary>
    public string AppFolder { get; set; }

    /// <summary>The Start menu folder's name.</summary>
    public string GroupName { get; set; }

    /// <summary>"Don't create a Start Menu folder" is ticked, which only <c>AllowNoIcons=yes</c> offers.</summary>
    public bool NoIcons { get; set; }

    /// <summary>The ticked tasks' names, in the script's order.</summary>
    public IReadOnlyList<string> Tasks => [.. script.Tasks.Select(task => task.Name).Where(ticked.Contains)];

    public bool IsTicked(string task) => ticked.Contains(task);

    public void Tick(string task, bool on)
    {
        if (on) ticked.Add(task);
        else ticked.Remove(task);
    }

    /// <summary>The tasks as the page shows them: a group for each run of tasks with one <c>GroupDescription</c>.</summary>
    public IReadOnlyList<TaskGroup> TaskGroups()
    {
        var groups = new List<(string? Description, List<TaskChoice> Tasks)>();
        foreach (var task in script.Tasks)
        {
            var description = task.GroupDescription is { Length: > 0 } group ? constants.Expand(group) : null;
            if (groups.Count == 0 || groups[^1].Description != description) groups.Add((description, []));
            groups[^1].Tasks.Add(new TaskChoice(task.Name, constants.Expand(task.Description)));
        }

        return [.. groups.Select(group => new TaskGroup(group.Description, group.Tasks))];
    }

    /// <summary>Whether the installation makes shortcuts in a Start menu folder.</summary>
    public bool MakesGroup => script.Icons.Count > 0 && !NoIcons;

    /// <summary>
    /// The Ready to Install page's list of what was chosen: the folder, unless the script hides its page; the Start
    /// menu folder, when one is made and the script doesn't hide its page; and the ticked tasks under their groups.
    /// Empty when there is nothing to list.
    /// </summary>
    public string ReadyMemo(Language language)
    {
        var text = new StringBuilder();

        void Section(string message)
        {
            if (text.Length > 0) text.Append("\r\n");
            text.Append(language.Message(message)).Append("\r\n");
        }

        if (!Is("DisableDirPage", "yes"))
        {
            Section("ReadyMemoDir");
            text.Append(Indent).Append(AppFolder).Append("\r\n");
        }

        if (MakesGroup && !Is("DisableProgramGroupPage", "yes"))
        {
            Section("ReadyMemoGroup");
            text.Append(Indent).Append(GroupName).Append("\r\n");
        }

        var groups = TaskGroups()
            .Select(group => new TaskGroup(group.Description, [.. group.Tasks.Where(task => IsTicked(task.Name))]))
            .Where(group => group.Tasks.Count > 0)
            .ToList();
        if (groups.Count > 0)
        {
            Section("ReadyMemoTasks");
            foreach (var group in groups)
            {
                if (group.Description is not null) text.Append(Indent).Append(WizardTexts.WithoutKey(group.Description)).Append("\r\n");
                var indent = group.Description is null ? Indent : Indent + Indent;
                foreach (var task in group.Tasks) text.Append(indent).Append(WizardTexts.WithoutKey(task.Description)).Append("\r\n");
            }
        }

        return text.ToString().TrimEnd('\r', '\n');
    }

    /// <summary>The installation these choices ask for.</summary>
    public InstallRequest Request(InstallerPackage package, IInstallPlaces places, Language language, string setupProgram,
        IReadOnlyDictionary<string, string>? parameters) => new(package, places, language, setupProgram)
    {
        AppFolder = AppFolder,
        GroupName = GroupName,
        NoIcons = NoIcons,
        Tasks = Tasks,
        Parameters = parameters,
    };

    private bool Is(string directive, string value) => string.Equals(script.Directive(directive), value, StringComparison.OrdinalIgnoreCase);
}
