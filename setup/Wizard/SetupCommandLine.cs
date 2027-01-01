using System.Globalization;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>
/// Setup's command line (TDD 6.1): Inno Setup's switches, the switches for checking (TDD 9.2), and every
/// <c>/Name=value</c> for the script's <c>{param:Name|default}</c>.  The uninstaller's is read here too (TDD 6.7).
/// Switches start with <c>/</c> and their names are not case-sensitive.  A switch that isn't known is not an error,
/// and neither is a value that can't be used: it is passed over, as an installer Inno Setup made passes it over.
/// </summary>
public sealed record SetupCommandLine
{
    /// <summary><c>/COPYOF="path"</c>, which an uninstaller gives the copy of itself it starts from the temporary
    /// folder: the uninstaller in the installation folder, whose record the copy works from (TDD 5.3).</summary>
    public const string CopyOfSwitch = "COPYOF";

    /// <summary><c>/STARTEDBY=number</c>, which goes with it: the process the copy waits for before it removes
    /// the uninstaller and its folder.</summary>
    public const string StartedBySwitch = "STARTEDBY";

    /// <summary><c>/ELEVATEDBY=name</c>, which setup gives the copy of itself it starts with administrator rights
    /// (TDD 5.4): the name of the pipe the two talk over.  An uninstaller gives the one it starts that way the
    /// number of its own process.  The program that has it asks for no rights again.</summary>
    public const string ElevatedBySwitch = "ELEVATEDBY";

    /// <summary>The switches setup and the uninstaller give a copy of themselves, each with its <c>/</c> and
    /// <c>=</c>: a script's code is not given them among the command line's (<c>ParamCount</c>, <c>ParamStr</c>).</summary>
    public static readonly IReadOnlyList<string> Own = ["/" + CopyOfSwitch + "=", "/" + StartedBySwitch + "=", "/" + ElevatedBySwitch + "="];

    /// <summary>A command line without the switches in <see cref="Own"/>.</summary>
    public static IReadOnlyList<string> WithoutOwn(IReadOnlyList<string> arguments) =>
        [.. arguments.Where(argument => !Own.Any(mark => argument.StartsWith(mark, StringComparison.OrdinalIgnoreCase)))];

    /// <summary>The switches Inno Setup's help lists that are accepted and do nothing: the scripts have nothing for
    /// them to act on (TDD 6.1).</summary>
    public static readonly IReadOnlyList<string> Ignored =
        ["LOADINF", "SAVEINF", "TYPE", "COMPONENTS", "PASSWORD", "NOSTYLE", "REDIRECTIONGUARD", "NOREDIRECTIONGUARD"];

    /// <summary>The command line as it was given, for the log's first lines.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary><c>/HELP</c> or <c>/?</c>: setup lists its switches and ends.</summary>
    public bool Help { get; init; }

    /// <summary><c>/SILENT</c> or <c>/VERYSILENT</c>.  Setup shows no wizard and asks nothing it can decide; the
    /// uninstaller asks nothing first and reports nothing at the end.</summary>
    public bool Silent { get; init; }

    /// <summary><c>/VERYSILENT</c>: no window either.</summary>
    public bool VerySilent { get; init; }

    /// <summary><c>/SUPPRESSMSGBOXES</c>: with one of the silent switches, no message box at all, not even for
    /// what stops setup or the uninstaller.  Alone it does nothing, as Inno Setup's help has it.</summary>
    public bool SuppressMessageBoxes { get; init; }

    /// <summary><c>/NORESTART</c>.  Nothing restarts Windows yet, so nothing acts on it.</summary>
    public bool NoRestart { get; init; }

    /// <summary><c>/RESTARTEXITCODE=number</c>: the exit code when the installation succeeded and Windows needs a
    /// restart.  Nothing restarts Windows yet, so nothing acts on it.</summary>
    public int? RestartExitCode { get; init; }

    /// <summary><c>/NOCANCEL</c>: an installation can't be cancelled once it has begun.</summary>
    public bool NoCancel { get; init; }

