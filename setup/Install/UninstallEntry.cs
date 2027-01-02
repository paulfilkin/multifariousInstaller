using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// What an earlier installation of the application left in its uninstall entry (TDD 10), whether Inno Setup made it
/// or an installer made here: the choices a new installation starts from.
/// </summary>
/// <param name="AppFolder">The folder it was installed in.</param>
/// <param name="GroupName">Its Start menu folder's name; null when the entry has none.</param>
/// <param name="SelectedTasks">The tasks that were ticked.</param>
/// <param name="DeselectedTasks">The tasks that were not.</param>
/// <param name="Language">The language it was installed in, by its <c>[Languages]</c> name.</param>
/// <param name="MadeByInnoSetup">The folder holds Inno Setup's record of the installation and none of ours.  An
/// installation over one of these takes it over (TDD 10).</param>
public sealed record PreviousInstallation(string AppFolder, string? GroupName, IReadOnlyList<string> SelectedTasks,
    IReadOnlyList<string> DeselectedTasks, string? Language, bool MadeByInnoSetup);

/// <summary>
/// An application's uninstall entry (TDD 10): the registry key Windows lists installed programs from, with Inno
/// Setup's own values in it, which is where a later installer of either kind finds the folder, the Start menu folder,
/// the tasks and the language of the installation before it.
/// </summary>
[SupportedOSPlatform("windows")]
public static class UninstallEntry
{
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    internal const string AppPath = "Inno Setup: App Path";
    internal const string IconGroup = "Inno Setup: Icon Group";
    internal const string User = "Inno Setup: User";
    internal const string Selected = "Inno Setup: Selected Tasks";
    internal const string Deselected = "Inno Setup: Deselected Tasks";
    internal const string LanguageName = "Inno Setup: Language";
    internal const string SetupVersion = "Inno Setup: Setup Version";

    /// <summary>
    /// What goes in <c>Inno Setup: Setup Version</c>: the version of Inno Setup whose message files an installer
    /// carries and whose documented behaviour it follows (TDD 11).  An installer Inno Setup made, run over this
    /// installation, finds a version it knows.
    /// </summary>
    internal const string FollowsInnoSetup = "6.5.4";

    /// <summary>Inno Setup's record of an installation, in the installation folder.</summary>
    internal const string InnoSetupRecord = "unins000.dat";

    /// <summary>What Inno Setup's uninstaller keeps beside itself: its record, and its texts.  Both go when an
    /// installer made here takes the installation over.</summary>
    internal static readonly IReadOnlyList<string> InnoSetupFiles = [InnoSetupRecord, "unins000.msg"];

    /// <summary>The application's id: <c>AppId</c>, or <c>AppName</c> when the script has none.</summary>
    public static string AppId(ScriptModel script, SetupConstants constants) =>
        constants.Expand(script.Directive("AppId") ?? script.Directive("AppName") ?? "");

    /// <summary>The entry's key under <c>HKCU</c> or <c>HKLM</c>.</summary>
    public static string KeyPath(string appId) => Uninstall + appId + "_is1";

    /// <summary>The root the entry is under: everyone's for an installation for all users, one person's otherwise.</summary>
    public static RegistryRoot Root(IInstallPlaces places) => places.AllUsers ? RegistryRoot.Hklm : RegistryRoot.Hkcu;

    /// <summary>The installation an entry records, or null when there is no entry, or it names no folder.</summary>
    public static PreviousInstallation? Read(IInstallPlaces places, string appId) => Read(places, appId, places.AllUsers);

    /// <summary>The installation an entry records under the root named: everyone's, or one person's.  Setup looks
    /// under both before it knows who it installs for (TDD 5.4).</summary>
    public static PreviousInstallation? Read(IInstallPlaces places, string appId, bool allUsers)
    {
        using var key = places.Root(allUsers ? RegistryRoot.Hklm : RegistryRoot.Hkcu).OpenSubKey(KeyPath(appId));
        if (key?.GetValue(AppPath) is not string folder || folder.Length == 0) return null;

        return new PreviousInstallation(folder, key.GetValue(IconGroup) as string, Names(key.GetValue(Selected)),
            Names(key.GetValue(Deselected)), key.GetValue(LanguageName) as string, IsInnoSetups(folder));
    }

