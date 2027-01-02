using System.Text;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Package;

/// <summary>One block of the files' stream: its length in the installer, and the length it expands to.</summary>
internal readonly record struct PackageBlock(int CompressedLength, int Length);

/// <summary>What an installer's contents list holds (TDD 7.2).</summary>
internal sealed record PackageContents(ScriptModel Script, IReadOnlyList<Language> Languages,
    IReadOnlyList<PackagedFile> Files, IReadOnlyList<PackagedFolder> Folders, IReadOnlyList<PackageBlock> Blocks)
{
    /// <summary>The uninstaller's signature, or null when the installer was made without a signed one.</summary>
    public ProgramSignature? UninstallerSignature { get; init; }
}

/// <summary>
/// Writes an installer's contents list and reads it back, field by field in one fixed order, with no reflection, so
/// the setup engine can read it under NativeAOT.  The two halves must be kept in step: a test writes every sample
/// script and compares what comes back.
/// </summary>
internal static class ContentsList
{
    public static byte[] Write(PackageContents contents)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        var script = contents.Script;
        var folder = script.Folder;

        writer.Write(PathInData(script.File, folder));

        writer.Write(script.Setup.Count);
        foreach (var directive in script.Setup.Values)
        {
            Write(writer, directive.Origin, folder);
            writer.Write(directive.Name);
            writer.Write(directive.Value);
        }

        writer.Write(script.Languages.Count);
        foreach (var language in script.Languages)
        {
            Write(writer, language.Origin, folder);
            writer.Write(language.Name);
            writer.Write(language.MessagesFile);
        }

        writer.Write(script.CustomMessages.Count);
        foreach (var message in script.CustomMessages)
        {
            Write(writer, message.Origin, folder);
            Write(writer, message.Language);
            writer.Write(message.Name);
            writer.Write(message.Text);
        }

        writer.Write(script.Tasks.Count);
        foreach (var task in script.Tasks)
        {
            Write(writer, task.Origin, folder);
            writer.Write(task.Name);
            writer.Write(task.Description);
            Write(writer, task.GroupDescription);
            writer.Write(task.Unchecked);
        }

        writer.Write(script.Files.Count);
        foreach (var file in script.Files)
        {
            Write(writer, file.Origin, folder);
            writer.Write(file.Source);
            writer.Write(file.DestDir);
            writer.Write((int)file.Flags);
        }

        writer.Write(script.Icons.Count);
        foreach (var icon in script.Icons)
        {
            Write(writer, icon.Origin, folder);
            writer.Write(icon.Name);
            writer.Write(icon.Filename);
            Write(writer, icon.WorkingDir);
            Write(writer, icon.IconFilename);
            Write(writer, icon.Parameters);
            Write(writer, icon.Comment);
            Write(writer, icon.Tasks);
        }

        writer.Write(script.Registry.Count);
        foreach (var entry in script.Registry)
        {
            Write(writer, entry.Origin, folder);
            writer.Write((int)entry.Root);
            writer.Write(entry.Subkey);
            writer.Write((int)entry.ValueType);
            Write(writer, entry.ValueName);
            Write(writer, entry.ValueData);
            writer.Write((int)entry.Flags);
            Write(writer, entry.Tasks);
        }

        writer.Write(script.Run.Count);
        foreach (var run in script.Run)
        {
            Write(writer, run.Origin, folder);
            writer.Write(run.Filename);
            Write(writer, run.Description);
            writer.Write((int)run.Flags);
            Write(writer, run.Check);
        }

        Write(writer, script.InstallDelete, folder);
        Write(writer, script.UninstallDelete, folder);

        writer.Write(script.Code.Count);
        foreach (var line in script.Code)
        {
            Write(writer, line.Origin, folder);
            writer.Write(line.Text);
        }

        writer.Write(script.CustomMessageUses.Count);
        foreach (var use in script.CustomMessageUses)
        {
            Write(writer, use.Origin, folder);
            writer.Write(use.Name);
        }

        writer.Write(contents.Languages.Count);
        foreach (var language in contents.Languages)
        {
            writer.Write(language.Name);
            writer.Write(language.Options.Name);
            writer.Write(language.Options.Id);
            writer.Write(language.Options.CodePage);
            writer.Write(language.Options.RightToLeft);
            Write(writer, language.Options.Fonts);
            Write(writer, language.Messages);
            Write(writer, language.CustomMessages);
        }

