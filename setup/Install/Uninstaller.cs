using System.Runtime.Versioning;
using System.Security;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>How the uninstaller ends.  Inno Setup's help gives only zero and not zero (TDD 6.7).</summary>
public static class UninstallExit
{
    public const int Uninstalled = 0;

    /// <summary>The record is missing or damaged, so nothing was removed.</summary>
    public const int NotStarted = 1;

    /// <summary>The person answered No to the question.</summary>
    public const int Cancelled = 2;
}

/// <summary>What an uninstallation gave.</summary>
/// <param name="LeftBehind">What should have gone and could not be removed: a file or folder by its path, a registry
/// key by its root and path.  Empty when everything went.  A folder that still has something in it is not here: it
/// was never to be removed.</param>
public sealed record UninstallResult(IReadOnlyList<string> LeftBehind)
{
    /// <summary>The script's code failed in <c>CurUninstallStepChanged</c> before anything was removed, so nothing
    /// is removed (TDD 4.6).</summary>
    public bool StoppedByCode { get; init; }
}

/// <summary>
/// Removes an installation from its record (TDD 5.3): the part of the uninstaller that changes the computer.  It has
/// no window, and goes wherever its places are, as installing does.  The order follows Inno Setup's help
/// (Installation Order, read 31 December 2026): what the installation made is undone last thing first, so the
/// registry, then the shortcuts and the files, then the folders that are empty; then <c>[UninstallDelete]</c> in the
/// script's order; then the uninstall entry.  The uninstaller's own two files and the installation folder go last,
/// in a step of their own, because the uninstaller in the folder must have ended first.  Nothing stops an
/// uninstallation part-way: what can't be removed is left and listed.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Uninstaller
{
    /// <summary>What the folder of an uninstaller's copy in the temporary folder is named, before eight letters and
    /// digits of its own.</summary>
    public const string CopyPrefix = "mfi-uninstall-";

    /// <summary>The messages an uninstaller shows.  An installation saves them in its record in its own language,
    /// because the uninstaller has no installer's data to take a text from.</summary>
    public static readonly IReadOnlyList<string> Messages =
    [
        "UninstallAppFullTitle", "ConfirmUninstall", "WizardUninstalling", "UninstallStatusLabel", "StatusUninstalling",
        "UninstalledAll", "UninstalledMost", "UninstallAppRunningError", "OnlyAdminCanUninstall",
    ];

    /// <summary>A language as a record keeps it: its name, its options, and the uninstaller's messages alone.</summary>
    /// <param name="customMessages">True to keep the script's custom messages too, for a script with code.</param>
    public static Language Texts(Language language, bool customMessages = false) => new()
    {
        Name = language.Name,
        Options = language.Options,
        Messages = Messages.Where(language.Messages.ContainsKey)
            .ToDictionary(id => id, id => language.Messages[id], StringComparer.OrdinalIgnoreCase),
        CustomMessages = customMessages
            ? new Dictionary<string, string>(language.CustomMessages, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>What gives a text its constants' values in the uninstaller: the installation's folder and Start
    /// menu folder from the record, and its language's custom messages.</summary>
    /// <param name="parameters">The switches on the uninstaller's command line, for <c>{param:Name|default}</c>.</param>
    public static Func<string, string> Expander(UninstallRecord record, IInstallPlaces places, IReadOnlyDictionary<string, string>? parameters) =>
        text => new SetupConstants(places, record.Language, parameters)
        {
            AppFolder = record.AppFolder,
            GroupName = record.GroupName.Length > 0 ? record.GroupName : null,
        }.Expand(text);

    /// <summary>
    /// Removes everything the record lists, and the application's uninstall entry.  The uninstaller, the record and
    /// the installation folder stay for <see cref="Finish"/>.
    /// </summary>
    /// <param name="progress">Told how many of the steps are done, on the thread this runs on.</param>
    /// <param name="log">Takes a line for the log (TDD 6.5): what was removed and what was left.</param>
    /// <param name="code">The script's code, for <c>CurUninstallStepChanged</c>: twice before anything is removed,
    /// where a failure stops the uninstallation, and twice after, when the uninstaller, its record and the folder
    /// are still there.  Null for a record without code.</param>
    public static UninstallResult Run(UninstallRecord record, IInstallPlaces places, Action<InstallProgress>? progress = null,
        Action<string>? log = null, SetupCode? code = null)
    {
        if (code is not null && !code.Uninstalling())
        {
            log?.Invoke("The script's code failed before anything was removed, so nothing is removed");
            return new UninstallResult([]) { StoppedByCode = true };
        }

        var result = Remove(record, places, progress, log);
        code?.Uninstalled();
        return result;
    }

    private static UninstallResult Remove(UninstallRecord record, IInstallPlaces places, Action<InstallProgress>? progress, Action<string>? log)
    {
        var left = new List<string>();
        log?.Invoke($"Uninstalling {record.AppName} from {record.AppFolder}");

        // An upgrade's lines come after an earlier version's, so going back through them undoes the latest first.
        var made = record.Items.Where(item => item.Kind is RecordKind.File or RecordKind.RegistryValue or RecordKind.RegistryKey
            or RecordKind.RegistryKeyIfEmpty).Reverse().ToList();
        var folders = Folders(record);
        var deletes = record.Items.Where(item => item.Kind is RecordKind.DeleteFiles or RecordKind.DeleteFilesAndFolders
            or RecordKind.DeleteFolderIfEmpty).ToList();

        var total = made.Count + folders.Count + deletes.Count + 1;
        var done = 0;
        progress?.Invoke(new InstallProgress(0, total));
        void Step() => progress?.Invoke(new InstallProgress(++done, total));

        foreach (var item in made)
        {
            if (item.Kind == RecordKind.File) DeleteFile(item.Path, left, log);
            else Registry(item, places, left, log);
            Step();
        }

        foreach (var folder in folders)
        {
            RemoveIfEmpty(folder, left, log);
            Step();
        }

        foreach (var item in deletes)
        {
            Delete(item, left, log);
            Step();
        }

        RemoveEntry(record, places, left, log);
        if (record.ChangesAssociations)
        {
            places.AssociationsChanged();
            log?.Invoke("Told Windows that file associations changed");
        }

        Step();

        log?.Invoke(left.Count == 0 ? "Everything the record lists is removed" : "Not everything could be removed");
        return new UninstallResult(left);
    }

    /// <summary>
    /// The last step: the uninstaller and the record go, then the folders that are empty now, the installation
    /// folder among them.  The uninstaller in the installation folder must have ended, so this is done by the copy
    /// of it in the temporary folder.
    /// </summary>
    public static UninstallResult Finish(UninstallRecord record)
    {
        // Nothing for the log from here: this is tried again and again, and whoever calls it writes how it ended.
        var left = new List<string>();
        DeleteFile(Path.Combine(record.AppFolder, Installer.UninstallerName), left, log: null);
        DeleteFile(Path.Combine(record.AppFolder, Installer.RecordName), left, log: null);
        foreach (var folder in Folders(record)) RemoveIfEmpty(folder, left, log: null);

        return new UninstallResult(left);
    }

    /// <summary>
    /// Copies an uninstaller to a folder of its own in the temporary folder, where it can run while the installation
    /// folder is removed.  With administrator rights the copy has them too, so its folder is one that can't be
    /// written to or replaced without them (TDD 5.4).
    /// </summary>
    /// <returns>The copy's full path.</returns>
    /// <exception cref="IOException">The copy could not be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The copy could not be made.</exception>
    public static string Copy(string uninstaller, TemporaryFolders temporary)
    {
        var copy = Path.Combine(temporary.Make(CopyPrefix), Installer.UninstallerName);
        File.Copy(uninstaller, copy);
        return copy;
    }

    /// <summary>
    /// Removes the copies earlier uninstallers left in the temporary folder: a program can't delete its own file, so
    /// each copy stays until a later setup or uninstaller clears it (TDD 5.3).  A copy that is running stays, and so
    /// does anything in such a folder that an uninstaller didn't put there.  A program with administrator rights
    /// clears the copies of those that had them, and one without clears the person's own.
    /// </summary>
    public static void ClearCopies(TemporaryFolders temporary)
    {
        try
        {
            foreach (var path in Directory.GetDirectories(temporary.Parent, CopyPrefix + "*"))
            {
                try
                {
                    // A link is not a folder an uninstaller made.
                    if (!temporary.Made(path)) continue;

                    File.Delete(Path.Combine(path, Installer.UninstallerName));
                    Directory.Delete(path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // Still running, or not empty.
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The temporary folder can't be listed: nothing to clear.
        }
    }

    /// <summary>The folders to remove when they are empty, the deepest first, each once.</summary>
    private static List<string> Folders(UninstallRecord record) =>
        [.. record.Items.Where(item => item.Kind == RecordKind.Folder).Select(item => item.Path.TrimEnd('\\'))
            .Append(record.AppFolder.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(path => path.Length)];

    /// <summary>
    /// Deletes a file the installation made.  A file marked read-only is not deleted: Inno Setup's help has a flag
    /// for taking the mark off first (<c>uninsremovereadonly</c>), which no script here uses.
    /// </summary>
    private static void DeleteFile(string path, List<string> left, Action<string>? log)
    {
        try
        {
            if (!File.Exists(path)) return;

            File.Delete(path);
            log?.Invoke($"Deleted {path}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(path);
            log?.Invoke($"Could not delete {path}: {SetupLog.OneLine(Native.ErrorText(error))}");
        }
    }

    /// <summary>Removes a folder that has nothing in it.  A link to a folder elsewhere is left as it is.</summary>
    private static void RemoveIfEmpty(string path, List<string> left, Action<string>? log)
    {
        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists) return;
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint) || folder.EnumerateFileSystemInfos().Any())
            {
                log?.Invoke($"Left the folder {path}: it is not empty, or is a link");
                return;
            }

            folder.Delete();
            log?.Invoke($"Removed the folder {path}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(path);
            log?.Invoke($"Could not remove the folder {path}: {SetupLog.OneLine(Native.ErrorText(error))}");
        }
    }

    /// <summary>An <c>[UninstallDelete]</c> line.  The last part of a name can have wildcards.</summary>
    private static void Delete(RecordItem item, List<string> left, Action<string>? log)
    {
        if (item.Kind == RecordKind.DeleteFolderIfEmpty)
        {
            RemoveIfEmpty(item.Path, left, log);
            return;
        }

        try
        {
            var folder = Path.GetDirectoryName(item.Path);
            var pattern = Path.GetFileName(item.Path);
            if (folder is null || pattern.Length == 0 || !Directory.Exists(folder)) return;

            foreach (var file in Directory.GetFiles(folder, pattern)) DeleteFile(file, left, log);
            if (item.Kind != RecordKind.DeleteFilesAndFolders) return;

            foreach (var found in Directory.GetDirectories(folder, pattern))
            {
                try
                {
                    // A link to a folder elsewhere is removed as a link: what it points at is never gone into.
                    Undo.DeleteTree(found);
                    log?.Invoke($"Deleted the folder {found} ([UninstallDelete])");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    left.Add(found);
                    log?.Invoke($"Could not delete the folder {found}: {SetupLog.OneLine(Native.ErrorText(error))}");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(item.Path);
            log?.Invoke($"Could not delete {item.Path}: {SetupLog.OneLine(Native.ErrorText(error))}");
        }
    }

    /// <summary>A registry line: a value, a key with everything in it, or a key when nothing is left in it.</summary>
    private static void Registry(RecordItem item, IInstallPlaces places, List<string> left, Action<string>? log)
    {
        // A line with no key would be the root itself.
        var path = item.Path.Trim('\\');
        if (path.Length == 0) return;

        var rootName = item.Root ?? RegistryRoot.Hkcu;
        var named = RootName(rootName) + "\\" + path;
        try
        {
            var root = places.Root(rootName);
            switch (item.Kind)
            {
                case RecordKind.RegistryValue:
                    using (var key = root.OpenSubKey(path, writable: true)) key?.DeleteValue(item.ValueName ?? "", throwOnMissingValue: false);
                    log?.Invoke($"Removed the registry value {named} [{(item.ValueName is { Length: > 0 } name ? name : "(default)")}]");
                    break;

                case RecordKind.RegistryKey:
                    root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
                    log?.Invoke($"Removed the registry key {named}");
                    break;

                case RecordKind.RegistryKeyIfEmpty:
                    using (var key = root.OpenSubKey(path))
                    {
                        if (key is null) return;
                        if (key.ValueCount > 0 || key.SubKeyCount > 0)
                        {
                            log?.Invoke($"Left the registry key {named}: it is not empty");
                            return;
                        }
                    }

                    root.DeleteSubKey(path, throwOnMissingSubKey: false);
                    log?.Invoke($"Removed the empty registry key {named}");
                    break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            left.Add(named);
            log?.Invoke($"Could not remove the registry entry {named}");
        }
    }

    /// <summary>
    /// Removes the application's uninstall entry (TDD 10), so Windows lists it no more.  An entry that names another
    /// folder is another installation's, made after this one, and stays.
    /// </summary>
    private static void RemoveEntry(UninstallRecord record, IInstallPlaces places, List<string> left, Action<string>? log)
    {
        var rootName = record.AllUsers ? RegistryRoot.Hklm : RegistryRoot.Hkcu;
        var path = UninstallEntry.KeyPath(record.AppId);
        var named = RootName(rootName) + "\\" + path;
        try
        {
            var root = places.Root(rootName);
            using (var key = root.OpenSubKey(path))
            {
                if (key is null) return;
                if (key.GetValue(UninstallEntry.AppPath) is string folder &&
                    !string.Equals(folder.TrimEnd('\\'), record.AppFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    log?.Invoke($"Left the uninstall entry {named}: it names another folder, {folder}");
                    return;
                }
            }

            root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            log?.Invoke($"Removed the uninstall entry {named}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            left.Add(named);
            log?.Invoke($"Could not remove the uninstall entry {named}");
        }
    }

    private static string RootName(RegistryRoot root) => root == RegistryRoot.Hklm ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
}
