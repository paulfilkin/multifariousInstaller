using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Messages;

/// <summary>What loading a script's languages gave: the languages, or the errors.  There are no languages when there
/// is an error.</summary>
public sealed record LanguagesResult(IReadOnlyList<Language>? Languages, IReadOnlyList<ScriptError> Errors)
{
    public bool Succeeded => Languages is not null;
}

/// <summary>
/// Gives each of a script's languages its texts (TDD 4.5).  A language starts from the bundled <c>Default.isl</c>,
/// takes the file its <c>[Languages]</c> entry names over that, then the script's <c>[CustomMessages]</c>: those for
/// every language first, then those written <c>language.Name=text</c>.  A message a file lacks is therefore
/// <c>Default.isl</c>'s.  Every error is given, as the script reader gives them.
/// </summary>
public static class SetupLanguages
{
    /// <summary>The file every language starts from, in the compiler's folder.</summary>
    public const string DefaultFile = "Default.isl";

    /// <summary>The name of the one language of a script with no <c>[Languages]</c>.  It is the name an
    /// installation made by Inno Setup from such a script records (TDD 10).</summary>
    public const string DefaultName = "default";

    private const string CompilerPrefix = "compiler:";

    /// <param name="script">The script, as <see cref="ScriptReader.Read"/> gave it.</param>
    /// <param name="compilerFolder">The folder that holds the bundled message files (TDD 11): <c>compiler:</c> in a
    /// <c>MessagesFile</c> is this folder.  Any other path is relative to the script's folder.</param>
    /// <param name="readFile">A file's bytes from its full path, or null when there is no such file.  Left out, files
    /// are read from disk.</param>
    public static LanguagesResult Load(ScriptModel script, string compilerFolder, Func<string, byte[]?>? readFile = null)
    {
        var errors = new List<ScriptError>();
        readFile ??= static name => File.Exists(name) ? File.ReadAllBytes(name) : null;
        compilerFolder = Path.GetFullPath(compilerFolder);

        var defaultPath = Path.Combine(compilerFolder, DefaultFile);
        var defaultBytes = readFile(defaultPath);
        if (defaultBytes is null)
        {
            errors.Add(ScriptErrors.DefaultMessagesNotFound(defaultPath));
            return new LanguagesResult(null, errors);
        }

        var defaults = MessageFile.Read(defaultPath, defaultBytes, errors);
        if (defaults is null) return new LanguagesResult(null, errors);

        var entries = script.Languages.Count > 0
            ? script.Languages
            : [new LanguageEntry(new Origin(script.File, 0), DefaultName, CompilerPrefix + DefaultFile)];

        var languages = new List<Language>();
        var read = new Dictionary<string, MessageFile?>(StringComparer.OrdinalIgnoreCase) { [defaultPath] = defaults };
        var seen = new Dictionary<string, LanguageEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (seen.TryGetValue(entry.Name, out var first))
            {
                errors.Add(ScriptErrors.DuplicateLanguage(entry.Origin, entry.Name, first.Origin.Line));
                continue;
            }

            seen[entry.Name] = entry;

            var file = MessagesFile(entry, script, compilerFolder, readFile, read, errors);
            if (file is null) continue;

            // A message Default.isl doesn't have is a mistyped id, or one from another version of Inno Setup.
            var known = true;
            foreach (var (id, line) in file.Messages.OrderBy(message => message.Value.Origin.Line))
            {
                if (defaults.Messages.ContainsKey(id)) continue;
                errors.Add(ScriptErrors.UnknownMessage(line.Origin, id));
                known = false;
            }

            if (known) languages.Add(Merge(entry.Name, defaults, file, script));
        }

        // Every {cm:Name} in the script needs its message in every language.
        if (errors.Count == 0)
        {
            foreach (var use in script.CustomMessageUses)
            {
                var without = languages.Where(language => !language.CustomMessages.ContainsKey(use.Name))
                    .Select(language => language.Name)
                    .ToList();
                if (without.Count > 0) errors.Add(ScriptErrors.CustomMessageMissing(use.Origin, use.Name, without));
            }
        }

        return new LanguagesResult(errors.Count == 0 ? languages : null, errors);
    }

    /// <summary>The message file a <c>[Languages]</c> entry names, or null with its errors added.  A file two
    /// languages name is read once.</summary>
    private static MessageFile? MessagesFile(LanguageEntry entry, ScriptModel script, string compilerFolder,
        Func<string, byte[]?> readFile, Dictionary<string, MessageFile?> read, List<ScriptError> errors)
    {
        var name = entry.MessagesFile.Trim();
        if (name.Contains(','))
        {
            errors.Add(ScriptErrors.SeveralMessagesFiles(entry.Origin));
            return null;
        }

        var path = name.StartsWith(CompilerPrefix, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(compilerFolder, name[CompilerPrefix.Length..])
            : Path.Combine(script.Folder, name);
        path = Path.GetFullPath(path);

        if (read.TryGetValue(path, out var file)) return file;

        var bytes = readFile(path);
        if (bytes is null) errors.Add(ScriptErrors.MessagesFileNotFound(entry.Origin, name));
        else file = MessageFile.Read(path, bytes, errors);

        read[path] = file;
        return file;
    }

    private static Language Merge(string name, MessageFile defaults, MessageFile file, ScriptModel script)
    {
        var options = Texts(defaults.Options, file.Options);
        var messages = Texts(defaults.Messages, file.Messages);
        var customMessages = Texts(defaults.CustomMessages, file.CustomMessages);

        // The script's texts for every language, then its texts for this one, wherever the lines are.
        foreach (var message in script.CustomMessages.Where(message => message.Language is null))
            customMessages[message.Name] = message.Text;
        foreach (var message in script.CustomMessages.Where(message => name.Equals(message.Language, StringComparison.OrdinalIgnoreCase)))
            customMessages[message.Name] = message.Text;

        var fonts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (option, value) in options)
        {
            if (option.Contains("Font", StringComparison.OrdinalIgnoreCase) && !IsObsolete(option)) fonts[option] = value;
        }

        return new Language
        {
            Name = name,
            Options = new LanguageOptions(
                LanguageOptions.DecodeName(options.GetValueOrDefault("LanguageName", "")),
                LanguageOptions.ParseId(options.GetValueOrDefault("LanguageID", "0")) ?? 0,
                int.Parse(options.GetValueOrDefault("LanguageCodePage", "0"), System.Globalization.CultureInfo.InvariantCulture),
                SetupDirectives.IsYes(options.GetValueOrDefault("RightToLeft", "no")),
                fonts),
            Messages = messages,
            CustomMessages = customMessages,
        };
    }

    private static bool IsObsolete(string option) =>
        option.StartsWith("Title", StringComparison.OrdinalIgnoreCase) || option.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first file's texts with the second's over them.</summary>
    private static Dictionary<string, string> Texts(IReadOnlyDictionary<string, MessageLine> first,
        IReadOnlyDictionary<string, MessageLine> second)
    {
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, line) in first) texts[name] = line.Text;
        foreach (var (name, line) in second) texts[name] = line.Text;
        return texts;
    }
}