    /// <summary>Whether a folder holds an installation Inno Setup made and no installer made here has taken over.</summary>
    internal static bool IsInnoSetups(string appFolder) =>
        File.Exists(Path.Combine(appFolder, InnoSetupRecord)) && !File.Exists(Path.Combine(appFolder, Installer.RecordName));

    /// <summary>
    /// The entry's values for an installation.  A null value is one the entry doesn't have, and is removed if an
    /// earlier installation left it.  The names and forms are those of entries Inno Setup 6.5.4 made.
    /// </summary>
    internal static IReadOnlyList<(string Name, object? Value)> Values(InstallRequest request, SetupConstants constants, string displayName)
    {
        var script = request.Package.Script;
        var uninstaller = "\"" + Path.Combine(request.AppFolder, Installer.UninstallerName) + "\"";
        var version = Text(script, constants, "AppVersion");
        var numbers = Numbers(version);

        var tasks = script.Tasks.Select(task => task.Name).ToList();
        bool Ticked(string task) => request.Tasks.Contains(task, StringComparer.OrdinalIgnoreCase);

        return
        [
            (AppPath, request.AppFolder),
            ("InstallLocation", request.AppFolder.TrimEnd('\\') + "\\"),
            (IconGroup, request.GroupName),
            (User, Native.AccountName()),
            (Selected, string.Join(",", tasks.Where(Ticked))),
            (Deselected, string.Join(",", tasks.Where(task => !Ticked(task)))),
            (LanguageName, request.Language.Name),
            (SetupVersion, FollowsInnoSetup),
            ("DisplayName", displayName),
            ("DisplayIcon", Text(script, constants, "UninstallDisplayIcon")),
            ("UninstallString", uninstaller),
            ("QuietUninstallString", uninstaller + " /SILENT"),
            ("DisplayVersion", version),
            ("Publisher", Text(script, constants, "AppPublisher")),
            ("URLInfoAbout", Text(script, constants, "AppPublisherURL")),
            ("HelpLink", Text(script, constants, "AppSupportURL")),
            ("URLUpdateInfo", Text(script, constants, "AppUpdatesURL")),
            ("Comments", Text(script, constants, "AppComments")),
            ("NoModify", 1),
            ("NoRepair", 1),
            ("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            ("MajorVersion", numbers?.Major),
            ("MinorVersion", numbers?.Minor),
            ("VersionMajor", numbers?.Major),
            ("VersionMinor", numbers?.Minor),
            ("EstimatedSize", (int)Math.Min(int.MaxValue, request.Package.Files.Sum(file => file.Size) / 1024)),
        ];
    }

    /// <summary>
    /// The name Windows lists the application under: <c>UninstallDisplayName</c>, else <c>AppVerName</c>, else the
    /// language's "name version number" text with <c>AppName</c> and <c>AppVersion</c> in it, which is Inno Setup's
    /// default for <c>AppVerName</c>.
    /// </summary>
    internal static string DisplayName(InstallRequest request, SetupConstants constants)
    {
        var script = request.Package.Script;
        return Text(script, constants, "UninstallDisplayName")
            ?? Text(script, constants, "AppVerName")
            ?? request.Language.CustomMessage("NameAndVersion", Text(script, constants, "AppName") ?? "", Text(script, constants, "AppVersion") ?? "");
    }

    /// <summary>A directive's value with its constants' values in, or null when the script doesn't set it or sets
    /// it to nothing.</summary>
    private static string? Text(ScriptModel script, SetupConstants constants, string directive) =>
        script.Directive(directive) is { Length: > 0 } value ? constants.Expand(value) : null;

    private static IReadOnlyList<string> Names(object? value) =>
        value is string text ? text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

    /// <summary>The first two numbers of a version, when it starts with two.</summary>
    private static (int Major, int Minor)? Numbers(string? version)
    {
        var parts = version?.Split('.');
        if (parts is not { Length: >= 2 }) return null;

        return int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) &&
               int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            ? (major, minor)
            : null;
    }
}
