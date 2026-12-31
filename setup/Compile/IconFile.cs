using System.Buffers.Binary;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>One picture of an icon: its twelve bytes of description (size, colours, length), and the picture.</summary>
internal sealed record IconImage(byte[] Description, byte[] Picture);

/// <summary>
/// An <c>.ico</c> file, as <c>SetupIconFile</c> names one (TDD 7.1): six bytes of heading, sixteen bytes for each
/// picture ending with where the picture is in the file, then the pictures.
/// </summary>
internal static class IconFile
{
    private const int Heading = 6;
    private const int Entry = 16;

    /// <summary>The file's pictures, or null when it isn't an icon file.</summary>
    public static IReadOnlyList<IconImage>? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < Heading) return null;

        // Reserved, then 1 for an icon (2 is a cursor), then how many pictures.
        if (BinaryPrimitives.ReadUInt16LittleEndian(file) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(file[2..]) != 1) return null;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(file[4..]);
        if (count == 0 || file.Length < Heading + count * Entry) return null;

        var images = new List<IconImage>();
        for (var i = 0; i < count; i++)
        {
            var entry = file.Slice(Heading + i * Entry, Entry);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            if (length == 0 || offset > file.Length || length > file.Length - offset) return null;

            images.Add(new IconImage(entry[..12].ToArray(), file.Slice((int)offset, (int)length).ToArray()));
        }

        return images;
    }

    /// <summary>
    /// The list of pictures as a program's resources hold it: the same heading, and for each picture its description
    /// followed by the number of the resource the picture is in, where the file has the picture's position.
    /// </summary>
    public static byte[] Group(IReadOnlyList<IconImage> images, int firstId)
    {
        var group = new byte[Heading + images.Count * 14];
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)images.Count);
        for (var i = 0; i < images.Count; i++)
        {
            var entry = group.AsSpan(Heading + i * 14, 14);
            images[i].Description.CopyTo(entry);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)(firstId + i));
        }

        return group;
    }
}
