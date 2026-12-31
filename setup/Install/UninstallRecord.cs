using System.Security.Cryptography;
using System.Text;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>What one line of an installation's record is.</summary>
public enum RecordKind : byte
{
    /// <summary>A file the installation put there, shortcuts included.</summary>
    File = 1,

    /// <summary>A folder to remove when nothing is left in it.</summary>
    Folder = 2,

    /// <summary>A registry value to remove (<c>uninsdeletevalue</c>).</summary>
    RegistryValue = 3,

    /// <summary>A registry key to remove with everything in it (<c>uninsdeletekey</c>).</summary>
    RegistryKey = 4,

    /// <summary>A registry key to remove when nothing is left in it (<c>uninsdeletekeyifempty</c>).</summary>
    RegistryKeyIfEmpty = 5,

    /// <summary><c>[UninstallDelete]</c>, <c>Type: files</c>: files to remove, by name or wildcard.</summary>
    DeleteFiles = 6,

    /// <summary><c>[UninstallDelete]</c>, <c>Type: filesandordirs</c>: files and folders to remove.</summary>
    DeleteFilesAndFolders = 7,

    /// <summary><c>[UninstallDelete]</c>, <c>Type: dirifempty</c>: a folder to remove when nothing is left in it.</summary>
    DeleteFolderIfEmpty = 8,
}

/// <summary>One thing the uninstaller has to deal with.</summary>
/// <param name="Path">A file's or folder's full path, or a registry key's path under its root.</param>
/// <param name="Root">The registry root, for the registry kinds.</param>
/// <param name="ValueName">The value's name, for <see cref="RecordKind.RegistryValue"/>; empty is the key's default
/// value.</param>
public sealed record RecordItem(RecordKind Kind, string Path, RegistryRoot? Root = null, string? ValueName = null)
{
    /// <summary>Whether two lines are about the same thing.  Paths and names are not case-sensitive.</summary>
    internal bool Same(RecordItem other) =>
        Kind == other.Kind && Root == other.Root &&
        string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ValueName, other.ValueName, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// An installation's record (TDD 5.3): everything it made, for the uninstaller to remove.  It is the file
/// <c>unins000.mfi</c> beside <c>unins000.exe</c>.  An upgrade adds to it, so what an earlier version installed and a
/// later one doesn't is still removed.  Its layout: the mark <c>MFIUNINS</c>, the layout's version, the lines, and a
/// SHA-256 of all that, so a record that is cut short or changed is never acted on.
/// </summary>
public sealed class UninstallRecord
{
    private const int Version = 1;
    private static readonly byte[] Mark = "MFIUNINS"u8.ToArray();

    /// <summary>The application's id, which names its uninstall entry (TDD 10).</summary>
    public required string AppId { get; init; }

    public required string AppFolder { get; init; }

    /// <summary>True for an installation for everyone who uses the computer.</summary>
    public required bool AllUsers { get; init; }

    public required IReadOnlyList<RecordItem> Items { get; init; }

    /// <summary>This record with an earlier one's lines before its own, each thing once.</summary>
    public UninstallRecord After(UninstallRecord? earlier)
    {
        if (earlier is null) return this;

        var items = new List<RecordItem>(earlier.Items);
        foreach (var item in Items)
        {
            if (!items.Any(item.Same)) items.Add(item);
        }

        return new UninstallRecord { AppId = AppId, AppFolder = AppFolder, AllUsers = AllUsers, Items = items };
    }

    public void Write(string path)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Mark);
            writer.Write(Version);
            writer.Write(AppId);
            writer.Write(AppFolder);
            writer.Write(AllUsers);
            writer.Write(Items.Count);
            foreach (var item in Items)
            {
                writer.Write((byte)item.Kind);
                writer.Write(item.Path);
                writer.Write((byte)(item.Root is null ? 0 : (int)item.Root.Value + 1));
                writer.Write(item.ValueName is not null);
                if (item.ValueName is not null) writer.Write(item.ValueName);
            }
        }

        var bytes = body.ToArray();
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        file.Write(bytes);
        file.Write(SHA256.HashData(bytes));
    }

    /// <summary>The record in a file, or null when there is no file, or it isn't a whole record of this layout.</summary>
    public static UninstallRecord? Read(string path)
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(path)) return null;
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        const int hashLength = 32;
        if (bytes.Length < Mark.Length + hashLength || !bytes.AsSpan(0, Mark.Length).SequenceEqual(Mark)) return null;

        var body = bytes.AsSpan(0, bytes.Length - hashLength);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(body), bytes.AsSpan(bytes.Length - hashLength))) return null;

        try
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, 0, body.Length), Encoding.UTF8);
            reader.ReadBytes(Mark.Length);
            if (reader.ReadInt32() != Version) return null;

            var appId = reader.ReadString();
            var appFolder = reader.ReadString();
            var allUsers = reader.ReadBoolean();
            var count = reader.ReadInt32();
            var items = new List<RecordItem>();
            for (var i = 0; i < count; i++)
            {
                var kind = (RecordKind)reader.ReadByte();
                var itemPath = reader.ReadString();
                var root = reader.ReadByte();
                var name = reader.ReadBoolean() ? reader.ReadString() : null;
                if (!Enum.IsDefined(kind) || root > 2) return null;
                items.Add(new RecordItem(kind, itemPath, root == 0 ? null : (RegistryRoot)(root - 1), name));
            }

            return new UninstallRecord { AppId = appId, AppFolder = appFolder, AllUsers = allUsers, Items = items };
        }
        catch (Exception error) when (error is IOException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}
