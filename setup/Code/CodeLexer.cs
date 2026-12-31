using System.Globalization;
using System.Text;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>What a piece of <c>[Code]</c> is.</summary>
internal enum TokenKind
{
    /// <summary>A name or a keyword.  Pascal's names are not case-sensitive.</summary>
    Name,

    /// <summary>A whole number, written in decimal or, after <c>$</c>, in hexadecimal.</summary>
    Number,

    /// <summary>A string: quoted text, character codes (<c>#13#10</c>), or both run together.</summary>
    Text,

    Symbol,

    /// <summary>After the last line.</summary>
    End,
}

/// <summary>One piece of <c>[Code]</c>, with the line it is on.</summary>
/// <param name="Text">A name as written, a symbol, or a string's value.</param>
internal readonly record struct Token(TokenKind Kind, string Text, long Number, Origin At)
{
    public bool Is(string word) => Kind == TokenKind.Name && Text.Equals(word, StringComparison.OrdinalIgnoreCase);

    public bool IsSymbol(string symbol) => Kind == TokenKind.Symbol && Text == symbol;

    /// <summary>The piece as an error names it.</summary>
    public string Shown => Kind switch
    {
        TokenKind.End => "the end of [Code]",
        TokenKind.Text => "a string",
        TokenKind.Number => Number.ToString(CultureInfo.InvariantCulture),
        _ => Text,
    };
}

/// <summary>
/// Cuts <c>[Code]</c> into its pieces (TDD 4.6).  Comments go, in all three forms: <c>{ }</c> and <c>(* *)</c>, which
/// can run over lines, and <c>//</c> to the end of a line.  A string stays on its line.
/// </summary>
internal static class CodeLexer
{
    private static readonly string[] TwoCharacterSymbols = [":=", "<>", "<=", ">=", ".."];

    private const string OneCharacterSymbols = "=<>+-*/();:,.[]^@";

    public static List<Token> Read(IReadOnlyList<SourceLine> lines, List<ScriptError> errors)
    {
        var tokens = new List<Token>();

        // A comment that is open at the end of a line: its closing mark, and where it began.
        string? closing = null;
        Origin opened = default;

        foreach (var line in lines)
        {
            var text = line.Text;
            var i = 0;
            while (i < text.Length)
            {
                if (closing is not null)
                {
                    var end = text.IndexOf(closing, i, StringComparison.Ordinal);
                    if (end < 0) break;

                    i = end + closing.Length;
                    closing = null;
                    continue;
                }

                var c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    break;
                }
                else if (c == '{')
                {
                    // {$IFDEF ...} and the like are instructions to Inno Setup's compiler, not comments.
                    if (i + 1 < text.Length && text[i + 1] == '$') errors.Add(ScriptErrors.CodeNotSupported(line.Origin, "A compiler directive ({$...})"));
                    closing = "}";
                    opened = line.Origin;
                    i++;
                }
                else if (c == '(' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    closing = "*)";
                    opened = line.Origin;
                    i += 2;
                }
                else if (c == '\'' || c == '#')
                {
                    i = Text(text, i, line.Origin, tokens, errors);
                }
                else if (char.IsAsciiDigit(c) || c == '$')
                {
                    i = Number(text, i, line.Origin, tokens, errors);
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    var start = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    tokens.Add(new Token(TokenKind.Name, text[start..i], 0, line.Origin));
                }
                else if (i + 1 < text.Length && TwoCharacterSymbols.Contains(text.Substring(i, 2)))
                {
                    tokens.Add(new Token(TokenKind.Symbol, text.Substring(i, 2), 0, line.Origin));
                    i += 2;
                }
                else if (OneCharacterSymbols.Contains(c))
                {
                    tokens.Add(new Token(TokenKind.Symbol, c.ToString(), 0, line.Origin));
                    i++;
                }
                else
                {
                    errors.Add(ScriptErrors.CodeCharacter(line.Origin, c));
                    i++;
                }
            }
        }

        if (closing is not null) errors.Add(ScriptErrors.CodeCommentNotClosed(opened));

        var last = lines.Count > 0 ? lines[^1].Origin : default;
        tokens.Add(new Token(TokenKind.End, "", 0, last));
        return tokens;
    }

    /// <summary>A string: quoted pieces, where <c>''</c> is a quote, and character codes, with nothing between them.</summary>
    private static int Text(string text, int i, Origin at, List<Token> tokens, List<ScriptError> errors)
    {
        var value = new StringBuilder();
        while (i < text.Length && (text[i] == '\'' || text[i] == '#'))
        {
            if (text[i] == '#')
            {
                var start = ++i;
                var hex = i < text.Length && text[i] == '$';
                if (hex) i++;
                var digits = i;
                while (i < text.Length && (hex ? char.IsAsciiHexDigit(text[i]) : char.IsAsciiDigit(text[i]))) i++;

                if (i == digits || !int.TryParse(text.AsSpan(digits, i - digits), hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                        CultureInfo.InvariantCulture, out var code) || code > char.MaxValue)
                {
                    errors.Add(ScriptErrors.CodeNumber(at, "#" + text[start..i]));
                    continue;
                }

                value.Append((char)code);
                continue;
            }

            i++;
            var closed = false;
            while (i < text.Length)
            {
                if (text[i] != '\'')
                {
                    value.Append(text[i++]);
                }
                else if (i + 1 < text.Length && text[i + 1] == '\'')
                {
                    value.Append('\'');
                    i += 2;
                }
                else
                {
                    i++;
                    closed = true;
                    break;
                }
            }

            if (!closed) errors.Add(ScriptErrors.CodeTextNotClosed(at));
        }

        tokens.Add(new Token(TokenKind.Text, value.ToString(), 0, at));
        return i;
    }

    private static int Number(string text, int i, Origin at, List<Token> tokens, List<ScriptError> errors)
    {
        var start = i;
        var hex = text[i] == '$';
        if (hex) i++;
        var digits = i;
        while (i < text.Length && (hex ? char.IsAsciiHexDigit(text[i]) : char.IsAsciiDigit(text[i]))) i++;

        // 1.5 and 1e3 are numbers with a fraction, which nothing here works with.  1..5 is not one.
        if (!hex && i < text.Length && (text[i] is 'e' or 'E' || (text[i] == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))))
        {
            while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '.')) i++;
            errors.Add(ScriptErrors.CodeNotSupported(at, $"A number with a fraction ({text[start..i]})"));
            tokens.Add(new Token(TokenKind.Number, text[start..i], 0, at));
            return i;
        }

        // Nothing here is wider than 32 bits but a handle, and no script writes one of those as a number.
        if (i == digits || !long.TryParse(text.AsSpan(digits, i - digits), hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                CultureInfo.InvariantCulture, out var number) || number > uint.MaxValue)
        {
            errors.Add(ScriptErrors.CodeNumber(at, text[start..i]));
            number = 0;
        }

        tokens.Add(new Token(TokenKind.Number, text[start..i], number, at));
        return i;
    }
}
