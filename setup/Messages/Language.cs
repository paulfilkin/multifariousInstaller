using System.Text;

namespace MultifariousInstaller.Setup.Messages;

/// <summary>
/// One of an installer's languages with every text it has (TDD 4.5): <c>Default.isl</c>'s, with the language's own
/// file over them and the script's <c>[CustomMessages]</c> over those.  Names are not case-sensitive.
/// </summary>
public sealed class Language
{
    /// <summary>The name the script gives the language in <c>[Languages]</c>, or <c>default</c> when the script has
    /// no <c>[Languages]</c>.</summary>
    public required string Name { get; init; }

    public required LanguageOptions Options { get; init; }

    /// <summary>The <c>[Messages]</c> texts as written, by id.  Every id of <c>Default.isl</c> is here.</summary>
    public required IReadOnlyDictionary<string, string> Messages { get; init; }

    /// <summary>The <c>[CustomMessages]</c> texts as written, by name.</summary>
    public required IReadOnlyDictionary<string, string> CustomMessages { get; init; }

    /// <summary>A message with its arguments put in.</summary>
    /// <exception cref="InvalidOperationException">There is no message with that id.</exception>
    public string Message(string id, params IReadOnlyList<string> arguments) =>
        Messages.TryGetValue(id, out var text)
            ? Format(text, arguments)
            : throw new InvalidOperationException($"There is no message '{id}'.");

    /// <summary>A custom message with its arguments put in: what <c>{cm:Name,argument}</c> gives.</summary>
    /// <exception cref="InvalidOperationException">The language has no custom message of that name.</exception>
    public string CustomMessage(string name, params IReadOnlyList<string> arguments) =>
        CustomMessages.TryGetValue(name, out var text)
            ? Format(text, arguments)
            : throw new InvalidOperationException($"The language '{Name}' has no custom message '{name}'.");

    /// <summary>
    /// A text with <c>%1</c> to <c>%9</c> replaced by the arguments, <c>%n</c> by a line break and <c>%%</c> by a
    /// per cent sign.  A <c>%1</c> with no argument for it stays as written.
    /// </summary>
    public static string Format(string text, params IReadOnlyList<string> arguments)
    {
        if (!text.Contains('%')) return text;

        var result = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (text[i] != '%')
            {
                result.Append(text[i]);
            }
            else if (next == '%')
            {
                result.Append('%');
                i++;
            }
            else if (next == 'n')
            {
                result.Append("\r\n");
                i++;
            }
            else if (next is >= '1' and <= '9' && next - '1' < arguments.Count)
            {
                result.Append(arguments[next - '1']);
                i++;
            }
            else
            {
                result.Append('%');
            }
        }

        return result.ToString();
    }
}
