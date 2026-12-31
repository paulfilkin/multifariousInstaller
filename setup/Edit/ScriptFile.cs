using System.Text;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Edit;

/// <summary>What ends the lines of a file.</summary>
public enum LineEnding
{
    /// <summary>Carriage return and line feed, as Windows writes.</summary>
    CrLf,

    /// <summary>Line feed alone.</summary>
    Lf,

    /// <summary>Carriage return alone.</summary>
    Cr,
}

/// <summary>
/// A script's file as the editor holds it (TDD 8.5): its text, and what must be the same when it is saved, the
/// byte-order mark and the line ending.  A script is opened by the rule the compiler reads one with: UTF-8, with or
/// without a mark, and nothing else.
/// </summary>
public sealed class ScriptFile
{
    /// <summary>What ends a line in <see cref="Text"/> and in the editor, whatever the file has.</summary>
    public const string EditorEnding = "\r\n";

    private ScriptFile(string text, bool byteOrderMark, LineEnding ending)
    {
        Text = text;
        ByteOrderMark = byteOrderMark;
        Ending = ending;
    }

    /// <summary>The file's text, each line ending as <see cref="EditorEnding"/>.</summary>
    public string Text { get; }

    /// <summary>Whether the file starts with UTF-8's byte-order mark.</summary>
    public bool ByteOrderMark { get; }

    /// <summary>The file's line ending.  A file with more than one kind has the one most of its lines end with, and
    /// is saved with that one throughout.</summary>
    public LineEnding Ending { get; }

    /// <summary>A script not yet saved: no mark, and Windows' line ending.</summary>
    public static ScriptFile New() => new("", false, LineEnding.CrLf);

    /// <summary>The file from its bytes, or null with the compiler's error for a file that isn't UTF-8.</summary>
    /// <param name="file">The file's name, for the error.</param>
    public static ScriptFile? Read(byte[] bytes, string file, out ScriptError? error)
    {
        var errors = new List<ScriptError>();
        var text = ScriptText.Decode(bytes, file, errors);
        error = errors.Count > 0 ? errors[0] : null;
        if (text is null) return null;

        return new ScriptFile(WithEnding(text, EditorEnding), ScriptText.HasMark(bytes), EndingOf(text));
    }

    /// <summary>The bytes to save for a text from the editor: the file's mark as it was found, and its line ending
    /// in place of whatever the text has.</summary>
    public byte[] Write(string text)
    {
        var written = WithEnding(text, Ending switch
        {
            LineEnding.Lf => "\n",
            LineEnding.Cr => "\r",
            _ => "\r\n",
        });

        var body = new UTF8Encoding(false).GetBytes(written);
        if (!ByteOrderMark) return body;

        var bytes = new byte[body.Length + 3];
        bytes[0] = 0xEF;
        bytes[1] = 0xBB;
        bytes[2] = 0xBF;
        body.CopyTo(bytes, 3);
        return bytes;
    }


    /// <summary>The line ending most lines have.  Windows' for a text with none, or with as many of one as another.</summary>
    internal static LineEnding EndingOf(string text)
    {
        int crLf = 0, lf = 0, cr = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lf++;
            }
            else if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crLf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
        }

        if (lf > crLf && lf >= cr) return LineEnding.Lf;
        return cr > crLf && cr > lf ? LineEnding.Cr : LineEnding.CrLf;
    }

    /// <summary>The text with every line ending, of any of the three kinds, written as one.</summary>
    internal static string WithEnding(string text, string ending)
    {
        if (text.AsSpan().IndexOfAny('\r', '\n') < 0) return text;

        var result = new StringBuilder(text.Length + 16);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                result.Append(ending);
            }
            else if (c == '\n')
            {
                result.Append(ending);
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>The text's lines without their endings, and where each starts.  A text that ends with a line ending
    /// has an empty line after it, as the editor shows one.</summary>
    public static (string[] Lines, int[] Starts) Lines(string text)
    {
        var lines = new List<string>();
        var starts = new List<int>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\r' && c != '\n') continue;

            lines.Add(text[start..i]);
            starts.Add(start);
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }

        lines.Add(text[start..]);
        starts.Add(start);
        return ([.. lines], [.. starts]);
    }
}
