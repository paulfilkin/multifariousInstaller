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
/// script's (<see cref="InstallDefaults"/>) and then the command line's (TDD 6.1), and what the wizard shows of
/// them.  A silent installation takes them as they start (TDD 6.2).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WizardChoices
{
    /// <summary>What the Ready page's list is indented by, as Inno Setup's is.</summary>
    private const string Indent = "      ";

    /// <summary>What <c>/DIR</c> and <c>/GROUP</c> can start with, to have the constants in them given their
    /// values.</summary>
    private const string ExpandPrefix = "expand:";

    private readonly ScriptModel script;
    private readonly SetupConstants constants;
    private readonly HashSet<string> ticked;

    /// <param name="line">Setup's command line, or null for the choices as they are without one.</param>
    public WizardChoices(ScriptModel script, SetupConstants constants, PreviousInstallation? previous, SetupCommandLine? line = null)
    {
        this.script = script;
        this.constants = constants;
        AppFolder = InstallDefaults.AppFolder(script, constants, previous);
        GroupName = InstallDefaults.GroupName(script, constants, previous);
        ticked = new HashSet<string>(InstallDefaults.Tasks(script, previous), StringComparer.OrdinalIgnoreCase);
        if (line is not null) Apply(line);
    }

    /// <summary>
    /// The command line's choices, over the ones there were (Inno Setup's help, Setup Command Line Parameters).
    /// <c>/DIR</c> that is not a full path is taken from the folder setup was started in, as an installer Inno
    /// Setup made takes it.  <c>/GROUP</c> does nothing where the script hides the Start menu folder's page, and
    /// <c>/NOICONS</c> nothing where the script doesn't offer the choice.  <c>/TASKS</c> ticks the tasks it names
    /// and no others; <c>/MERGETASKS</c> ticks the ones it names, and unticks the ones after <c>!</c>, among those
    /// ticked already.  A name that is none of the script's tasks is passed over.  A <c>*</c> before a name, which
    /// takes a task's child tasks with it, is taken off: the scripts have no child tasks.
    /// </summary>
    private void Apply(SetupCommandLine line)
    {
        if (line.Dir is { } dir && Expanded(dir) is { Length: > 0 } folder)
        {
            var tidy = DestinationFolder.Tidy(folder);
            AppFolder = Path.IsPathFullyQualified(tidy) ? tidy : Full(tidy);
        }

        if (line.Group is { } group && !Is("DisableProgramGroupPage", "yes") && Expanded(group) is { Length: > 0 } name) GroupName = name.Trim();
        if (line.NoIcons && script.Flag("AllowNoIcons", whenNotSet: false)) NoIcons = true;

        if (line.Tasks is { } only)
        {
            ticked.Clear();
            Tick(only);
        }

        if (line.MergeTasks is { } merged) Tick(merged);
    }

    private void Tick(IReadOnlyList<string> names)
    {
        foreach (var each in names)
        {
            var off = each.StartsWith('!');
            var task = each.TrimStart('!', '*').Trim();
            if (script.Tasks.Any(known => known.Name.Equals(task, StringComparison.OrdinalIgnoreCase))) Tick(task, !off);
        }
    }

    /// <summary>A switch's value, with its constants' values in when it starts with <c>expand:</c>.  A value whose
    /// constants can't be given values is passed over.</summary>
    private string? Expanded(string value)
    {
        if (!value.StartsWith(ExpandPrefix, StringComparison.OrdinalIgnoreCase)) return value;

        try
        {
            return constants.Expand(value[ExpandPrefix.Length..]);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A path that is not a full one, from the folder setup was started in.  One Windows can't make a
    /// path of stays as it is, and the check of the folder refuses it.</summary>
    private static string Full(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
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

    /// <summary><c>WizardSelectTasks</c> (TDD 4.6): ticks the tasks named, with commas between them, unticks one
    /// that has <c>!</c> before it, and leaves the others as they are.  A name that is none of the script's tasks
    /// is passed over, as an installer Inno Setup made passes it over (checked 31 December 2026).</summary>
    public void SelectTasks(string tasks) =>
        Tick(tasks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary><c>WizardIsTaskSelected</c> (TDD 4.6): whether the ticked tasks meet a task's name, or names with
    /// <c>not</c>, <c>and</c> and <c>or</c>, as a <c>Tasks</c> parameter has them.  A name that is none of the
    /// script's tasks is not ticked.  Text that can't be read gives false.</summary>
    public bool IsTaskSelected(string tasks) =>
        Condition.Parse(tasks, check: false, default, []) is { } condition && condition.Evaluate(ticked.Contains);

    /// <summary>Gives a script's code these choices (TDD 4.6): the tasks, and <c>{app}</c> and <c>{group}</c> as
    /// they are chosen when the code asks.</summary>
    public void GiveTo(SetupCode? code, IInstallPlaces places, Language language, IReadOnlyDictionary<string, string>? parameters)
    {
        if (code is null) return;

        code.Host.SelectTasks = SelectTasks;
        code.Host.IsTaskSelected = IsTaskSelected;
        code.Host.Expand = text => new SetupConstants(places, language, parameters) { AppFolder = AppFolder, GroupName = GroupName }.Expand(text);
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
