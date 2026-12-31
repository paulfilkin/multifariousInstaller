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
public sealed record UninstallResult(IReadOnlyList<string> LeftBehind);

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
        "UninstalledAll", "UninstalledMost",
    ];

    /// <summary>A language as a record keeps it: its name, its options, and the uninstaller's messages alone.</summary>
    public static Language Texts(Language language) => new()
    {
        Name = language.Name,
        Options = language.Options,
        Messages = Messages.Where(language.Messages.ContainsKey)
            .ToDictionary(id => id, id => language.Messages[id], StringComparer.OrdinalIgnoreCase),
        CustomMessages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>
    /// Removes everything the record lists, and the application's uninstall entry.  The uninstaller, the record and
    /// the installation folder stay for <see cref="Finish"/>.
    /// </summary>
    /// <param name="progress">Told how many of the steps are done, on the thread this runs on.</param>
    public static UninstallResult Run(UninstallRecord record, IInstallPlaces places, Action<InstallProgress>? progress = null)
    {
        var left = new List<string>();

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
            if (item.Kind == RecordKind.File) DeleteFile(item.Path, left);
            else Registry(item, places, left);
            Step();
        }

        foreach (var folder in folders)
        {
            RemoveIfEmpty(folder, left);
            Step();
        }

        foreach (var item in deletes)
        {
            Delete(item, left);
            Step();
        }

        RemoveEntry(record, places, left);
        if (record.ChangesAssociations) places.AssociationsChanged();
        Step();

        return new UninstallResult(left);
    }

    /// <summary>
    /// The last step: the uninstaller and the record go, then the folders that are empty now, the installation
    /// folder among them.  The uninstaller in the installation folder must have ended, so this is done by the copy
    /// of it in the temporary folder.
    /// </summary>
    public static UninstallResult Finish(UninstallRecord record)
    {
        var left = new List<string>();
        DeleteFile(Path.Combine(record.AppFolder, Installer.UninstallerName), left);
        DeleteFile(Path.Combine(record.AppFolder, Installer.RecordName), left);
        foreach (var folder in Folders(record)) RemoveIfEmpty(folder, left);

        return new UninstallResult(left);
    }

    /// <summary>
    /// Copies an uninstaller to a folder of its own in the temporary folder, where it can run while the installation
    /// folder is removed.
    /// </summary>
    /// <returns>The copy's full path.</returns>
    /// <exception cref="IOException">The copy could not be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The copy could not be made.</exception>
    public static string Copy(string uninstaller, string temporaryFolder)
    {
        var folder = Path.Combine(temporaryFolder, CopyPrefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);

        var copy = Path.Combine(folder, Installer.UninstallerName);
        File.Copy(uninstaller, copy);
        return copy;
    }

    /// <summary>
    /// Removes the copies earlier uninstallers left in the temporary folder: a program can't delete its own file, so
    /// each copy stays until a later setup or uninstaller clears it (TDD 5.3).  A copy that is running stays, and so
    /// does anything in such a folder that an uninstaller didn't put there.
    /// </summary>
    public static void ClearCopies(string temporaryFolder)
    {
        try
        {
            foreach (var path in Directory.GetDirectories(temporaryFolder, CopyPrefix + "*"))
            {
                try
                {
                    // A link is not a folder an uninstaller made.
                    var folder = new DirectoryInfo(path);
                    if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                    File.Delete(Path.Combine(path, Installer.UninstallerName));
                    folder.Delete();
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
    private static void DeleteFile(string path, List<string> left)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(path);
        }
    }

    /// <summary>Removes a folder that has nothing in it.  A link to a folder elsewhere is left as it is.</summary>
    private static void RemoveIfEmpty(string path, List<string> left)
    {
        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
            if (folder.EnumerateFileSystemInfos().Any()) return;

            folder.Delete();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(path);
        }
    }

    /// <summary>An <c>[UninstallDelete]</c> line.  The last part of a name can have wildcards.</summary>
    private static void Delete(RecordItem item, List<string> left)
    {
        if (item.Kind == RecordKind.DeleteFolderIfEmpty)
        {
            RemoveIfEmpty(item.Path, left);
            return;
        }

        try
        {
            var folder = Path.GetDirectoryName(item.Path);
            var pattern = Path.GetFileName(item.Path);
            if (folder is null || pattern.Length == 0 || !Directory.Exists(folder)) return;

            foreach (var file in Directory.GetFiles(folder, pattern)) DeleteFile(file, left);
            if (item.Kind != RecordKind.DeleteFilesAndFolders) return;

            foreach (var found in Directory.GetDirectories(folder, pattern))
            {
                try
                {
                    // A link to a folder elsewhere is removed as a link: what it points at is never gone into.
                    Undo.DeleteTree(found);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    left.Add(found);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            left.Add(item.Path);
        }
    }

    /// <summary>A registry line: a value, a key with everything in it, or a key when nothing is left in it.</summary>
    private static void Registry(RecordItem item, IInstallPlaces places, List<string> left)
    {
        // A line with no key would be the root itself.
        var path = item.Path.Trim('\\');
        if (path.Length == 0) return;

        var rootName = item.Root ?? RegistryRoot.Hkcu;
        try
        {
            var root = places.Root(rootName);
            switch (item.Kind)
            {
                case RecordKind.RegistryValue:
                    using (var key = root.OpenSubKey(path, writable: true)) key?.DeleteValue(item.ValueName ?? "", throwOnMissingValue: false);
                    break;

                case RecordKind.RegistryKey:
                    root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
                    break;

                case RecordKind.RegistryKeyIfEmpty:
                    using (var key = root.OpenSubKey(path))
                    {
                        if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0) return;
                    }

                    root.DeleteSubKey(path, throwOnMissingSubKey: false);
                    break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            left.Add(RootName(rootName) + "\\" + path);
        }
    }

    /// <summary>
    /// Removes the application's uninstall entry (TDD 10), so Windows lists it no more.  An entry that names another
    /// folder is another installation's, made after this one, and stays.
    /// </summary>
    private static void RemoveEntry(UninstallRecord record, IInstallPlaces places, List<string> left)
    {
        var rootName = record.AllUsers ? RegistryRoot.Hklm : RegistryRoot.Hkcu;
        var path = UninstallEntry.KeyPath(record.AppId);
        try
        {
            var root = places.Root(rootName);
            using (var key = root.OpenSubKey(path))
            {
                if (key is null) return;
                if (key.GetValue(UninstallEntry.AppPath) is string folder &&
                    !string.Equals(folder.TrimEnd('\\'), record.AppFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            }

            root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            left.Add(RootName(rootName) + "\\" + path);
        }
    }

    private static string RootName(RegistryRoot root) => root == RegistryRoot.Hklm ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
}
