using MultifariousInstaller.Setup.Code;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Edit;

/// <summary>What a run of a script's characters is, for the editor's colouring (TDD 8.5).</summary>
public enum ColourKind
{
    /// <summary>A section's heading: <c>[Setup]</c>.</summary>
    Section,

    /// <summary>A directive's name before its <c>=</c>, or a parameter's before its <c>:</c>.</summary>
    Name,

    /// <summary>A constant with its braces: <c>{app}</c>, <c>{cm:Name}</c>.</summary>
    Constant,

    /// <summary>A comment, in a section or in <c>[Code]</c>.</summary>
    Comment,

    /// <summary>A preprocessor line, and a <c>{#Name}</c> in any other.</summary>
    Preprocessor,

    /// <summary>One of Pascal's own words in <c>[Code]</c>.</summary>
    Keyword,

    /// <summary>A string in <c>[Code]</c>, with its quotes, and a character code such as <c>#13</c>.</summary>
    Text,

    /// <summary>A number in <c>[Code]</c>.</summary>
    Number,
}

/// <summary>A run of one line's characters with one colour.</summary>
/// <param name="Start">The first character, counted from the start of the line.</param>
public readonly record struct ColourSpan(int Start, int Length, ColourKind Kind)
{
    public int End => Start + Length;
}

/// <summary>
/// The runs to colour in each line of a script (TDD 8.5), by the rules the reader reads it with: what is a heading, a
/// comment and a preprocessor line, where a name ends, where a constant closes, and Pascal's words, strings, numbers
/// and comments in <c>[Code]</c>.  It colours what a line is, not whether it is supported: a directive the compiler
/// refuses is coloured as a directive.  Every character not in a run is plain text.
/// </summary>
public static class ScriptColours
{
    /// <summary>How the lines of a section are written.</summary>
    private enum Form
    {
        /// <summary>Before the first heading.</summary>
        None,

        /// <summary><c>Name=value</c>, the value with constants: <c>[Setup]</c>.</summary>
        Directives,

        /// <summary><c>Name=text</c>, the text as it is: <c>[CustomMessages]</c>.</summary>
        Messages,

        /// <summary><c>Name: value; Name: value</c>: <c>[Files]</c> and the like.</summary>
        Parameters,

        Code,
    }

    /// <summary>Each line's runs, in order, none over another.  The lines are given without their line endings.</summary>
    public static IReadOnlyList<ColourSpan>[] Of(IReadOnlyList<string> lines)
    {
        var result = new IReadOnlyList<ColourSpan>[lines.Count];
        var form = Form.None;

        // A comment in [Code] that is open at the end of a line: its closing mark.
        string? closing = null;

        for (var i = 0; i < lines.Count; i++) result[i] = Line(lines[i], ref form, ref closing);
        return result;
    }

    private static IReadOnlyList<ColourSpan> Line(string line, ref Form form, ref string? closing)
    {
        var start = 0;
        while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
        var end = line.Length;
        while (end > start && char.IsWhiteSpace(line[end - 1])) end--;
        if (start == end) return [];

        // The preprocessor takes a line that starts with # before anything else sees it, in [Code] too.
        if (line[start] == '#') return [new ColourSpan(start, end - start, ColourKind.Preprocessor)];

        var heading = ScriptReader.SectionName(line[start..end]);
        if (heading is not null)
        {
            form = FormOf(heading);
            closing = null;
            return [new ColourSpan(start, end - start, ColourKind.Section)];
        }

        // In [Code] a line starting with a semicolon is Pascal.  Elsewhere it is a comment, passed on as it is.
        if (form != Form.Code && line[start] == ';') return [new ColourSpan(start, end - start, ColourKind.Comment)];

        // Each {#Name} is replaced before the line is read, so the rest is read as if a word stood there.
        var replaced = Replaced(line, end);
        var read = replaced.Count == 0 ? line : Masked(line, replaced);

        var found = new List<ColourSpan>();
        switch (form)
        {
            case Form.Code:
                Code(read, start, found, ref closing);
                break;

            case Form.Directives or Form.Messages:
                Directive(read, start, end, form == Form.Directives, found);
                break;

            case Form.Parameters:
                Parameters(read, start, end, found);
                break;

            default:
                // Before any heading: a file another script includes, whose section is the other's.  The line's own
                // form is the guide: a colon before any equals sign is an entry's.
                var colon = read.IndexOf(':', start, end - start);
                var equals = read.IndexOf('=', start, end - start);
                if (colon >= 0 && (equals < 0 || colon < equals)) Parameters(read, start, end, found);
                else Directive(read, start, end, true, found);
                break;
        }

        return replaced.Count == 0 ? found : Merged(found, replaced);
    }

