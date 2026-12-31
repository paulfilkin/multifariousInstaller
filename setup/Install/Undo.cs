using System.Globalization;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// What an installation has changed so far, so a failure or a cancel can put all of it back (TDD 5.2).  Every change
/// to a file, a folder or the registry goes through here.  A file or folder that is replaced or deleted is moved to a
/// folder beside the installation folder first; it is put back if the installation doesn't finish, and removed when
/// it does.
/// </summary>
/// <param name="appFolder">The installation folder.  What is set aside goes to a folder beside it, which is on the
/// same drive for nearly everything an installation replaces, so setting a file aside is a rename.</param>
[SupportedOSPlatform("windows")]
internal sealed class Undo(string appFolder)
{
    private readonly List<Action> steps = [];
    private readonly List<string> setAsideElsewhere = [];
    private string? setAside;
    private int count;

    /// <summary>The folders this run made, in the order it made them.</summary>
    public List<string> CreatedFolders { get; } = [];

    /// <summary>Makes a folder and those above it that aren't there.</summary>
    public void CreateFolder(string path)
    {
        if (Directory.Exists(path)) return;

        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent)) CreateFolder(parent);

        Directory.CreateDirectory(path);
        CreatedFolders.Add(path);
        steps.Add(() =>
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
        });
    }

    /// <summary>Records a file this run made where there was none.</summary>
    public void Created(string file) => steps.Add(() => Remove(file));

    /// <summary>Puts a new file where one already is.  The one that was there is set aside.</summary>
    public void Replace(string newFile, string path)
    {
        var kept = Next();
        File.Move(path, kept);
        try
        {
            File.Move(newFile, path);
        }
        catch
        {
            File.Move(kept, path);
            throw;
        }

        steps.Add(() =>
        {
            Remove(path);
            File.Move(kept, path);
        });
    }

    /// <summary>Takes a file away.</summary>
    public void DeleteFile(string path)
    {
        var kept = Next();
        File.Move(path, kept);
        steps.Add(() => File.Move(kept, path));
    }

    /// <summary>Takes a folder away, with everything in it.</summary>
    public void DeleteFolder(string path)
    {
        var kept = Next();
        try
        {
            Directory.Move(path, kept);
        }
        catch (IOException) when (!SameDrive(path, kept))
        {
            // A folder can't be moved to another drive, so this one is set aside where it is, under another name.
            kept = path.TrimEnd('\\') + Suffix();
            Directory.Move(path, kept);
            setAsideElsewhere.Add(kept);
        }

        steps.Add(() => Directory.Move(kept, path));
    }

    /// <summary>Takes away a folder that has nothing in it.</summary>
    public void DeleteEmptyFolder(string path)
    {
        Directory.Delete(path);
        steps.Add(() => Directory.CreateDirectory(path));
    }

    /// <summary>Opens a registry key for writing, making it and the keys above it that aren't there.</summary>
    public RegistryKey CreateKey(RegistryKey root, string subkey)
    {
        var existing = root.OpenSubKey(subkey, writable: true);
        if (existing is not null) return existing;

        // Undoing removes the highest key this made, and so everything under it.
        var made = "";
        foreach (var part in subkey.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            made = made.Length == 0 ? part : made + "\\" + part;
            using var level = root.OpenSubKey(made);
            if (level is null) break;
        }

        var key = root.CreateSubKey(subkey, writable: true);
        steps.Add(() => root.DeleteSubKeyTree(made, throwOnMissingSubKey: false));
        return key;
    }

    /// <summary>Sets a value.  An empty name is the key's default value.</summary>
    public void SetValue(RegistryKey root, string subkey, RegistryKey key, string name, object value, RegistryValueKind kind)
    {
        RecordValue(root, subkey, key, name);
        key.SetValue(name, value, kind);
    }

    /// <summary>Takes a value away, if it is there.</summary>
    public void DeleteValue(RegistryKey root, string subkey, RegistryKey key, string name)
    {
        if (!Has(key, name)) return;

        RecordValue(root, subkey, key, name);
        key.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>
    /// Puts everything back, the last change first.
    /// </summary>
    /// <returns>What could not be put back, in Windows' words.  Empty when all of it was.</returns>
    public List<string> Back()
    {
        var failures = new List<string>();
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            try
            {
                steps[i]();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                failures.Add(Native.ErrorText(error));
            }
        }

        steps.Clear();

        // Everything set aside has gone back, so the folder that held it is empty.
        try
        {
            if (setAside is not null && Directory.Exists(setAside)) Directory.Delete(setAside);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failures.Add(Native.ErrorText(error));
        }

        return failures;
    }

    /// <summary>
    /// The installation is done: what was set aside is removed, and nothing can be put back after this.
    /// </summary>
    /// <returns>What was set aside and could not be removed, such as a program that is still running.</returns>
    public List<string> Keep()
    {
        steps.Clear();

        var left = new List<string>();
        foreach (var path in setAsideElsewhere.Append(setAside).OfType<string>())
        {
            try
            {
                DeleteTree(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                left.Add(path);
            }
        }

        return left;
    }

    /// <summary>
    /// Removes a folder and what is in it.  A link to a folder elsewhere is removed as a link: what it points at is
    /// never gone into.
    /// </summary>
    internal static void DeleteTree(string path)
    {
        var folder = new DirectoryInfo(path);
        if (!folder.Exists) return;

        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            folder.Delete();
            return;
        }

        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo)
            {
                DeleteTree(entry.FullName);
            }
            else
            {
                entry.Attributes = FileAttributes.Normal;
                entry.Delete();
            }
        }

        folder.Attributes = FileAttributes.Directory;
        folder.Delete();
    }

    private static void Remove(string file)
    {
        if (!File.Exists(file)) return;
        File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
    }

    private static bool Has(RegistryKey key, string name) =>
        key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);

    private void RecordValue(RegistryKey root, string subkey, RegistryKey key, string name)
    {
        var had = Has(key, name);
        var value = had ? key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) : null;
        var kind = had ? key.GetValueKind(name) : RegistryValueKind.None;
        steps.Add(() =>
        {
            using var again = root.OpenSubKey(subkey, writable: true);
            if (again is null) return;
            if (had && value is not null) again.SetValue(name, value, kind);
            else again.DeleteValue(name, throwOnMissingValue: false);
        });
    }

    /// <summary>A path for the next thing to be set aside, in the folder for them, which is made at the first.</summary>
    private string Next()
    {
        if (setAside is null)
        {
            var folder = appFolder.TrimEnd('\\');
            var parent = Path.GetDirectoryName(folder);
            if (!string.IsNullOrEmpty(parent)) CreateFolder(parent);

            var beside = string.IsNullOrEmpty(parent) ? Path.Combine(folder, Suffix().TrimStart('.')) : folder + Suffix();
            Directory.CreateDirectory(beside);
            setAside = beside;

            // Undone after everything set aside has gone back, so it is empty by then.
            steps.Add(() =>
            {
                if (Directory.Exists(beside) && !Directory.EnumerateFileSystemEntries(beside).Any()) Directory.Delete(beside);
            });
        }

        return Path.Combine(setAside, (++count).ToString("D5", CultureInfo.InvariantCulture));
    }

    private static string Suffix() => ".mfi-undo-" + Guid.NewGuid().ToString("N")[..8];

    private static bool SameDrive(string first, string second) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(first)), Path.GetPathRoot(Path.GetFullPath(second)), StringComparison.OrdinalIgnoreCase);
}
