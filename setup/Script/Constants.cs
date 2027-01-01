using System.Text;

namespace MultifariousInstaller.Setup.Script;

/// <summary>What gives constants their values when a text is expanded: setup, while it installs.</summary>
public interface IConstantValues
{
    /// <summary>The value of a constant that takes no argument, such as <c>app</c> or <c>sys</c>, its name in lower
    /// case; null when there is no value for it.</summary>
    string? Value(string name);

    /// <summary><c>{cm:Name}</c> and <c>{cm:Name,argument}</c>: the message in setup's language, its arguments
    /// already expanded.</summary>
    string CustomMessage(string name, IReadOnlyList<string> arguments);

    /// <summary><c>{param:Name|default}</c>: the value of <c>/Name=value</c> on setup's command line, or null when
    /// the switch isn't there.</summary>
    string? Parameter(string name);
}

/// <summary>
/// Constants (TDD 4.4): <c>{app}</c> and the other folders, <c>{cm:Name}</c>, <c>{param:Name|default}</c>, and
/// <c>{{</c> for a brace.  A text in the model is kept as written.  Reading a script checks that every constant in it
/// is supported, and <see cref="Expand"/> puts the values in.
/// </summary>
public static class Constants
{
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // The installation.
        "app", "group", "uninstallexe", "src", "tmp",

        // Windows' folders.
        "win", "sys", "sysnative", "syswow64", "sd",
        "commonpf", "commonpf32", "commonpf64", "commoncf", "commoncf32", "commoncf64", "commonfonts",

        // One person's folders and everyone's.
        "localappdata", "userappdata", "commonappdata", "usercf", "userpf", "userfonts", "userfavorites",
        "usersavedgames", "usersendto",
        "userdesktop", "commondesktop", "userdocs", "commondocs", "userprograms", "commonprograms",
        "userstartmenu", "commonstartmenu", "userstartup", "commonstartup", "usertemplates", "commontemplates",

        // The per-user folder in a per-user installation, everyone's otherwise.
        "autoappdata", "autocf", "autocf32", "autocf64", "autodesktop", "autodocs", "autofonts",
        "autopf", "autopf32", "autopf64", "autoprograms", "autostartmenu", "autostartup", "autotemplates",
    };

    /// <summary>The constants that take no argument, without their braces.</summary>
    public static IReadOnlyCollection<string> Names => Known;

    /// <summary>
    /// The text with each constant replaced by its value, and <c>{{</c> by a brace.  Where a constant's value ends
    /// with a backslash and one follows the constant, the text gets one backslash, not two.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="values"/> has no value for a constant.</exception>
    public static string Expand(string text, IConstantValues values) => Walk(text, values, default, null, null);

    /// <summary>Whether a text has a constant in it.  <c>{{</c> is a brace, not a constant.</summary>
    public static bool HasConstant(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '{') continue;
            if (i + 1 >= text.Length || text[i + 1] != '{') return true;

            i++;
        }

        return false;
    }

    /// <summary>Adds an error for each constant in the text that isn't supported or can't be read.</summary>
    /// <param name="uses">Takes each <c>{cm:Name}</c> in the text, for the check that every language has the message
    /// (TDD 4.5).</param>
    internal static void Check(string text, Origin at, List<ScriptError> errors, List<CustomMessageUse>? uses = null) =>
        Walk(text, null, at, errors, uses);

    /// <summary>Checks the text when <paramref name="values"/> is null, and expands it otherwise.</summary>
    private static string Walk(string text, IConstantValues? values, Origin at, List<ScriptError>? errors,
        List<CustomMessageUse>? uses)
    {
        if (!text.Contains('{')) return text;

        var result = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] != '{')
            {
                result.Append(text[i++]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '{')
            {
                result.Append('{');
                i += 2;
                continue;
            }

            var close = Closing(text, i);
            if (close < 0)
            {
                errors?.Add(ScriptErrors.ConstantNotClosed(at));
                result.Append(text, i, text.Length - i);
                break;
            }

            var value = One(text[(i + 1)..close], values, at, errors, uses);
            result.Append(value);
            i = close + 1;
            if (value.EndsWith('\\') && i < text.Length && text[i] == '\\') i++;
        }

        return result.ToString();
    }

    /// <summary>One constant, given without its braces.</summary>
    private static string One(string inner, IConstantValues? values, Origin at, List<ScriptError>? errors,
        List<CustomMessageUse>? uses)
    {
        var colon = inner.IndexOf(':');
        if (colon < 0)
        {
            if (!Known.Contains(inner))
            {
                errors?.Add(ScriptErrors.UnknownConstant(at, inner));
                return values is null ? "" : "{" + inner + "}";
            }

            if (values is null) return "";
            return values.Value(inner.ToLowerInvariant())
                ?? throw new InvalidOperationException($"There is no value for the constant {{{inner}}}.");
        }

        var kind = inner[..colon];
        var rest = inner[(colon + 1)..];

        if (kind.Equals("cm", StringComparison.OrdinalIgnoreCase))
        {
            // {cm:Name,first,second}: the arguments can hold constants of their own.
            var parts = Split(rest, ',');
            var name = parts[0].Trim();
            if (name.Length == 0)
            {
                errors?.Add(ScriptErrors.ConstantSyntax(at, inner));
                return "";
            }

            uses?.Add(new CustomMessageUse(at, name));
            var arguments = new List<string>();
            for (var i = 1; i < parts.Count; i++) arguments.Add(Walk(parts[i], values, at, errors, uses));
            return values is null ? "" : values.CustomMessage(name, arguments);
        }

        if (kind.Equals("param", StringComparison.OrdinalIgnoreCase))
        {
            // {param:Name|default}: the default can hold constants of its own.
            var parts = Split(rest, '|');
            var name = parts[0].Trim();
            if (name.Length == 0)
            {
                errors?.Add(ScriptErrors.ConstantSyntax(at, inner));
                return "";
            }

            var fallback = parts.Count > 1 ? Walk(rest[(parts[0].Length + 1)..], values, at, errors, uses) : "";
            return values is null ? "" : values.Parameter(name) ?? fallback;
        }

        errors?.Add(ScriptErrors.UnknownConstant(at, inner));
        return values is null ? "" : "{" + inner + "}";
    }

    /// <summary>Where the constant opening at <paramref name="open"/> closes, past any constants inside it; -1 when
    /// it doesn't.</summary>
    internal static int Closing(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                if (i > open && i + 1 < text.Length && text[i + 1] == '{') i++;
                else depth++;
            }
            else if (text[i] == '}' && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The text cut at each separator that isn't inside a constant.</summary>
    private static List<string> Split(string text, char separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{') i++;
                else depth++;
            }
            else if (c == '}' && depth > 0)
            {
                depth--;
            }
            else if (c == separator && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }
}