    private static Form FormOf(string section) => section.ToLowerInvariant() switch
    {
        "code" => Form.Code,
        "setup" => Form.Directives,
        "custommessages" or "messages" or "langoptions" => Form.Messages,
        _ => Form.Parameters,
    };

    /// <summary>Where each <c>{#Name}</c> in the line is, by the preprocessor's rule: from <c>{#</c> to the next
    /// brace, or to the end of the line when there is none.</summary>
    private static List<(int Start, int End)> Replaced(string line, int end)
    {
        var replaced = new List<(int, int)>();
        var open = line.IndexOf("{#", StringComparison.Ordinal);
        while (open >= 0)
        {
            var close = line.IndexOf('}', open);
            if (close < 0)
            {
                replaced.Add((open, end));
                break;
            }

            replaced.Add((open, close + 1));
            open = line.IndexOf("{#", close + 1, StringComparison.Ordinal);
        }

        return replaced;
    }

    private static string Masked(string line, List<(int Start, int End)> replaced)
    {
        var characters = line.ToCharArray();
        foreach (var (from, to) in replaced)
        {
            for (var i = from; i < to; i++) characters[i] = 'x';
        }

        return new string(characters);
    }

    /// <summary>The runs found with the <c>{#Name}</c>s cut out of them and put in as runs of their own.</summary>
    private static List<ColourSpan> Merged(List<ColourSpan> found, List<(int Start, int End)> replaced)
    {
        var merged = new List<ColourSpan>();
        foreach (var span in found)
        {
            var position = span.Start;
            foreach (var (from, to) in replaced)
            {
                if (to <= position || from >= span.End) continue;
                if (from > position) merged.Add(new ColourSpan(position, from - position, span.Kind));
                position = Math.Max(position, to);
            }

            if (position < span.End) merged.Add(new ColourSpan(position, span.End - position, span.Kind));
        }

        foreach (var (from, to) in replaced) merged.Add(new ColourSpan(from, to - from, ColourKind.Preprocessor));
        merged.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return merged;
    }

    /// <summary>A name from <paramref name="from"/> up to the mark that ends it, without the spaces round it.</summary>
    private static void Name(string line, int from, int mark, List<ColourSpan> found)
    {
        while (from < mark && char.IsWhiteSpace(line[from])) from++;
        var to = mark;
        while (to > from && char.IsWhiteSpace(line[to - 1])) to--;
        if (to > from) found.Add(new ColourSpan(from, to - from, ColourKind.Name));
    }

    /// <summary>A line written <c>Name=value</c>: the name, and the constants in the value where it has them.</summary>
    private static void Directive(string line, int start, int end, bool constants, List<ColourSpan> found)
    {
        var equals = line.IndexOf('=', start, end - start);
        if (equals > start) Name(line, start, equals, found);
        if (constants) Constants(line, equals < 0 ? start : equals + 1, end, found);
    }

    /// <summary>An entry's line, as <c>ParameterLine</c> reads it: each name up to its colon, and the constants in
    /// each value.  A value in double quotes runs to its closing quote, past any semicolon.</summary>
    private static void Parameters(string line, int start, int end, List<ColourSpan> found)
    {
        var i = start;
        while (true)
        {
            while (i < end && (char.IsWhiteSpace(line[i]) || line[i] == ';')) i++;
            if (i >= end) return;

            var nameStart = i;
            while (i < end && line[i] != ':' && line[i] != ';') i++;
            if (i >= end || line[i] != ':')
            {
                // Not a parameter.  The compiler gives the error; the constants in it are still constants.
                Constants(line, nameStart, end, found);
                return;
            }

            Name(line, nameStart, i, found);
            i++;
            while (i < end && char.IsWhiteSpace(line[i])) i++;

            var valueStart = i;
            var quoted = i < end && line[i] == '"';
            if (quoted)
            {
                i++;
                while (i < end)
                {
                    if (line[i] != '"') i++;
                    else if (i + 1 < end && line[i + 1] == '"') i += 2;
                    else break;
                }

                if (i < end) i++;
                Constants(line, valueStart, i, found);
            }

            while (i < end && line[i] != ';') i++;
            if (!quoted) Constants(line, valueStart, i, found);
        }
    }

