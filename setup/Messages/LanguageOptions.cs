using System.Globalization;
using System.Text;

namespace MultifariousInstaller.Setup.Messages;

/// <summary>
/// A language's <c>[LangOptions]</c> (TDD 4.5): what <c>Default.isl</c> sets, with the language's own file over it.
/// </summary>
/// <param name="Name">The language's name in the language itself, as the language dialog shows it.</param>
/// <param name="Id">Windows' language identifier, such as 0x0409, which setup matches against Windows' language.
/// Zero when the language has none.</param>
/// <param name="CodePage">The code page the file names.  It is read and not used: a message file is UTF-8.</param>
/// <param name="RightToLeft">The wizard is mirrored and its text reads right to left.</param>
/// <param name="Fonts">The font entries the files set, as written, by name: <c>DialogFontName</c>,
/// <c>DialogFontSize</c>, <c>DialogFontBaseScaleWidth</c>, <c>DialogFontBaseScaleHeight</c>, <c>WelcomeFontName</c>
/// and <c>WelcomeFontSize</c>.  One that isn't set isn't here.</param>
public sealed record LanguageOptions(string Name, int Id, int CodePage, bool RightToLeft, IReadOnlyDictionary<string, string> Fonts)
{
    /// <summary><c>$0409</c>, or a number in decimal; null when the text is neither.</summary>
    internal static int? ParseId(string text)
    {
        if (text.StartsWith('$'))
        {
            var digits = text[1..];
            return digits.Length is > 0 and <= 4 && digits.All(char.IsAsciiHexDigit)
                ? int.Parse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
                : null;
        }

        return text.Length is > 0 and <= 5 && text.All(char.IsAsciiDigit) && int.Parse(text, CultureInfo.InvariantCulture) <= 0xFFFF
            ? int.Parse(text, CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// A language's name with each <c>&lt;nnnn&gt;</c> replaced by the character with that code in hexadecimal, the
    /// form some message files use for letters outside ASCII (<c>&lt;010C&gt;e&lt;0161&gt;tina</c>).
    /// </summary>
    internal static string DecodeName(string text)
    {
        if (!text.Contains('<')) return text;

        var result = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '<' && i + 5 < text.Length && text[i + 5] == '>' && text.AsSpan(i + 1, 4).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0)
            {
                result.Append((char)int.Parse(text.AsSpan(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                i += 6;
            }
            else
            {
                result.Append(text[i++]);
            }
        }

        return result.ToString();
    }
}