        writer.Write(contents.Files.Count);
        foreach (var file in contents.Files)
        {
            writer.Write(file.Entry);
            writer.Write(file.Path);
            writer.Write(file.Size);
            writer.Write(file.Modified.ToUniversalTime().Ticks);
        }

        writer.Write(contents.Folders.Count);
        foreach (var packagedFolder in contents.Folders)
        {
            writer.Write(packagedFolder.Entry);
            writer.Write(packagedFolder.Path);
        }

        writer.Write(contents.Blocks.Count);
        foreach (var block in contents.Blocks)
        {
            writer.Write(block.CompressedLength);
            writer.Write(block.Length);
        }

        var signature = contents.UninstallerSignature;
        writer.Write(signature is not null);
        if (signature is not null)
        {
            writer.Write(signature.Checksum);
            writer.Write(signature.Entry);
            writer.Write(signature.Added.Length);
            writer.Write(signature.Added);
        }

        writer.Flush();
        return stream.ToArray();
    }

    public static PackageContents Read(byte[] bytes)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);

        var file = reader.ReadString();

        var setup = new Dictionary<string, SetupDirective>(StringComparer.OrdinalIgnoreCase);
        for (var i = ReadCount(reader); i > 0; i--)
        {
            var directive = new SetupDirective(ReadOrigin(reader), reader.ReadString(), reader.ReadString());
            setup[directive.Name] = directive;
        }

        var languageEntries = ReadList(reader, static r => new LanguageEntry(ReadOrigin(r), r.ReadString(), r.ReadString()));
        var customMessages = ReadList(reader, static r => new CustomMessageEntry(ReadOrigin(r), ReadText(r), r.ReadString(), r.ReadString()));
        var tasks = ReadList(reader, static r => new TaskEntry(ReadOrigin(r), r.ReadString(), r.ReadString(), ReadText(r), r.ReadBoolean()));
        var files = ReadList(reader, static r => new FileEntry(ReadOrigin(r), r.ReadString(), r.ReadString(), (FileFlags)r.ReadInt32()));
        var icons = ReadList(reader, static r =>
            new IconEntry(ReadOrigin(r), r.ReadString(), r.ReadString(), ReadText(r), ReadText(r), ReadText(r), ReadText(r), ReadCondition(r)));
        var registry = ReadList(reader, static r => new RegistryEntry(ReadOrigin(r), (RegistryRoot)r.ReadInt32(), r.ReadString(),
            (RegistryValueType)r.ReadInt32(), ReadText(r), ReadText(r), (RegistryFlags)r.ReadInt32(), ReadCondition(r)));
        var run = ReadList(reader, static r => new RunEntry(ReadOrigin(r), r.ReadString(), ReadText(r), (RunFlags)r.ReadInt32(), ReadCondition(r)));
        var installDelete = ReadList(reader, static r => new DeleteEntry(ReadOrigin(r), (DeleteType)r.ReadInt32(), r.ReadString()));
        var uninstallDelete = ReadList(reader, static r => new DeleteEntry(ReadOrigin(r), (DeleteType)r.ReadInt32(), r.ReadString()));
        var code = ReadList(reader, static r => new SourceLine(ReadOrigin(r), r.ReadString()));
        var uses = ReadList(reader, static r => new CustomMessageUse(ReadOrigin(r), r.ReadString()));

        var script = new ScriptModel
        {
            File = file,
            Setup = setup,
            Languages = languageEntries,
            CustomMessages = customMessages,
            Tasks = tasks,
            Files = files,
            Icons = icons,
            Registry = registry,
            Run = run,
            InstallDelete = installDelete,
            UninstallDelete = uninstallDelete,
            Code = code,
            CustomMessageUses = uses,
        };

        var languages = ReadList(reader, static r => new Language
        {
            Name = r.ReadString(),
            Options = new LanguageOptions(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean(), ReadTexts(r)),
            Messages = ReadTexts(r),
            CustomMessages = ReadTexts(r),
        });

        var packagedFiles = ReadList(reader, static r =>
            new PackagedFile(r.ReadInt32(), r.ReadString(), r.ReadInt64(), new DateTime(r.ReadInt64(), DateTimeKind.Utc)));
        var folders = ReadList(reader, static r => new PackagedFolder(r.ReadInt32(), r.ReadString()));
        var blocks = ReadList(reader, static r => new PackageBlock(r.ReadInt32(), r.ReadInt32()));
        var signature = reader.ReadBoolean()
            ? new ProgramSignature(ReadBytes(reader, PeImage.ChecksumLength), ReadBytes(reader, PeImage.EntryLength), ReadBytes(reader, ReadCount(reader)))
            : null;

        if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("The contents list has more in it than it should.");
        return new PackageContents(script, languages, packagedFiles, folders, blocks) { UninstallerSignature = signature };
    }

    /// <summary>
    /// A script file's path as the installer records it: relative to the script's folder, or its name alone when it
    /// is somewhere else.  The full path names folders on the computer the installer was made on, which are nobody
    /// else's business; the engine needs the file only to name it beside a line number.
    /// </summary>
    internal static string PathInData(string file, string folder)
    {
        if (folder.Length == 0 || !Path.IsPathRooted(file)) return file;
        var relative = Path.GetRelativePath(folder, file);
        return Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal) ? Path.GetFileName(file) : relative;
    }

    private static void Write(BinaryWriter writer, Origin origin, string folder)
    {
        writer.Write(PathInData(origin.File, folder));
        writer.Write(origin.Line);
    }

    /// <summary>A text that may not be there.</summary>
    private static void Write(BinaryWriter writer, string? text)
    {
        writer.Write(text is not null);
        if (text is not null) writer.Write(text);
    }

    private static void Write(BinaryWriter writer, IReadOnlyList<DeleteEntry> entries, string folder)
    {
        writer.Write(entries.Count);
        foreach (var entry in entries)
        {
            Write(writer, entry.Origin, folder);
            writer.Write((int)entry.Type);
            writer.Write(entry.Name);
        }
    }

    private static void Write(BinaryWriter writer, IReadOnlyDictionary<string, string> texts)
    {
        writer.Write(texts.Count);
        foreach (var (name, text) in texts)
        {
            writer.Write(name);
            writer.Write(text);
        }
    }

    /// <summary>A condition as a tree: 0 for none, 1 a name, 2 not, 3 and, 4 or.</summary>
    private static void Write(BinaryWriter writer, Condition? condition)
    {
        switch (condition)
        {
            case null:
                writer.Write((byte)0);
                break;
            case ConditionName name:
                writer.Write((byte)1);
                writer.Write(name.Name);
                break;
            case ConditionNot not:
                writer.Write((byte)2);
                Write(writer, not.Operand);
                break;
            case ConditionAnd and:
                writer.Write((byte)3);
                Write(writer, and.Left);
                Write(writer, and.Right);
                break;
            case ConditionOr or:
                writer.Write((byte)4);
                Write(writer, or.Left);
                Write(writer, or.Right);
                break;
            default:
                throw new InvalidOperationException($"The condition {condition.GetType().Name} has no place in an installer's data.");
        }
    }

    private static int ReadCount(BinaryReader reader)
    {
        var count = reader.ReadInt32();
        return count >= 0 ? count : throw new InvalidDataException("A count in the contents list is below zero.");
    }

    private static byte[] ReadBytes(BinaryReader reader, int count)
    {
        var bytes = reader.ReadBytes(count);
        return bytes.Length == count ? bytes : throw new EndOfStreamException("The contents list ends inside the uninstaller's signature.");
    }

    private static List<T> ReadList<T>(BinaryReader reader, Func<BinaryReader, T> one)
    {
        var list = new List<T>();
        for (var i = ReadCount(reader); i > 0; i--) list.Add(one(reader));
        return list;
    }

    private static Origin ReadOrigin(BinaryReader reader) => new(reader.ReadString(), reader.ReadInt32());

    private static string? ReadText(BinaryReader reader) => reader.ReadBoolean() ? reader.ReadString() : null;

    private static Dictionary<string, string> ReadTexts(BinaryReader reader)
    {
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = ReadCount(reader); i > 0; i--)
        {
            var name = reader.ReadString();
            texts[name] = reader.ReadString();
        }

        return texts;
    }

    private static Condition? ReadCondition(BinaryReader reader) => reader.ReadByte() switch
    {
        0 => null,
        1 => new ConditionName(reader.ReadString()),
        2 => new ConditionNot(Required(reader)),
        3 => new ConditionAnd(Required(reader), Required(reader)),
        4 => new ConditionOr(Required(reader), Required(reader)),
        _ => throw new InvalidDataException("A condition in the contents list is of no known kind."),
    };

    private static Condition Required(BinaryReader reader) =>
        ReadCondition(reader) ?? throw new InvalidDataException("A condition in the contents list has a part missing.");
}
