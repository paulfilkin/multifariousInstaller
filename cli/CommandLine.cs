namespace MultifariousInstaller.Cli;

/// <summary>How much the compiler prints.</summary>
internal enum Printing
{
    /// <summary>The script, progress, the installer, and errors.</summary>
    Everything,

    /// <summary><c>/Qp</c>: progress and errors.</summary>
    Progress,

    /// <summary><c>/Q</c>: errors only.</summary>
    Errors,
}

/// <summary>
/// What a command line asks of the compiler (TDD 7.3).  The switches are the ones Inno Setup's help gives for its
/// command-line compiler: a short form after <c>/</c> or <c>-</c>, in any case, with its value straight after it, and
/// a long form after <c>--</c>, in lower case, with its value after <c>=</c>.  A switch of Inno Setup's that isn't
/// supported is refused by name, never passed over.  The two for a signed uninstaller are this compiler's own, and have
/// a long form only.
/// </summary>
/// <param name="Script">The script as it was written, or null when only <c>/?</c> was given.</param>
/// <param name="Defines">Names defined before the script is read.  A name given twice has its later value, and a name
/// without a value an empty one, as Inno Setup 6.5.4's compiler has them.</param>
/// <param name="OutputFolder">The folder for the installer, in place of the script's <c>OutputDir</c>.</param>
/// <param name="OutputName">The installer's name without <c>.exe</c>, in place of the script's
/// <c>OutputBaseFilename</c>.</param>
/// <param name="Help"><c>/?</c>: the switches are printed and nothing is compiled.</param>
internal sealed record CommandLine(string? Script, IReadOnlyDictionary<string, string> Defines, string? OutputFolder,
    string? OutputName, Printing Printing, bool Help)
{
    /// <summary>A file to write the script's uninstaller to, to be signed.  No installer is made.</summary>
    public string? WriteUninstaller { get; init; }

    /// <summary>The script's uninstaller once it is signed, to make the installer with.</summary>
    public string? SignedUninstaller { get; init; }

    /// <summary>Reads a command line: what it asks for, or what is wrong with it.  One of the two is null.</summary>
    public static (CommandLine? Line, string? Wrong) Read(IReadOnlyList<string> arguments)
    {
        var reader = new Reader();
        foreach (var argument in arguments)
        {
            if (reader.Take(argument) is { } wrong) return (null, wrong);
        }

        if (reader.Script is null && !reader.Help) return (null, CliTexts.NoScript);
        if (reader.WriteUninstaller is not null && reader.SignedUninstaller is not null) return (null, CliTexts.BothUninstallers);
        return (new CommandLine(reader.Script, reader.Defines, reader.OutputFolder, reader.OutputName, reader.Printing, reader.Help)
        {
            WriteUninstaller = reader.WriteUninstaller,
            SignedUninstaller = reader.SignedUninstaller,
        }, null);
    }

    private sealed class Reader
    {
        public string? Script;
        public readonly Dictionary<string, string> Defines = new(StringComparer.OrdinalIgnoreCase);
        public string? OutputFolder;
        public string? OutputName;
        public string? WriteUninstaller;
        public string? SignedUninstaller;
        public Printing Printing;
        public bool Help;

        /// <summary>Takes one argument, and gives what is wrong with it or null.</summary>
        public string? Take(string argument)
        {
            // Inno Setup's compiler reads a script from standard input when it is named "-".
            if (argument == "-") return CliTexts.Refused(argument, CliTexts.StandardInput);
            if (argument.StartsWith("--", StringComparison.Ordinal)) return Long(argument);
            if (argument.Length > 0 && argument[0] is '/' or '-') return Short(argument);

            if (Script is not null) return CliTexts.TwoScripts(Script, argument);
            if (string.IsNullOrWhiteSpace(argument)) return CliTexts.NoScript;
            Script = argument;
            return null;
        }

        /// <summary>A switch after <c>/</c> or <c>-</c>: in any case, with its value straight after it.</summary>
        private string? Short(string argument)
        {
            var body = argument[1..];
            switch (body.ToLowerInvariant())
            {
                case "q": Printing = Printing.Errors; return null;
                case "qp": Printing = Printing.Progress; return null;
                case "?": Help = true; return null;
                case "ni": return CliTexts.Refused(argument, CliTexts.NoSignTools);
                case "nc": return CliTexts.Refused(argument, CliTexts.NoCompression);
                case "ns": return CliTexts.Refused(argument, CliTexts.NoSigning);
                case "nsc": return CliTexts.Refused(argument, CliTexts.NoSignCheck);
                case "mj": return CliTexts.Refused(argument, CliTexts.JsonMessages);
                case "e": return CliTexts.Refused(argument, CliTexts.PreprocessOnly);
            }

            if (body.Length == 0) return CliTexts.UnknownSwitch(argument);
            var value = body[1..];
            switch (char.ToLowerInvariant(body[0]))
            {
                case 'd': return Define(argument, value);
                case 'o' when value is "+" or "-": return CliTexts.Refused(argument, CliTexts.OutputOnOrOff);
                case 'o': return Folder(argument, value);
                case 'f': return Name(argument, value);
                case 's': return CliTexts.Refused(argument, CliTexts.SignTool);
                case '$': return CliTexts.Refused(argument, CliTexts.PreprocessorOption);
                case 'p': return CliTexts.Refused(argument, CliTexts.ParserOption);
                case 'i': return CliTexts.Refused(argument, CliTexts.IncludeFolders);
                case 'j': return CliTexts.Refused(argument, CliTexts.IncludeFile);
                case '{' or '}': return CliTexts.Refused(argument, CliTexts.InlineMarks);
                case 'v': return CliTexts.Refused(argument, CliTexts.VerboseLevel);
                default: return CliTexts.UnknownSwitch(argument);
            }
        }

        /// <summary>A switch after <c>--</c>: in lower case, with its value after <c>=</c>.</summary>
        private string? Long(string argument)
        {
            var equals = argument.IndexOf('=');
            var name = equals < 0 ? argument : argument[..equals];
            var value = equals < 0 ? null : argument[(equals + 1)..];

            switch (name)
            {
                case "--define": return Define(argument, value ?? "");
                case "--output-dir": return Folder(argument, value ?? "");
                case "--output-filename": return Name(argument, value ?? "");
                case "--write-uninstaller": return File(argument, value, ref WriteUninstaller);
                case "--signed-uninstaller": return File(argument, value, ref SignedUninstaller);
                case "--quiet" when value is null: Printing = Printing.Errors; return null;
                case "--quiet-progress" when value is null: Printing = Printing.Progress; return null;
                case "--help" when value is null: Help = true; return null;
                case "--output": return CliTexts.Refused(argument, CliTexts.OutputOnOrOff);
                case "--signtool": return CliTexts.Refused(argument, CliTexts.SignTool);
                case "--no-ide-signtools": return CliTexts.Refused(argument, CliTexts.NoSignTools);
                case "--no-compression": return CliTexts.Refused(argument, CliTexts.NoCompression);
                case "--no-signing": return CliTexts.Refused(argument, CliTexts.NoSigning);
                case "--no-signcheck": return CliTexts.Refused(argument, CliTexts.NoSignCheck);
                case "--messages-jsonl": return CliTexts.Refused(argument, CliTexts.JsonMessages);
                case "--preprocess": return CliTexts.Refused(argument, CliTexts.PreprocessOnly);
                case "--version": return CliTexts.Refused(argument, CliTexts.VersionAlone);
                case "--include-dirs": return CliTexts.Refused(argument, CliTexts.IncludeFolders);
                case "--include": return CliTexts.Refused(argument, CliTexts.IncludeFile);
                case "--inline-start" or "--inline-end": return CliTexts.Refused(argument, CliTexts.InlineMarks);
                case "--verbose": return CliTexts.Refused(argument, CliTexts.VerboseLevel);
                default: return CliTexts.UnknownSwitch(argument);
            }
        }

        /// <summary><c>name</c> or <c>name=value</c>.  The value is everything after the first equals sign.</summary>
        private string? Define(string argument, string text)
        {
            var equals = text.IndexOf('=');
            var name = (equals < 0 ? text : text[..equals]).Trim();
            if (name.Length == 0) return CliTexts.NeedsValue(argument, CliTexts.AName);

            Defines[name] = equals < 0 ? "" : text[(equals + 1)..];
            return null;
        }

        private string? Folder(string argument, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return CliTexts.NeedsValue(argument, CliTexts.AFolder);
            OutputFolder = value;
            return null;
        }

        private string? Name(string argument, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return CliTexts.NeedsValue(argument, CliTexts.AFileName);
            OutputName = value;
            return null;
        }

        private static string? File(string argument, string? value, ref string? file)
        {
            if (string.IsNullOrWhiteSpace(value)) return CliTexts.NeedsValue(argument, CliTexts.AFile);
            file = value;
            return null;
        }
    }
}
