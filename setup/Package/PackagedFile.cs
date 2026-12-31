namespace MultifariousInstaller.Setup.Package;

/// <summary>
/// A file an installer carries (TDD 7.2).  The files' bytes follow one another in the installer's contents in the
/// order of the list.
/// </summary>
/// <param name="Entry">Which line of <c>[Files]</c> the file comes from, counted from 0 in the script's model.  That
/// line has the folder it is installed in and its flags.</param>
/// <param name="Path">The file's path under that folder: its name, with its subfolder before it when the line has
/// <c>recursesubdirs</c>.</param>
/// <param name="Size">Its length in bytes.</param>
/// <param name="Modified">When the source file was last changed, in UTC.</param>
public sealed record PackagedFile(int Entry, string Path, long Size, DateTime Modified);

/// <summary>
/// A folder with no file in it that a line of <c>[Files]</c> with <c>createallsubdirs</c> has setup make.
/// </summary>
/// <param name="Entry">Which line of <c>[Files]</c>, counted from 0.</param>
/// <param name="Path">The folder's path under the line's <c>DestDir</c>.</param>
public sealed record PackagedFolder(int Entry, string Path);

/// <summary>A file to go into an installer: where it is now, and what the installer records about it.</summary>
internal sealed record SourceFile(string FullPath, PackagedFile Packaged);

/// <summary>A source file could not be read while the installer was being written, or changed in that time.</summary>
internal sealed class SourceFileException(SourceFile file, string message, Exception? inner = null) : IOException(message, inner)
{
    public SourceFile File { get; } = file;
}
