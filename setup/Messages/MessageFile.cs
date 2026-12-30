using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Messages;

/// <summary>A text in a message file, with the line it is on.</summary>
internal readonly record struct MessageLine(Origin Origin, string Text);

/// <summary>
/// An Inno Setup message file (<c>.isl</c>) as read (TDD 4.5): its <c>[LangOptions]</c>, <c>[Messages]</c> and
/// <c>[CustomMessages]</c>, each by name, whatever the case.  A message file is UTF-8, with or without a byte-order
/// mark, as a script is.  Anything in it that isn't supported is an error with its file and line.
/// </summary>
internal sealed class MessageFile
{
    public required string File { get; init; }

    public required IReadOnlyDictionary<string, MessageLine> Options { get; init; }

    public required IReadOnlyDictionary<string, MessageLine> Messages { get; init; }

    public required IReadOnlyDictionary<string, MessageLine> CustomMessages { get; init; }

    private enum Section
    {
        /// <summary>Before the first heading.</summary>
        None,

        /// <summary>A section that isn't supported.  Its heading gave the error; its lines give no more.</summary>
        Unknown,
        LangOptions,
        Messages,
        CustomMessages,
    }

    /// <summary>The <c>[LangOptions]</c> entries that are a number.</summary>
    private static readonly string[] NumberOptions =
        ["LanguageCodePage", "DialogFontSize", "DialogFontBaseScaleWidth", "DialogFontBaseScaleHeight", "WelcomeFontSize"];

    /// <summary>The <c>[LangOptions]</c> entries that are a text.</summary>
    private static readonly string[] TextOptions = ["LanguageName", "DialogFontName", "WelcomeFontName"];

    /// <summary>Entries Inno Setup stopped using in 6.4.  Its help lists them as obsolete, and older translations
    /// still have them, so they are read and nothing is done with them.</summary>
    private static readonly string[] ObsoleteOptions = ["TitleFontName", "TitleFontSize", "CopyrightFontName", "CopyrightFontSize"];

    /// <summary>The file, or null with its errors added.</summary>
    public static MessageFile? Read(string file, byte[] bytes, List<ScriptError> errors)
    {
        var before = errors.Count;
        var lines = ScriptText.Lines(bytes, file, errors);
        if (lines is null) return null;

        var options = new Dictionary<string, MessageLine>(StringComparer.OrdinalIgnoreCase);
        var messages = new Dictionary<string, MessageLine>(StringComparer.OrdinalIgnoreCase);
        var customMessages = new Dictionary<string, MessageLine>(StringComparer.OrdinalIgnoreCase);

        var section = Section.None;
        var sectionName = "";
        var textBeforeSection = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var at = new Origin(file, i + 1);
            var trimmed = lines[i].Trim();
            if (trimmed.Length == 0 || trimmed[0] == ';') continue;

            var heading = ScriptReader.SectionName(trimmed);
            if (heading is not null)
            {
                sectionName = heading;
                section = heading.ToUpperInvariant() switch
                {
                    "LANGOPTIONS" => Section.LangOptions,
                    "MESSAGES" => Section.Messages,
                    "CUSTOMMESSAGES" => Section.CustomMessages,
                    _ => Section.Unknown,
                };
                if (section == Section.Unknown) errors.Add(ScriptErrors.MessageFileSection(at, heading));
                continue;
            }

            if (section == Section.None)
            {
                if (!textBeforeSection) errors.Add(ScriptErrors.MessageBeforeSection(at));
                textBeforeSection = true;
                continue;
            }

            if (section == Section.Unknown) continue;

            // Name=text.  The text is kept as written, spaces after the equals sign included.
            var equals = trimmed.IndexOf('=');
            var name = equals < 0 ? "" : trimmed[..equals].Trim();
            if (!Preprocessor.IsName(name))
            {
                errors.Add(ScriptErrors.MessageLineSyntax(at));
                continue;
            }

            var text = trimmed[(equals + 1)..];
            var table = section switch
            {
                Section.LangOptions => options,
                Section.Messages => messages,
                _ => customMessages,
            };

            if (table.TryGetValue(name, out var first))
            {
                errors.Add(ScriptErrors.DuplicateMessage(at, sectionName, name, first.Origin.Line));
                continue;
            }

            if (section == Section.LangOptions)
            {
                text = text.Trim();
                if (!CheckOption(name, text, at, errors)) continue;
            }

            table[name] = new MessageLine(at, text);
        }

        if (errors.Count > before) return null;
        return new MessageFile { File = file, Options = options, Messages = messages, CustomMessages = customMessages };
    }

    /// <summary>True when the <c>[LangOptions]</c> entry is supported and its value can be read.</summary>
    private static bool CheckOption(string name, string value, Origin at, List<ScriptError> errors)
    {
        if (Has(ObsoleteOptions, name) || Has(TextOptions, name)) return true;

        if (name.Equals("LanguageID", StringComparison.OrdinalIgnoreCase))
        {
            if (LanguageOptions.ParseId(value) is not null) return true;
            errors.Add(ScriptErrors.LanguageOptionValue(at, name, value, "a language identifier in hexadecimal after a '$', such as $0409"));
            return false;
        }

        if (name.Equals("RightToLeft", StringComparison.OrdinalIgnoreCase))
        {
            if (SetupDirectives.IsYesOrNo(value)) return true;
            errors.Add(ScriptErrors.LanguageOptionValue(at, name, value, "yes or no"));
            return false;
        }

        if (Has(NumberOptions, name))
        {
            if (value.Length > 0 && value.Length <= 6 && value.All(char.IsAsciiDigit)) return true;
            errors.Add(ScriptErrors.LanguageOptionValue(at, name, value, "a number"));
            return false;
        }

        errors.Add(ScriptErrors.UnknownLanguageOption(at, name));
        return false;
    }

    private static bool Has(string[] names, string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);
}
