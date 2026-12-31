using System.Buffers.Binary;

namespace MultifariousInstaller.Setup.Package;

/// <summary>
/// Where a Windows program's own image ends in its file, worked out from its headers (TDD 7.2).  The installer's data
/// starts there.  A signature added to the file later goes after the data and changes none of the lengths this reads,
/// so it doesn't move the data.
/// </summary>
internal static class PeImage
{
    /// <summary>The length of the program's image, or null when the file isn't a Windows program or is cut short
    /// inside its image.</summary>
    public static long? End(Stream program)
    {
        // The file starts with the old MS-DOS heading, which gives where the real one is.
        Span<byte> dos = stackalloc byte[64];
        if (!Read(program, 0, dos) || dos[0] != (byte)'M' || dos[1] != (byte)'Z') return null;
        long heading = BinaryPrimitives.ReadInt32LittleEndian(dos[0x3C..]);
        if (heading <= 0) return null;

        // "PE", two zeros, then the heading: the number of sections is at 6 and the next heading's length at 20.
        Span<byte> coff = stackalloc byte[24];
        if (!Read(program, heading, coff) || BinaryPrimitives.ReadUInt32LittleEndian(coff) != 0x00004550) return null;
        var sections = BinaryPrimitives.ReadUInt16LittleEndian(coff[6..]);
        var optional = BinaryPrimitives.ReadUInt16LittleEndian(coff[20..]);

        // The image ends where its last section's bytes end.  Each section's entry is 40 bytes, with the length of its
        // bytes in the file at 16 and their position at 20.
        var table = heading + coff.Length + optional;
        var end = table + sections * 40L;
        Span<byte> section = stackalloc byte[40];
        for (var i = 0; i < sections; i++)
        {
            if (!Read(program, table + i * 40L, section)) return null;
            long length = BinaryPrimitives.ReadUInt32LittleEndian(section[16..]);
            long position = BinaryPrimitives.ReadUInt32LittleEndian(section[20..]);
            if (length > 0) end = Math.Max(end, position + length);
        }

        return end <= program.Length ? end : null;
    }

    private static bool Read(Stream stream, long position, Span<byte> buffer)
    {
        if (position < 0 || position > stream.Length - buffer.Length) return false;
        stream.Position = position;
        return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
    }
}