    /// <summary><c>/SP-</c>.  There is no opening question to turn off.</summary>
    public bool NoStartupPrompt { get; init; }

    /// <summary><c>/DIR="path"</c>: the installation folder, as written.  It can start with <c>expand:</c>.</summary>
    public string? Dir { get; init; }

    /// <summary><c>/GROUP="name"</c>: the Start menu folder's name, as written.  It can start with <c>expand:</c>.</summary>
    public string? Group { get; init; }

    /// <summary><c>/NOICONS</c>: no Start menu folder, where the script allows that.</summary>
    public bool NoIcons { get; init; }

    /// <summary><c>/TASKS="a,b"</c>: the tasks to tick, and no others.  Null without the switch; empty for
    /// <c>/TASKS=""</c>, which ticks none.  A name can have <c>!</c> or <c>*</c> before it.</summary>
    public IReadOnlyList<string>? Tasks { get; init; }

    /// <summary><c>/MERGETASKS="a,!b"</c>: the tasks to tick, and after <c>!</c> to untick, among those that would
    /// be ticked without it.  Null without the switch.</summary>
    public IReadOnlyList<string>? MergeTasks { get; init; }

    /// <summary><c>/LOG</c> or <c>/LOG="file"</c>: write a log.</summary>
    public bool Log { get; init; }

    /// <summary><c>/LOG="file"</c>: the file to write the log to; null for one in the temporary folder.</summary>
    public string? LogFile { get; init; }

    /// <summary><c>/CLOSEAPPLICATIONS</c> (true) or <c>/NOCLOSEAPPLICATIONS</c> (false); null with neither.  With
    /// both it is true, wherever each comes: Inno Setup's help has the switch that turns closing off ignored beside
    /// the one that turns it on, and the same for the two pairs below (TDD 6.3).</summary>
    public bool? CloseApplications { get; init; }

    /// <summary><c>/FORCECLOSEAPPLICATIONS</c> (true) or <c>/NOFORCECLOSEAPPLICATIONS</c> (false); null with neither.</summary>
    public bool? ForceCloseApplications { get; init; }

    /// <summary><c>/LOGCLOSEAPPLICATIONS</c>: the log lists each file looked at for a program using it.</summary>
    public bool LogCloseApplications { get; init; }

    /// <summary><c>/RESTARTAPPLICATIONS</c> (true) or <c>/NORESTARTAPPLICATIONS</c> (false); null with neither.</summary>
    public bool? RestartApplications { get; init; }

    /// <summary><c>/ALLUSERS</c>: install for everyone who uses the computer, where the script allows the choice
    /// (<see cref="InstallMode"/>, TDD 5.4).</summary>
    public bool AllUsers { get; init; }

    /// <summary><c>/CURRENTUSER</c>: install for the person running setup, where the script allows the choice.</summary>
    public bool CurrentUser { get; init; }

    /// <summary>What started this program with administrator rights (<see cref="ElevatedBySwitch"/>); null for a
    /// program started any other way.</summary>
    public string? ElevatedBy => Parameters.TryGetValue(ElevatedBySwitch, out var by) && by.Length > 0 ? by : null;

    /// <summary>The uninstaller a copy in the temporary folder is a copy of; null for a program started any other
    /// way.</summary>
    public string? CopyOf => Parameters.TryGetValue(CopyOfSwitch, out var path) && path.Length > 0 ? path : null;

    /// <summary><c>/CHECK</c>: the engine checks itself and its installer's data, and shows nothing.</summary>
    public bool Check { get; init; }

    /// <summary><c>/CHECKPAGES="folder"</c>: the folder to save a picture of each page in.  Nothing is installed.</summary>
    public string? CheckPages { get; init; }

    /// <summary><c>/CHECKSCALE=150</c>: the scale the pages are drawn at for their pictures, in per cent.</summary>
    public int? CheckScale { get; init; }

    /// <summary><c>/CHECKRUNNING="file"</c>: the engine is a program that stays open, for the check that setup closes
    /// a running program and starts it again (TDD 9.2).  It adds a line to the file when it starts and when it ends.</summary>
    public string? CheckRunning { get; init; }

