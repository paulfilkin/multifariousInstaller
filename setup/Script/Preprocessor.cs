using System.Text;

namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// The preprocessor (TDD 4.1): <c>#define Name "value"</c> and <c>#define Name</c>, <c>#ifndef</c> and
/// <c>#endif</c>, <c>#include "file"</c>, and <c>{#Name}</c> anywhere in a line.  It passes on the lines that are left,
/// each with the file and line it was written on.  Any other line starting with <c>#</c> is an error.
/// </summary>
internal sealed class Preprocessor
{
    private readonly Func<string, byte[]?> readFile;
    private readonly List<ScriptError> errors;
    private readonly Action<SourceLine> emit;

    // Names are not case-sensitive, as in Inno Setup's preprocessor.
    private readonly Dictionary<string, string> defines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The files being read: the script, then each file included on the way to the current one.</summary>
    private readonly List<string> chain = [];

    /// <summary>In <c>[Code]</c> a line starting with a semicolon is Pascal, not a comment.</summary>
    private bool inCode;

    /// <param name="readFile">A file's bytes, or null when there is no such file.</param>
    /// <param name="defines">Names defined before the script is read: <c>/DName=value</c> on the command line.</param>
    /// <param name="emit">Called with each line that is left, in order.</param>
    public Preprocessor(Func<string, byte[]?> readFile, IReadOnlyDictionary<string, string>? defines,
        List<ScriptError> errors, Action<SourceLine> emit)
    {
        this.readFile = readFile;
        this.errors = errors;
        this.emit = emit;
        if (defines is null) return;
        foreach (var (name, value) in defines) this.defines[name] = value;
    }

    public void Run(string file, byte[] bytes) => Process(file, bytes);

    private void Process(string file, byte[] bytes)
    {
        var text = ScriptText.Lines(bytes, file, errors);
        if (text is null) return;

        chain.Add(file);

        // The #ifndef blocks open in this file: the line each started on, and whether its lines are read.  A block
        // inside one that is skipped is skipped too.
        var blocks = new List<(int Line, bool Active)>();

        for (var i = 0; i < text.Length; i++)
        {
            var at = new Origin(file, i + 1);
            var line = text[i];
            var trimmed = line.Trim();
            var active = blocks.Count == 0 || blocks[^1].Active;

            if (trimmed.StartsWith('#'))
            {
                Directive(trimmed, at, active, blocks);
                continue;
            }

            if (!active) continue;

            var section = ScriptReader.SectionName(trimmed);
            if (section is not null) inCode = section.Equals("Code", StringComparison.OrdinalIgnoreCase);

            // A comment is passed on as it is: a name in it that isn't defined is no error.  A line with a name that
            // can't be replaced is not passed on, so that one mistake gives one error.
            var comment = !inCode && trimmed.StartsWith(';');
            var replaced = comment ? line : Substitute(line, at);
            if (replaced is not null) emit(new SourceLine(at, replaced));
        }

        foreach (var block in blocks) errors.Add(ScriptErrors.IfndefNotClosed(new Origin(file, block.Line)));

        chain.RemoveAt(chain.Count - 1);
    }

    private void Directive(string trimmed, Origin at, bool active, List<(int Line, bool Active)> blocks)
    {
        // The directive's name is the letters after the '#', and the rest of the line is what it takes.
        var start = 1;
        while (start < trimmed.Length && char.IsWhiteSpace(trimmed[start])) start++;
        var end = start;
        while (end < trimmed.Length && char.IsAsciiLetter(trimmed[end])) end++;
        var name = trimmed[start..end].ToLowerInvariant();
        var rest = trimmed[end..].Trim();

        switch (name)
        {
            case "ifndef":
                if (!IsName(rest)) errors.Add(ScriptErrors.IfndefSyntax(at));
                blocks.Add((at.Line, active && !defines.ContainsKey(rest)));
                return;

            case "endif":
                if (rest.Length > 0) errors.Add(ScriptErrors.EndifSyntax(at));
                if (blocks.Count == 0) errors.Add(ScriptErrors.EndifWithoutIfndef(at));
                else blocks.RemoveAt(blocks.Count - 1);
                return;

            // The other directives that open, close or split a block.  They are errors in a skipped block too, since
            // without them there is no telling where the block ends.
            case "if" or "ifdef" or "ifexist" or "ifnexist" or "else" or "elif":
                errors.Add(ScriptErrors.UnknownPreprocessorLine(at, trimmed));
                return;
        }

        if (!active) return;

        switch (name)
        {
            case "define":
                Define(rest, at);
                return;

            case "include":
                Include(rest, at);
                return;

            default:
                errors.Add(ScriptErrors.UnknownPreprocessorLine(at, trimmed));
                return;
        }
    }

