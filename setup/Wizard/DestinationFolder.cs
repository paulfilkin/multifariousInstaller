using System.Globalization;
using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>
/// The folder typed or chosen on the Select Destination Location page (TDD 5.1): what is wrong with it, and what to
/// ask before going on.  Every text is one of the language's messages.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DestinationFolder
{
    /// <summary>The characters a folder's name can't have, as the message lists them.</summary>
    internal const string BadCharacters = "/ : * ? \" < > |";

    /// <summary>Longer than this and Windows' older functions can't use the files in it.</summary>
    private const int LongestPath = 240;

    /// <summary>The text as a path: no spaces round it and no backslash at its end, unless it is a drive's root.</summary>
    public static string Tidy(string text)
    {
        var path = text.Trim().Replace('/', '\\');
        while (path.Length > 3 && path.EndsWith('\\')) path = path[..^1];
        return path;
    }

    /// <summary>What is wrong with a path, as the message to show, or null when it can be used.</summary>
    public static string? Problem(WizardTexts texts, string path)
    {
        var start = RootLength(path);
        if (start == 0) return texts.Message("InvalidPath");
        if (path.Length > LongestPath) return texts.Message("DirNameTooLong");

        var rest = path[start..];
        if (rest.Length > 0)
        {
            foreach (var name in rest.Split('\\'))
            {
                if (name.IndexOfAny(['/', ':', '*', '?', '"', '<', '>', '|']) >= 0) return texts.Message("BadDirName32", BadCharacters);
                if (name.Length == 0 || name.EndsWith(' ') || name.EndsWith('.') || name.Any(char.IsControl)) return texts.Message("InvalidDirName");
            }
        }

        return Directory.Exists(path[..start]) ? null : texts.Message("InvalidDrive");
    }

    /// <summary>
    /// The question to ask when the folder is there already, or null.  It is not asked of the folder the earlier
    /// installation is in, which is Inno Setup's <c>DirExistsWarning=auto</c>.
    /// </summary>
    public static string? ExistsQuestion(WizardTexts texts, ScriptModel script, string path, PreviousInstallation? previous)
    {
        if (!Directory.Exists(path)) return null;

        var earlier = previous is not null && script.Flag("UsePreviousAppDir", whenNotSet: true) &&
                      Same(previous.AppFolder, path);
        return earlier ? null : texts.Message("DirExists", path);
    }

    /// <summary>The question to ask when the drive has less room than the installation needs, or null: also when
    /// the room can't be found out, as on a network share.</summary>
    /// <param name="free">The room on the drive a path is on, for a test; left out, Windows is asked.</param>
    public static string? SpaceQuestion(WizardTexts texts, string path, long needed, Func<string, long?>? free = null)
    {
        var room = (free ?? Free)(path);
        if (room is null || room.Value >= needed) return null;

        return texts.Message("DiskSpaceWarning", Kilobytes(needed), Kilobytes(room.Value));
    }

    /// <summary>
    /// The folder to put in the box after Browse: the folder chosen with the last part of <c>DefaultDirName</c>
    /// after it, which is Inno Setup's <c>AppendDefaultDirName=yes</c>, unless it ends with that already.
    /// </summary>
    public static string AfterBrowse(ScriptModel script, SetupConstants constants, string chosen)
    {
        var name = Path.GetFileName(Tidy(constants.Expand(script.Directive("DefaultDirName") ?? "")));
        var folder = Tidy(chosen);
        if (name.Length == 0 || Path.GetFileName(folder).Equals(name, StringComparison.OrdinalIgnoreCase)) return folder;

        return Path.Combine(folder, name);
    }

    /// <summary>How much of a path is its drive or share, with the backslash after it: 3 for <c>C:\</c>.  Zero when
    /// the path starts with neither.</summary>
    private static int RootLength(string path)
    {
        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\') return 3;
        if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return 0;

        // \\server\share, with or without more after it.
        var server = path.IndexOf('\\', 2);
        if (server <= 2 || server == path.Length - 1) return 0;

        var share = path.IndexOf('\\', server + 1);
        return share < 0 ? path.Length : share == server + 1 ? 0 : share + 1;
    }

    private static bool Same(string one, string other) =>
        string.Equals(Tidy(one), Tidy(other), StringComparison.OrdinalIgnoreCase);

    private static long? Free(string path)
    {
        try
        {
            return path.Length >= 3 && path[1] == ':' ? new DriveInfo(path[..3]).AvailableFreeSpace : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static string Kilobytes(long bytes) => ((bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture);
}

/// <summary>The name typed or chosen on the Select Start Menu Folder page (TDD 5.1).</summary>
[SupportedOSPlatform("windows")]
public static class StartMenuFolder
{
    /// <summary>What is wrong with a name, as the message to show, or null when it can be used.  A name can have
    /// backslashes in it, for a folder inside another.</summary>
    public static string? Problem(WizardTexts texts, string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return texts.Message("MustEnterGroupName");
        if (trimmed.IndexOfAny(['/', ':', '*', '?', '"', '<', '>', '|']) >= 0) return texts.Message("BadGroupName", DestinationFolder.BadCharacters);

        var parts = trimmed.Split('\\');
        return parts.Any(part => part.Length == 0 || part.EndsWith(' ') || part.EndsWith('.') || part.Any(char.IsControl))
            ? texts.Message("InvalidGroupName")
            : null;
    }

    /// <summary>
    /// The name to put in the box after Browse: the folder chosen, as a name under the Start menu's programs
    /// folder, with the last part of <c>DefaultGroupName</c> after it (Inno Setup's
    /// <c>AppendDefaultGroupName=yes</c>).  Null when the folder chosen is not in the programs folder.
    /// </summary>
    public static string? AfterBrowse(string programsFolder, string chosen, string defaultName)
    {
        var programs = DestinationFolder.Tidy(programsFolder);
        var folder = DestinationFolder.Tidy(chosen);
        var last = defaultName.Trim().Split('\\')[^1];

        if (folder.Equals(programs, StringComparison.OrdinalIgnoreCase)) return last;
        if (!folder.StartsWith(programs + "\\", StringComparison.OrdinalIgnoreCase)) return null;

        var name = folder[(programs.Length + 1)..];
        return last.Length == 0 || name.Split('\\')[^1].Equals(last, StringComparison.OrdinalIgnoreCase) ? name : name + "\\" + last;
    }
}
