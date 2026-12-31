using System.Text;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>
/// A program's version details as its resources hold them (TDD 7.1): the numbers Windows compares, and the texts
/// Explorer shows under Properties.  The layout is Windows' VS_VERSIONINFO: a tree whose every part starts with its
/// length, the length of its value and whether the value is text, then its name, and starts on a multiple of four
/// bytes.
/// </summary>
internal static class VersionResource
{
    /// <summary>The texts are in no particular language, in Unicode: language 0, code page 1200.</summary>
    private const string Translation = "000004B0";

    /// <param name="fileVersion">Four numbers.</param>
    /// <param name="productVersion">Four numbers.</param>
    /// <param name="texts">Names such as <c>FileDescription</c>, each with its text.</param>
    public static byte[] Build(ushort[] fileVersion, ushort[] productVersion, IReadOnlyList<KeyValuePair<string, string>> texts)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Unicode);

        var root = Start(writer, "VS_VERSION_INFO", valueLength: 52, text: false);

        // VS_FIXEDFILEINFO, 52 bytes.
        writer.Write(0xFEEF04BDu);                                              // its signature
        writer.Write(0x00010000u);                                              // the layout's version
        writer.Write(((uint)fileVersion[0] << 16) | fileVersion[1]);
        writer.Write(((uint)fileVersion[2] << 16) | fileVersion[3]);
        writer.Write(((uint)productVersion[0] << 16) | productVersion[1]);
        writer.Write(((uint)productVersion[2] << 16) | productVersion[3]);
        writer.Write(0x3Fu);                                                    // which flags are meaningful
        writer.Write(0u);                                                       // flags: none
        writer.Write(0x00040004u);                                              // for Windows NT, 32-bit interface
        writer.Write(1u);                                                       // an application
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        Align(writer);

        var strings = Start(writer, "StringFileInfo", valueLength: 0, text: true);
        var table = Start(writer, Translation, valueLength: 0, text: true);
        foreach (var (name, value) in texts)
        {
            // A text's length is counted in characters, with the zero that ends it.
            var entry = Start(writer, name, valueLength: (ushort)(value.Length + 1), text: true);
            writer.Write(value.ToCharArray());
            writer.Write((ushort)0);
            Finish(writer, entry);
        }

        Finish(writer, table);
        Finish(writer, strings);

        var variables = Start(writer, "VarFileInfo", valueLength: 0, text: true);
        var translation = Start(writer, "Translation", valueLength: 4, text: false);
        writer.Write((ushort)0);
        writer.Write((ushort)1200);
        Finish(writer, translation);
        Finish(writer, variables);

        Finish(writer, root);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Starts a part and gives where it starts, for <see cref="Finish"/> to write its length there.</summary>
    private static long Start(BinaryWriter writer, string name, ushort valueLength, bool text)
    {
        Align(writer);
        var start = writer.BaseStream.Position;
        writer.Write((ushort)0);
        writer.Write(valueLength);
        writer.Write((ushort)(text ? 1 : 0));
        writer.Write(name.ToCharArray());
        writer.Write((ushort)0);
        Align(writer);
        return start;
    }

    /// <summary>Writes a part's length, which doesn't count the padding after it.</summary>
    private static void Finish(BinaryWriter writer, long start)
    {
        var end = writer.BaseStream.Position;
        writer.BaseStream.Position = start;
        writer.Write((ushort)(end - start));
        writer.BaseStream.Position = end;
    }

    private static void Align(BinaryWriter writer)
    {
        while (writer.BaseStream.Position % 4 != 0) writer.Write((byte)0);
    }
}
