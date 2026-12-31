using System.Globalization;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>
/// Setup's command line (TDD 6.1), as far as it is read yet: the language, the switches for checking (TDD 9.2), and
/// every <c>/Name=value</c> for the script's <c>{param:Name|default}</c>.  The uninstaller's is read here too
/// (TDD 6.7).  Switches start with <c>/</c> and their names are not case-sensitive.  A switch that isn't known is
/// not an error.
/// </summary>
public sealed record SetupCommandLine
{
    /// <summary><c>/COPYOF="path"</c>, which an uninstaller gives the copy of itself it starts from the temporary
    /// folder: the uninstaller in the installation folder, whose record the copy works from (TDD 5.3).</summary>
    public const string CopyOfSwitch = "COPYOF";

    /// <summary><c>/STARTEDBY=number</c>, which goes with it: the process the copy waits for before it removes
    /// the uninstaller and its folder.</summary>
    public const string StartedBySwitch = "STARTEDBY";

    /// <summary><c>/SILENT</c> or <c>/VERYSILENT</c>.  The uninstaller asks nothing first and reports nothing at
    /// the end.  Setup doesn't act on it yet (TDD 6).</summary>
    public bool Silent { get; init; }

    /// <summary><c>/VERYSILENT</c>: the uninstaller shows no window either.</summary>
    public bool VerySilent { get; init; }

    /// <summary><c>/SUPPRESSMSGBOXES</c>: with one of the silent switches, no message box at all, not even for
    /// what stops the uninstaller.  Alone it does nothing, as Inno Setup's help has it.</summary>
    public bool SuppressMessageBoxes { get; init; }

    /// <summary>The uninstaller a copy in the temporary folder is a copy of; null for a program started any other
    /// way.</summary>
    public string? CopyOf => Parameters.TryGetValue(CopyOfSwitch, out var path) && path.Length > 0 ? path : null;

    /// <summary><c>/CHECK</c>: the engine checks itself and its installer's data, and shows nothing.</summary>
    public bool Check { get; init; }

    /// <summary><c>/CHECKPAGES="folder"</c>: the folder to save a picture of each page in.  Nothing is installed.</summary>
    public string? CheckPages { get; init; }

    /// <summary><c>/CHECKSCALE=150</c>: the scale the pages are drawn at for their pictures, in per cent.</summary>
    public int? CheckScale { get; init; }

    /// <summary><c>/LANG=name</c>: the language, by its <c>[Languages]</c> name.</summary>
    public string? Language { get; init; }

    /// <summary>Every <c>/Name=value</c>, the known ones too, by name whatever its case.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();

    public static SetupCommandLine Parse(IReadOnlyList<string> arguments)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool check = false, silent = false, verySilent = false, suppress = false;
        string? pages = null, language = null;
        int? scale = null;

        foreach (var argument in arguments)
        {
            if (!argument.StartsWith('/')) continue;

            var equals = argument.IndexOf('=');
            var name = equals < 0 ? argument[1..] : argument[1..equals];
            var value = equals < 0 ? null : argument[(equals + 1)..].Trim('"');
            if (value is not null) parameters[name] = value;

            if (Is(name, "CHECK")) check = true;
            else if (Is(name, "SILENT")) silent = true;
            else if (Is(name, "VERYSILENT")) silent = verySilent = true;
            else if (Is(name, "SUPPRESSMSGBOXES")) suppress = true;
            else if (Is(name, "CHECKPAGES") && value is { Length: > 0 }) pages = value;
            else if (Is(name, "LANG") && value is { Length: > 0 }) language = value;
            else if (Is(name, "CHECKSCALE") && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var percent) &&
                     percent is >= 100 and <= 500) scale = percent;
        }

        return new SetupCommandLine
        {
            Check = check, CheckPages = pages, CheckScale = scale, Language = language, Parameters = parameters,
            Silent = silent, VerySilent = verySilent, SuppressMessageBoxes = suppress && silent,
        };
    }

    private static bool Is(string name, string switchName) => name.Equals(switchName, StringComparison.OrdinalIgnoreCase);
}
