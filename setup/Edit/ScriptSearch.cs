namespace MultifariousInstaller.Setup.Edit;

/// <summary>How the editor's find reads what is looked for (TDD 8.5).</summary>
/// <param name="MatchCase">Capitals and small letters are different letters.</param>
/// <param name="WholeWord">A match has no letter, digit or underscore straight before or after it.</param>
public readonly record struct SearchOptions(bool MatchCase, bool WholeWord);

/// <summary>
/// Find and replace in the editor's text (TDD 8.5): the next match and the one before, going round at either end, and
/// every match replaced.  What is looked for is plain text, with no patterns.
/// </summary>
public static class ScriptSearch
{
    /// <summary>The first match that starts at <paramref name="from"/> or after it, or failing that the first in the
    /// text; -1 when there is none.</summary>
    public static int Next(string text, string what, int from, SearchOptions options)
    {
        if (what.Length == 0) return -1;

        var found = Forward(text, what, Math.Clamp(from, 0, text.Length), options);
        return found >= 0 ? found : Forward(text, what, 0, options);
    }

    /// <summary>The last match that ends at <paramref name="before"/> or before it, or failing that the last in the
    /// text; -1 when there is none.</summary>
    public static int Previous(string text, string what, int before, SearchOptions options)
    {
        if (what.Length == 0) return -1;

        var found = Backward(text, what, Math.Clamp(before, 0, text.Length) - what.Length, options);
        return found >= 0 ? found : Backward(text, what, text.Length - what.Length, options);
    }

    /// <summary>How many matches the text has.  One match never starts inside another.</summary>
    public static int Count(string text, string what, SearchOptions options)
    {
        if (what.Length == 0) return 0;

        var count = 0;
        for (var at = Forward(text, what, 0, options); at >= 0; at = Forward(text, what, at + what.Length, options)) count++;
        return count;
    }

    /// <summary>The text with every match replaced, and how many there were.  What is put in is not looked through
    /// again.</summary>
    public static (string Text, int Count) ReplaceAll(string text, string what, string with, SearchOptions options)
    {
        if (what.Length == 0) return (text, 0);

        var result = new System.Text.StringBuilder(text.Length);
        var count = 0;
        var position = 0;
        for (var at = Forward(text, what, 0, options); at >= 0; at = Forward(text, what, position, options))
        {
            result.Append(text, position, at - position).Append(with);
            position = at + what.Length;
            count++;
        }

        if (count == 0) return (text, 0);
        result.Append(text, position, text.Length - position);
        return (result.ToString(), count);
    }

    /// <summary>Whether the text from <paramref name="start"/> for <paramref name="length"/> characters is a match:
    /// what Replace asks of the selection before it replaces it.</summary>
    public static bool IsMatch(string text, int start, int length, string what, SearchOptions options) =>
        what.Length > 0 && length == what.Length && start >= 0 && start + length <= text.Length
        && string.Compare(text, start, what, 0, length, Comparison(options)) == 0
        && (!options.WholeWord || IsWhole(text, start, length));

    private static StringComparison Comparison(SearchOptions options) =>
        options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private static int Forward(string text, string what, int from, SearchOptions options)
    {
        var comparison = Comparison(options);
        while (from <= text.Length - what.Length)
        {
            var at = text.IndexOf(what, from, comparison);
            if (at < 0) return -1;
            if (!options.WholeWord || IsWhole(text, at, what.Length)) return at;
            from = at + 1;
        }

        return -1;
    }

    /// <summary>The last match that starts at <paramref name="last"/> or before it.</summary>
    private static int Backward(string text, string what, int last, SearchOptions options)
    {
        var comparison = Comparison(options);
        var start = Math.Min(last, text.Length - what.Length);
        while (start >= 0)
        {
            // LastIndexOf looks back from the match's last character.
            var at = text.LastIndexOf(what, start + what.Length - 1, start + what.Length, comparison);
            if (at < 0) return -1;
            if (!options.WholeWord || IsWhole(text, at, what.Length)) return at;
            start = at - 1;
        }

        return -1;
    }

    private static bool IsWhole(string text, int at, int length) =>
        (at == 0 || !IsWordCharacter(text[at - 1])) && (at + length >= text.Length || !IsWordCharacter(text[at + length]));

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';
}
