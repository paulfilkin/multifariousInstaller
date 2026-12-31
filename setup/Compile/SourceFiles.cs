using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>
/// Finds the files each line of <c>[Files]</c> names (TDD 7.1).  A <c>Source</c> is relative to the script's folder.
/// <c>*</c> and <c>?</c> are taken in the last part of the path only.  With <c>recursesubdirs</c> the same name or
/// wildcard is looked for in every subfolder too, and a file keeps its subfolder under <c>DestDir</c>; with
/// <c>createallsubdirs</c> the subfolders that end up with no file are recorded, so setup makes them.  Hidden and
/// system files are taken like any other.  The files of a line are in the order of their folders, each folder's files
/// by name, whatever the case, so the same folder always gives the same installer.  A folder's files come before those
/// of the folders in it because files of a kind then sit together, which compresses smaller: 0.9 % on the two
/// projects measured (TDD 7.2).
/// </summary>
internal static class SourceFiles
{
    public static (List<SourceFile> Files, List<PackagedFolder> Folders) Find(ScriptModel script, List<ScriptError> errors)
    {
        var files = new List<SourceFile>();
        var folders = new List<PackagedFolder>();

        for (var index = 0; index < script.Files.Count; index++)
        {
            var entry = script.Files[index];
            var source = entry.Source.Trim();
            var recurse = entry.Flags.HasFlag(FileFlags.RecurseSubdirs);
            if (entry.Flags.HasFlag(FileFlags.CreateAllSubdirs) && !recurse)
            {
                errors.Add(ScriptErrors.CreateAllSubdirsAlone(entry.Origin));
                continue;
            }

            string folder, name;
            try
            {
                var full = Path.GetFullPath(Path.Combine(script.Folder, source));
                folder = Path.GetDirectoryName(full) ?? "";
                name = Path.GetFileName(full);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
                errors.Add(ScriptErrors.SourceNotFound(entry.Origin, source));
                continue;
            }

            if (HasWildcard(folder))
            {
                errors.Add(ScriptErrors.SourceWildcardInFolder(entry.Origin, source));
                continue;
            }

            var wildcard = HasWildcard(name);
            if (name.Length == 0 || folder.Length == 0 || !Directory.Exists(folder))
            {
                errors.Add(wildcard ? ScriptErrors.SourceNoMatch(entry.Origin, source) : ScriptErrors.SourceNotFound(entry.Origin, source));
                continue;
            }

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = recurse,
                AttributesToSkip = 0,
                MatchType = MatchType.Win32,
                MatchCasing = MatchCasing.CaseInsensitive,
                IgnoreInaccessible = false,
            };

            try
            {
                var found = Directory.EnumerateFiles(folder, name, options)
                    .Select(path => (Full: path, Relative: Path.GetRelativePath(folder, path)))
                    .OrderBy(file => Path.GetDirectoryName(file.Relative) ?? "", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(file => file.Relative, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (found.Count == 0)
                {
                    errors.Add(wildcard ? ScriptErrors.SourceNoMatch(entry.Origin, source) : ScriptErrors.SourceNotFound(entry.Origin, source));
                    continue;
                }

                foreach (var (full, relative) in found)
                {
                    var information = new FileInfo(full);
                    files.Add(new SourceFile(full, new PackagedFile(index, relative, information.Length, information.LastWriteTimeUtc)));
                }

                if (!entry.Flags.HasFlag(FileFlags.CreateAllSubdirs)) continue;

                // A folder is made by the first file installed in it or below it, so only the others are recorded.
                var withFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (_, relative) in found)
                {
                    for (var parent = Path.GetDirectoryName(relative); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                        withFiles.Add(parent);
                }

                folders.AddRange(Directory.EnumerateDirectories(folder, "*", options)
                    .Select(path => Path.GetRelativePath(folder, path))
                    .Where(relative => !withFiles.Contains(relative))
                    .OrderBy(relative => relative, StringComparer.OrdinalIgnoreCase)
                    .Select(relative => new PackagedFolder(index, relative)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                errors.Add(ScriptErrors.SourceNotRead(entry.Origin, source, error.Message));
            }
        }

        return (files, folders);
    }

    private static bool HasWildcard(string text) => text.Contains('*') || text.Contains('?');
}