    /// <summary><c>/LANG=name</c>: the language, by its <c>[Languages]</c> name.</summary>
    public string? Language { get; init; }

    /// <summary>Every <c>/Name=value</c>, the known ones too, by name whatever its case.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();

    public static SetupCommandLine Parse(IReadOnlyList<string> arguments)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool check = false, help = false, silent = false, verySilent = false, suppress = false, noRestart = false, noCancel = false;
        bool noPrompt = false, noIcons = false, log = false, logClosing = false, allUsers = false, currentUser = false;
        bool? close = null, forceClose = null, restartApplications = null;
        string? pages = null, running = null, language = null, dir = null, group = null, logFile = null;
        IReadOnlyList<string>? tasks = null, mergeTasks = null;
        int? scale = null, restartCode = null;

        foreach (var argument in arguments)
        {
            if (!argument.StartsWith('/')) continue;

            var equals = argument.IndexOf('=');
            var name = equals < 0 ? argument[1..] : argument[1..equals];
            var value = equals < 0 ? null : argument[(equals + 1)..].Trim('"');
            if (value is not null) parameters[name] = value;

            switch (name.ToUpperInvariant())
            {
                case "CHECK": check = true; break;
                case "HELP" or "?": help = true; break;
                case "SILENT": silent = true; break;
                case "VERYSILENT": silent = verySilent = true; break;
                case "SUPPRESSMSGBOXES": suppress = true; break;
                case "NORESTART": noRestart = true; break;
                case "NOCANCEL": noCancel = true; break;
                case "SP-": noPrompt = true; break;
                case "NOICONS": noIcons = true; break;
                case "LOGCLOSEAPPLICATIONS": logClosing = true; break;
                case "ALLUSERS": allUsers = true; break;
                case "CURRENTUSER": currentUser = true; break;
                case "CLOSEAPPLICATIONS": close = true; break;
                case "NOCLOSEAPPLICATIONS": close ??= false; break;
                case "FORCECLOSEAPPLICATIONS": forceClose = true; break;
                case "NOFORCECLOSEAPPLICATIONS": forceClose ??= false; break;
                case "RESTARTAPPLICATIONS": restartApplications = true; break;
                case "NORESTARTAPPLICATIONS": restartApplications ??= false; break;

                case "LOG":
                    log = true;
                    if (value is { Length: > 0 }) logFile = value;
                    break;

                case "CHECKPAGES" when value is { Length: > 0 }: pages = value; break;
                case "CHECKRUNNING" when value is { Length: > 0 }: running = value; break;
                case "LANG" when value is { Length: > 0 }: language = value; break;
                case "DIR" when value is { Length: > 0 }: dir = value; break;
                case "GROUP" when value is { Length: > 0 }: group = value; break;
                case "TASKS" when value is not null: tasks = Names(value); break;
                case "MERGETASKS" when value is not null: mergeTasks = Names(value); break;

                case "RESTARTEXITCODE" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var code):
                    restartCode = code;
                    break;

                case "CHECKSCALE" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var percent) &&
                                       percent is >= 100 and <= 500:
                    scale = percent;
                    break;
            }
        }

        return new SetupCommandLine
        {
            Arguments = [.. arguments],
            Check = check, CheckPages = pages, CheckScale = scale, CheckRunning = running, Language = language, Parameters = parameters,
            Help = help, Silent = silent, VerySilent = verySilent, SuppressMessageBoxes = suppress && silent,
            NoRestart = noRestart, RestartExitCode = restartCode, NoCancel = noCancel, NoStartupPrompt = noPrompt,
            Dir = dir, Group = group, NoIcons = noIcons, Tasks = tasks, MergeTasks = mergeTasks,
            Log = log, LogFile = logFile,
            CloseApplications = close, ForceCloseApplications = forceClose, LogCloseApplications = logClosing,
            RestartApplications = restartApplications, AllUsers = allUsers, CurrentUser = currentUser,
        };
    }

    /// <summary>The names in a list with commas between them.</summary>
    private static string[] Names(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
