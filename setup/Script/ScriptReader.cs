namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// Reads an Inno Setup script into a <see cref="ScriptModel"/> (TDD 4).  Anything in the script that isn't supported
/// is an error with its file and line; nothing is passed over.  Every error in the script is given, not only the
/// first, and a script with an error gives no model.
/// </summary>
public static class ScriptReader
{
    /// <param name="path">The script.</param>
    /// <param name="defines">Names defined before the script is read: <c>/DName=value</c> on the compiler's command
    /// line (TDD 4.1).</param>
    /// <param name="readFile">A file's bytes from its full path, or null when there is no such file.  Left out, files
    /// are read from disk.</param>
    public static ScriptResult Read(string path, IReadOnlyDictionary<string, string>? defines = null,
        Func<string, byte[]?>? readFile = null)
    {
        var errors = new List<ScriptError>();
        var file = Path.GetFullPath(path);
        readFile ??= static name => File.Exists(name) ? File.ReadAllBytes(name) : null;

        var bytes = readFile(file);
        if (bytes is null)
        {
            errors.Add(ScriptErrors.ScriptNotFound(file));
            return new ScriptResult(null, errors);
        }

        var builder = new Builder(file, errors);
        new Preprocessor(readFile, defines, errors, builder.Add).Run(file, bytes);
        var script = builder.Finish();
        return new ScriptResult(errors.Count == 0 ? script : null, errors);
    }

    /// <summary>The name in a section's heading, <c>[Name]</c>, or null when the line isn't one.</summary>
    internal static string? SectionName(string trimmed)
    {
        if (trimmed.Length < 3 || trimmed[0] != '[' || trimmed[^1] != ']') return null;
        var name = trimmed[1..^1];
        return name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? name : null;
    }

    private enum Section
    {
        /// <summary>Before the first heading.</summary>
        None,

        /// <summary>A section that isn't supported.  Its heading gave the error; its lines give no more.</summary>
        Unknown,
        Setup,
        Languages,
        CustomMessages,
        Tasks,
        Files,
        Icons,
        Registry,
        Run,
        InstallDelete,
        UninstallDelete,
        Code,
    }

