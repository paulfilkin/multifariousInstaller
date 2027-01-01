using System.Security.Cryptography;
using System.Text;
using MultifariousInstaller.Setup.Messages;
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
/// An installation's record (TDD 5.3): everything it made, for the uninstaller to remove, and what the uninstaller
/// shows while it does.  It is the file <c>unins000.mfi</c> beside <c>unins000.exe</c>.  An upgrade adds to it, so
/// what an earlier version installed and a later one doesn't is still removed.  Its layout: the mark
/// <c>MFIUNINS</c>, the layout's version, the application, the language with the uninstaller's texts and the
/// script's custom messages, the Start menu folder's name, the lines, the script's <c>[Code]</c>, the mutexes its
/// <c>AppMutex</c> names, and a SHA-256 of all that, so a record that is cut short or changed is never acted on.
/// </summary>
public sealed class UninstallRecord
{
    /// <summary>The layout this code writes and reads.  A record of another layout is read as no record.  Layout 3
    /// added what the uninstaller runs the script's code from, and layout 4 the mutexes it looks for.</summary>
    private const int Version = 4;

    private static readonly byte[] Mark = "MFIUNINS"u8.ToArray();

    /// <summary>The application's id, which names its uninstall entry (TDD 10).</summary>
    public required string AppId { get; init; }

    /// <summary><c>AppName</c>, which the uninstaller's texts name the application by.</summary>
    public required string AppName { get; init; }

    public required string AppFolder { get; init; }

    /// <summary>True for an installation for everyone who uses the computer.</summary>
    public required bool AllUsers { get; init; }

    /// <summary>The script has <c>ChangesAssociations=yes</c>: Windows is told again when the installation goes.</summary>
    public bool ChangesAssociations { get; init; }

    /// <summary>The language of the installation, with the texts the uninstaller shows
    /// (<see cref="Uninstaller.Messages"/>) and no others, and the script's custom messages when it has code, for
    /// <c>{cm:Name}</c> in a text the code expands.</summary>
    public required Language Language { get; init; }

    /// <summary>The Start menu folder's name, for <c>{group}</c> in a text the code expands.</summary>
    public string GroupName { get; init; } = "";

    public required IReadOnlyList<RecordItem> Items { get; init; }

    /// <summary>The script's <c>[Code]</c> as the reader kept it, each line with its file and line; empty for a
    /// script without code.  The uninstaller runs its events from it (TDD 4.6).</summary>
    public IReadOnlyList<SourceLine> Code { get; init; } = [];

    /// <summary>The mutexes the script's <c>AppMutex</c> names: while one is there the application is running, and
    /// the uninstaller asks for it to be closed (TDD 6.3).  Empty for a script without the directive.</summary>
    public IReadOnlyList<string> Mutexes { get; init; } = [];

    /// <summary>One of the uninstaller's texts with the application's name where the text has <c>%1</c>.  Empty
    /// for a text the record doesn't have.</summary>
    public string Text(string id) => Language.Messages.ContainsKey(id) ? Language.Message(id, AppName) : "";

    /// <summary>This record with an earlier one's lines before its own, each thing once.  The code and the mutexes
    /// are this record's: the uninstaller is the latest version's, and runs the latest version's code.</summary>
    public UninstallRecord After(UninstallRecord? earlier)
    {
        if (earlier is null) return this;

        var items = new List<RecordItem>(earlier.Items);
        foreach (var item in Items)
        {
            if (!items.Any(item.Same)) items.Add(item);
        }

        return new UninstallRecord
        {
            AppId = AppId, AppName = AppName, AppFolder = AppFolder, AllUsers = AllUsers,
            ChangesAssociations = ChangesAssociations || earlier.ChangesAssociations, Language = Language,
            GroupName = GroupName, Items = items, Code = Code, Mutexes = Mutexes,
        };
    }

    public void Write(string path)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Mark);
            writer.Write(Version);
            writer.Write(AppId);
            writer.Write(AppName);
            writer.Write(AppFolder);
            writer.Write(AllUsers);
            writer.Write(ChangesAssociations);

            writer.Write(Language.Name);
            writer.Write(Language.Options.Name);
            writer.Write(Language.Options.Id);
            writer.Write(Language.Options.CodePage);
            writer.Write(Language.Options.RightToLeft);
            Write(writer, Language.Options.Fonts);
            Write(writer, Language.Messages);
            Write(writer, Language.CustomMessages);
            writer.Write(GroupName);

            writer.Write(Items.Count);
            foreach (var item in Items)
            {
                writer.Write((byte)item.Kind);
                writer.Write(item.Path);
                writer.Write((byte)(item.Root is null ? 0 : (int)item.Root.Value + 1));
                writer.Write(item.ValueName is not null);
                if (item.ValueName is not null) writer.Write(item.ValueName);
            }

            writer.Write(Code.Count);
            foreach (var line in Code)
            {
                writer.Write(line.Origin.File);
                writer.Write(line.Origin.Line);
                writer.Write(line.Text);
            }

            writer.Write(Mutexes.Count);
            foreach (var mutex in Mutexes) writer.Write(mutex);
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
            var appName = reader.ReadString();
            var appFolder = reader.ReadString();
            var allUsers = reader.ReadBoolean();
            var associations = reader.ReadBoolean();

            var languageName = reader.ReadString();
            var options = new LanguageOptions(reader.ReadString(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), ReadTexts(reader));
            var language = new Language
            {
                Name = languageName,
                Options = options,
                Messages = ReadTexts(reader),
                CustomMessages = ReadTexts(reader),
            };
            var groupName = reader.ReadString();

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

            var lines = reader.ReadInt32();
            if (lines < 0) return null;

            var code = new List<SourceLine>();
            for (var i = 0; i < lines; i++) code.Add(new SourceLine(new Origin(reader.ReadString(), reader.ReadInt32()), reader.ReadString()));

            var names = reader.ReadInt32();
            if (names < 0) return null;

            var mutexes = new List<string>();
            for (var i = 0; i < names; i++) mutexes.Add(reader.ReadString());

            return new UninstallRecord
            {
                AppId = appId, AppName = appName, AppFolder = appFolder, AllUsers = allUsers,
                ChangesAssociations = associations, Language = language, GroupName = groupName, Items = items, Code = code,
                Mutexes = mutexes,
            };
        }
        catch (Exception error) when (error is IOException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Texts by name, in the order of their names, so the same texts always make the same bytes.</summary>
    private static void Write(BinaryWriter writer, IReadOnlyDictionary<string, string> texts)
    {
        writer.Write(texts.Count);
        foreach (var (name, text) in texts.OrderBy(each => each.Key, StringComparer.OrdinalIgnoreCase))
        {
            writer.Write(name);
            writer.Write(text);
        }
    }

    private static Dictionary<string, string> ReadTexts(BinaryReader reader)
    {
        var count = reader.ReadInt32();
        if (count < 0) throw new FormatException();

        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < count; i++)
        {
            var name = reader.ReadString();
            texts[name] = reader.ReadString();
        }

        return texts;
    }
}