    /// <summary><c>#define Name</c> or <c>#define Name "value"</c>.  A name defined again takes the new value.</summary>
    private void Define(string rest, Origin at)
    {
        var end = 0;
        while (end < rest.Length && IsNameCharacter(rest[end])) end++;
        var name = rest[..end];
        var value = rest[end..].Trim();

        if (!IsName(name) || (value.Length > 0 && Quoted(value) is null))
        {
            errors.Add(ScriptErrors.DefineSyntax(at));
            return;
        }

        defines[name] = value.Length == 0 ? "" : Quoted(value)!;
    }

    /// <summary>
    /// <c>#include "file"</c>.  The file is looked for in the folder of the file the line is in, then in the folders
    /// of the files that included that one, back to the script's own.  A name starting <c>.\</c> or <c>..\</c> is
    /// looked for in the first of those only.
    /// </summary>
    private void Include(string rest, Origin at)
    {
        var name = Quoted(rest);
        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(ScriptErrors.IncludeSyntax(at));
            return;
        }

        if (name.StartsWith("compiler:", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("userdocs:", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(ScriptErrors.IncludePrefix(at, name));
            return;
        }

        var candidates = new List<string>();
        if (Path.IsPathRooted(name))
        {
            candidates.Add(Path.GetFullPath(name));
        }
        else
        {
            var currentOnly = name.StartsWith(".\\") || name.StartsWith("..\\") || name.StartsWith("./") || name.StartsWith("../");
            for (var i = chain.Count - 1; i >= 0; i--)
            {
                var candidate = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(chain[i]) ?? "", name));
                if (!candidates.Contains(candidate, StringComparer.OrdinalIgnoreCase)) candidates.Add(candidate);
                if (currentOnly) break;
            }
        }

        foreach (var candidate in candidates)
        {
            var bytes = readFile(candidate);
            if (bytes is null) continue;

            if (chain.Contains(candidate, StringComparer.OrdinalIgnoreCase)) errors.Add(ScriptErrors.IncludeLoop(at, name));
            else Process(candidate, bytes);
            return;
        }

        errors.Add(ScriptErrors.IncludeNotFound(at, name));
    }

    /// <summary>The line with each <c>{#Name}</c> replaced by the name's value, or null with an error added when one
    /// can't be.</summary>
    private string? Substitute(string line, Origin at)
    {
        var open = line.IndexOf("{#", StringComparison.Ordinal);
        if (open < 0) return line;

        var result = new StringBuilder();
        var position = 0;
        var failed = false;
        while (open >= 0)
        {
            result.Append(line, position, open - position);

            var close = line.IndexOf('}', open);
            var name = close < 0 ? "" : line[(open + 2)..close].Trim();
            if (!IsName(name))
            {
                errors.Add(ScriptErrors.SubstitutionSyntax(at));
                return null;
            }

            if (defines.TryGetValue(name, out var value))
            {
                result.Append(value);
            }
            else
            {
                errors.Add(ScriptErrors.UndefinedName(at, name));
                failed = true;
            }

            position = close + 1;
            open = line.IndexOf("{#", position, StringComparison.Ordinal);
        }

        if (failed) return null;
        result.Append(line, position, line.Length - position);
        return result.ToString();
    }

    /// <summary>The text between double quotes, or null when the whole of <paramref name="text"/> isn't one quoted
    /// text.  A double quote inside it is not supported.</summary>
    private static string? Quoted(string text)
    {
        if (text.Length < 2 || text[0] != '"' || text[^1] != '"') return null;
        var inner = text[1..^1];
        return inner.Contains('"') ? null : inner;
    }

    internal static bool IsName(string text) =>
        text.Length > 0 && !char.IsAsciiDigit(text[0]) && text.All(IsNameCharacter);

    private static bool IsNameCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
}
