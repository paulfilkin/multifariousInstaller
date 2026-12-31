using System.Text;

namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// A script file's bytes as lines.  A script is UTF-8, with or without a byte-order mark.  Anything else is an error:
/// there is no fall-back to Windows' code page, so a script reads the same on every computer.
/// </summary>
internal static class ScriptText
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The file's lines, or null with an error added when it isn't UTF-8.</summary>
    public static string[]? Lines(byte[] bytes, string file, List<ScriptError> errors)
    {
        var text = Decode(bytes, file, errors);
        if (text is null) return null;

        // A file that ends with a line ending has no line after it.
        var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        return lines.Length > 1 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /// <summary>Whether the bytes start with UTF-8's byte-order mark.</summary>
    public static bool HasMark(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    /// <summary>The file's text without its byte-order mark, line endings as they are, or null with an error added
    /// when it isn't UTF-8.  The editor opens a script by the same rule as the compiler reads one (TDD 8.5).</summary>
    public static string? Decode(byte[] bytes, string file, List<ScriptError> errors)
    {
        // UTF-16 starts with its mark, or has none and then holds a zero byte for every plain letter, which UTF-8 text
        // never has.
        var utf16 = bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF));
        if (utf16 || bytes.Contains((byte)0))
        {
            errors.Add(ScriptErrors.Utf16(file));
            return null;
        }

        var start = HasMark(bytes) ? 3 : 0;
        try
        {
            return Strict.GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            errors.Add(ScriptErrors.NotUtf8(file));
            return null;
        }
    }
}