    /// <summary>The constants between two places, each with the constants inside it as one run.  <c>{{</c> is a
    /// brace, and a brace that never closes is not a constant.</summary>
    private static void Constants(string line, int from, int to, List<ColourSpan> found)
    {
        if (from >= to || line.IndexOf('{', from, to - from) < 0) return;

        var text = to == line.Length ? line : line[..to];
        var i = from;
        while (i < to)
        {
            if (text[i] != '{')
            {
                i++;
            }
            else if (i + 1 < to && text[i + 1] == '{')
            {
                i += 2;
            }
            else
            {
                var close = Script.Constants.Closing(text, i);
                if (close < 0) return;

                found.Add(new ColourSpan(i, close - i + 1, ColourKind.Constant));
                i = close + 1;
            }
        }
    }

    /// <summary>A line of <c>[Code]</c>, cut as <c>CodeLexer</c> cuts it.</summary>
    private static void Code(string line, int start, List<ColourSpan> found, ref string? closing)
    {
        var i = start;
        var length = line.Length;
        while (i < length)
        {
            if (closing is not null)
            {
                var close = line.IndexOf(closing, i, StringComparison.Ordinal);
                if (close < 0)
                {
                    found.Add(new ColourSpan(i, length - i, ColourKind.Comment));
                    return;
                }

                found.Add(new ColourSpan(i, close + closing.Length - i, ColourKind.Comment));
                i = close + closing.Length;
                closing = null;
                continue;
            }

            var c = line[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < length && line[i + 1] == '/')
            {
                found.Add(new ColourSpan(i, length - i, ColourKind.Comment));
                return;
            }
            else if (c == '{' || (c == '(' && i + 1 < length && line[i + 1] == '*'))
            {
                // { } and (* *) can run over lines: the mark stays to be looked for on the next one.
                closing = c == '{' ? "}" : "*)";
                var close = line.IndexOf(closing, i + closing.Length, StringComparison.Ordinal);
                if (close < 0)
                {
                    found.Add(new ColourSpan(i, length - i, ColourKind.Comment));
                    return;
                }

                found.Add(new ColourSpan(i, close + closing.Length - i, ColourKind.Comment));
                i = close + closing.Length;
                closing = null;
            }
            else if (c == '\'' || c == '#')
            {
                var from = i;
                i = Text(line, i);
                found.Add(new ColourSpan(from, i - from, ColourKind.Text));
            }
            else if (char.IsAsciiDigit(c) || c == '$')
            {
                var from = i;
                i = Number(line, i);
                found.Add(new ColourSpan(from, i - from, ColourKind.Number));
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var from = i;
                while (i < length && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                if (CodeParser.Reserved.Contains(line[from..i])) found.Add(new ColourSpan(from, i - from, ColourKind.Keyword));
            }
            else
            {
                i++;
            }
        }
    }

    /// <summary>Where a string ends: quoted pieces, where <c>''</c> is a quote, and character codes, with nothing
    /// between them.  A string stays on its line.</summary>
    private static int Text(string line, int i)
    {
        while (i < line.Length && (line[i] == '\'' || line[i] == '#'))
        {
            if (line[i] == '#')
            {
                i++;
                var hex = i < line.Length && line[i] == '$';
                if (hex) i++;
                while (i < line.Length && (hex ? char.IsAsciiHexDigit(line[i]) : char.IsAsciiDigit(line[i]))) i++;
                continue;
            }

            i++;
            while (i < line.Length)
            {
                if (line[i] != '\'')
                {
                    i++;
                }
                else if (i + 1 < line.Length && line[i + 1] == '\'')
                {
                    i += 2;
                }
                else
                {
                    i++;
                    break;
                }
            }
        }

        return i;
    }

    /// <summary>Where a number ends: decimal, or hexadecimal after <c>$</c>.  One with a fraction is coloured whole,
    /// though the compiler refuses it.</summary>
    private static int Number(string line, int i)
    {
        var hex = line[i] == '$';
        if (hex) i++;
        while (i < line.Length && (hex ? char.IsAsciiHexDigit(line[i]) : char.IsAsciiDigit(line[i]))) i++;

        if (!hex && i < line.Length && (line[i] is 'e' or 'E' || (line[i] == '.' && i + 1 < line.Length && char.IsAsciiDigit(line[i + 1]))))
        {
            while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '.')) i++;
        }

        return i;
    }
}