    private static readonly Dictionary<string, Section> Sections = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Setup"] = Section.Setup,
        ["Languages"] = Section.Languages,
        ["CustomMessages"] = Section.CustomMessages,
        ["Tasks"] = Section.Tasks,
        ["Files"] = Section.Files,
        ["Icons"] = Section.Icons,
        ["Registry"] = Section.Registry,
        ["Run"] = Section.Run,
        ["InstallDelete"] = Section.InstallDelete,
        ["UninstallDelete"] = Section.UninstallDelete,
        ["Code"] = Section.Code,
    };

    private static readonly (string Word, FileFlags Value)[] FileFlagWords =
    [
        ("ignoreversion", FileFlags.IgnoreVersion),
        ("recursesubdirs", FileFlags.RecurseSubdirs),
        ("createallsubdirs", FileFlags.CreateAllSubdirs),
    ];

    private static readonly (string Word, RegistryFlags Value)[] RegistryFlagWords =
    [
        ("uninsdeletekey", RegistryFlags.UninsDeleteKey),
        ("uninsdeletekeyifempty", RegistryFlags.UninsDeleteKeyIfEmpty),
        ("uninsdeletevalue", RegistryFlags.UninsDeleteValue),
    ];

    private static readonly (string Word, RunFlags Value)[] RunFlagWords =
    [
        ("nowait", RunFlags.NoWait),
        ("postinstall", RunFlags.PostInstall),
        ("skipifsilent", RunFlags.SkipIfSilent),
    ];

    private static readonly (string Word, bool Value)[] TaskFlagWords = [("unchecked", true)];

    private static readonly (string Word, RegistryRoot Value)[] RegistryRoots =
    [
        ("HKCU", RegistryRoot.Hkcu),
        ("HKLM", RegistryRoot.Hklm),
    ];

    private static readonly (string Word, RegistryValueType Value)[] RegistryValueTypes =
    [
        ("none", RegistryValueType.None),
        ("string", RegistryValueType.String),
    ];

    private static readonly (string Word, DeleteType Value)[] DeleteTypes =
    [
        ("files", DeleteType.Files),
        ("filesandordirs", DeleteType.FilesAndOrDirs),
        ("dirifempty", DeleteType.DirIfEmpty),
    ];

    /// <summary>Takes the preprocessor's lines one at a time and makes the model from them.</summary>
    private sealed class Builder(string file, List<ScriptError> errors)
    {
        private readonly Dictionary<string, SetupDirective> setup = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<LanguageEntry> languages = [];
        private readonly List<CustomMessageEntry> customMessages = [];
        private readonly List<TaskEntry> tasks = [];
        private readonly List<FileEntry> files = [];
        private readonly List<IconEntry> icons = [];
        private readonly List<RegistryEntry> registry = [];
        private readonly List<RunEntry> run = [];
        private readonly List<DeleteEntry> installDelete = [];
        private readonly List<DeleteEntry> uninstallDelete = [];
        private readonly List<SourceLine> code = [];
        private readonly List<CustomMessageUse> customMessageUses = [];

        private Section section = Section.None;
        private string sectionName = "";
        private bool textBeforeSection;

        public void Add(SourceLine line)
        {
            var at = line.Origin;
            var trimmed = line.Text.Trim();

            var heading = SectionName(trimmed);
            if (heading is not null)
            {
                sectionName = heading;
                if (!Sections.TryGetValue(heading, out section))
                {
                    section = Section.Unknown;
                    errors.Add(ScriptErrors.UnknownSection(at, heading));
                }

                return;
            }

            // [Code] is kept whole, blank lines and all, so the interpreter's line numbers are the file's.
            if (section == Section.Code)
            {
                code.Add(line);
                return;
            }

            if (trimmed.Length == 0 || trimmed[0] == ';') return;

            switch (section)
            {
                case Section.None:
                    if (!textBeforeSection) errors.Add(ScriptErrors.TextBeforeSection(at));
                    textBeforeSection = true;
                    break;

                case Section.Unknown:
                    break;

                case Section.Setup:
                    Directive(trimmed, at);
                    break;

                case Section.CustomMessages:
                    CustomMessage(trimmed, at);
                    break;

                default:
                    var parameters = ParameterLine.Parse(trimmed, at, errors);
                    if (parameters is not null) AddEntry(new Entry(sectionName, parameters, at, errors, customMessageUses), at);
                    break;
            }
        }

        private void Directive(string trimmed, Origin at)
        {
            var equals = trimmed.IndexOf('=');
            var name = equals < 0 ? "" : trimmed[..equals].Trim();
            if (!Preprocessor.IsName(name))
            {
                errors.Add(ScriptErrors.DirectiveSyntax(at));
                return;
            }

            var value = trimmed[(equals + 1)..].Trim();
            if (setup.TryGetValue(name, out var first))
            {
                errors.Add(ScriptErrors.DuplicateDirective(at, name, first.Origin.Line));
                return;
            }

            var before = errors.Count;
            SetupDirectives.Check(name, value, at, errors, customMessageUses);
            if (errors.Count == before) setup[name] = new SetupDirective(at, name, value);
        }

        /// <summary><c>Name=text</c>, or <c>language.Name=text</c> for one language.  The text is kept as written.</summary>
        private void CustomMessage(string trimmed, Origin at)
        {
            var equals = trimmed.IndexOf('=');
            var left = equals < 0 ? "" : trimmed[..equals].Trim();
            var dot = left.IndexOf('.');
            var language = dot < 0 ? null : left[..dot];
            var name = dot < 0 ? left : left[(dot + 1)..];

            if (!Preprocessor.IsName(name) || (language is not null && !Preprocessor.IsName(language)))
            {
                errors.Add(ScriptErrors.CustomMessageSyntax(at));
                return;
            }

            customMessages.Add(new CustomMessageEntry(at, language, name, trimmed[(equals + 1)..]));
        }

        private void AddEntry(Entry entry, Origin at)
        {
            switch (section)
            {
                case Section.Languages:
                {
                    var name = entry.Text("Name", required: true);
                    var messagesFile = entry.Text("MessagesFile", required: true);
                    if (entry.Finish()) languages.Add(new LanguageEntry(at, name!, messagesFile!));
                    break;
                }

                case Section.Tasks:
                {
                    var name = entry.Text("Name", required: true);
                    var description = entry.Text("Description", required: true, constants: true);
                    var groupDescription = entry.Text("GroupDescription", constants: true);
                    var flags = entry.Flags(TaskFlagWords);
                    if (entry.Finish()) tasks.Add(new TaskEntry(at, name!, description!, groupDescription, flags.Count > 0));
                    break;
                }

                case Section.Files:
                {
                    var source = entry.Text("Source", required: true);
                    var destDir = entry.Text("DestDir", required: true, constants: true);
                    var flags = entry.Flags(FileFlagWords).Aggregate(FileFlags.None, (all, flag) => all | flag);
                    if (entry.Finish()) files.Add(new FileEntry(at, source!, destDir!, flags));
                    break;
                }

                case Section.Icons:
                {
                    var name = entry.Text("Name", required: true, constants: true);
                    var filename = entry.Text("Filename", required: true, constants: true);
                    var workingDir = entry.Text("WorkingDir", constants: true);
                    var iconFilename = entry.Text("IconFilename", constants: true);
                    var parameters = entry.Text("Parameters", constants: true);
                    var comment = entry.Text("Comment", constants: true);
                    var condition = entry.Condition("Tasks", check: false);
                    if (entry.Finish())
                        icons.Add(new IconEntry(at, name!, filename!, workingDir, iconFilename, parameters, comment, condition));
                    break;
                }

                case Section.Registry:
                {
                    var root = entry.Choice("Root", RegistryRoot.Hkcu, required: true, RegistryRoots);
                    var subkey = entry.Text("Subkey", required: true, constants: true);
                    var valueType = entry.Choice("ValueType", RegistryValueType.None, required: false, RegistryValueTypes);
                    var valueName = entry.Text("ValueName", constants: true);
                    var valueData = entry.Text("ValueData", constants: true);
                    var flags = entry.Flags(RegistryFlagWords).Aggregate(RegistryFlags.None, (all, flag) => all | flag);
                    var condition = entry.Condition("Tasks", check: false);
                    if (entry.Finish())
                        registry.Add(new RegistryEntry(at, root, subkey!, valueType, valueName, valueData, flags, condition));
                    break;
                }

                case Section.Run:
                {
                    var filename = entry.Text("Filename", required: true, constants: true);
                    var description = entry.Text("Description", constants: true);
                    var flags = entry.Flags(RunFlagWords).Aggregate(RunFlags.None, (all, flag) => all | flag);
                    var condition = entry.Condition("Check", check: true);
                    if (entry.Finish()) run.Add(new RunEntry(at, filename!, description, flags, condition));
                    break;
                }

                case Section.InstallDelete:
                case Section.UninstallDelete:
                {
                    var type = entry.Choice("Type", DeleteType.Files, required: true, DeleteTypes);
                    var name = entry.Text("Name", required: true, constants: true);
                    if (entry.Finish())
                        (section == Section.InstallDelete ? installDelete : uninstallDelete).Add(new DeleteEntry(at, type, name!));
                    break;
                }
            }
        }

        /// <summary>The checks that need the whole script, then the model.</summary>
        public ScriptModel Finish()
        {
            // A task named in Tasks: must be one of [Tasks], which can come later in the script than the entry.
            var taskNames = new HashSet<string>(tasks.Select(task => task.Name), StringComparer.OrdinalIgnoreCase);
            var conditions = icons.Select(icon => (icon.Origin, icon.Tasks))
                .Concat(registry.Select(entry => (entry.Origin, entry.Tasks)));
            foreach (var (at, condition) in conditions)
            {
                if (condition is null) continue;
                foreach (var name in condition.Names().Where(name => !taskNames.Contains(name)))
                    errors.Add(ScriptErrors.UnknownTask(at, name));
            }

            // A text for one language must be for one of [Languages].
            var languageNames = new HashSet<string>(languages.Select(language => language.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var message in customMessages)
            {
                if (message.Language is not null && !languageNames.Contains(message.Language))
                    errors.Add(ScriptErrors.UnknownLanguage(message.Origin, message.Language));
            }

            return new ScriptModel
            {
                File = file,
                Setup = setup,
                Languages = languages,
                CustomMessages = customMessages,
                Tasks = tasks,
                Files = files,
                Icons = icons,
                Registry = registry,
                Run = run,
                InstallDelete = installDelete,
                UninstallDelete = uninstallDelete,
                Code = code,
                CustomMessageUses = customMessageUses,
            };
        }
    }

    /// <summary>
    /// One entry's parameters, read by name.  Each read notes the name, so <see cref="Finish"/> can give an error for
    /// a parameter the section doesn't have.
    /// </summary>
    private sealed class Entry(string section, List<Parameter> parameters, Origin at, List<ScriptError> errors,
        List<CustomMessageUse> customMessageUses)
    {
        private readonly HashSet<string> read = new(StringComparer.OrdinalIgnoreCase);
        private readonly int errorsBefore = errors.Count;

        /// <summary>A parameter's value, or null when the entry doesn't have it.</summary>
        /// <param name="constants">The value can hold constants, which are checked.</param>
        public string? Text(string name, bool required = false, bool constants = false)
        {
            read.Add(name);
            foreach (var parameter in parameters)
            {
                if (!parameter.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                if (constants) Constants.Check(parameter.Value, at, errors, customMessageUses);
                return parameter.Value;
            }

            if (required) errors.Add(ScriptErrors.MissingParameter(at, section, name));
            return null;
        }

        /// <summary>A parameter that takes one of a few words.</summary>
        public T Choice<T>(string name, T whenNotGiven, bool required, (string Word, T Value)[] choices)
        {
            var value = Text(name, required);
            if (value is null) return whenNotGiven;

            foreach (var (word, choice) in choices)
            {
                if (word.Equals(value, StringComparison.OrdinalIgnoreCase)) return choice;
            }

            errors.Add(ScriptErrors.UnknownValue(at, section, name, value, string.Join(", ", choices.Select(choice => choice.Word))));
            return whenNotGiven;
        }

        /// <summary>The entry's <c>Flags</c>: words with spaces between them.</summary>
        public List<T> Flags<T>((string Word, T Value)[] known)
        {
            var flags = new List<T>();
            var value = Text("Flags");
            if (value is null) return flags;

            foreach (var flag in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var found = false;
                foreach (var (word, flagValue) in known)
                {
                    if (!word.Equals(flag, StringComparison.OrdinalIgnoreCase)) continue;
                    flags.Add(flagValue);
                    found = true;
                }

                if (!found) errors.Add(ScriptErrors.UnknownFlag(at, section, flag));
            }

            return flags;
        }

        /// <summary>A <c>Tasks</c> or <c>Check</c> parameter.</summary>
        public Condition? Condition(string name, bool check)
        {
            var value = Text(name);
            return value is null ? null : Script.Condition.Parse(value, check, at, errors);
        }

        /// <summary>Gives an error for each parameter the section doesn't have.  True when the entry has no error.</summary>
        public bool Finish()
        {
            foreach (var parameter in parameters.Where(parameter => !read.Contains(parameter.Name)))
                errors.Add(ScriptErrors.UnknownParameter(at, section, parameter.Name));
            return errors.Count == errorsBefore;
        }
    }
}
