using System.Buffers.Binary;

namespace MultifariousInstaller.Setup.Package;

/// <summary>
/// Everything signing changes in a program (TDD 7.2): two fields of its headers, and what is added after its image.
/// With these and the program as it was before, the signed one can be made again byte for byte.
/// </summary>
/// <param name="Checksum">The headers' checksum, 4 bytes.</param>
/// <param name="Entry">The headers' entry for the signature, 8 bytes: where it starts and its length.</param>
/// <param name="Added">The bytes after the image: up to seven zeros, then the signature.</param>
internal sealed record ProgramSignature(byte[] Checksum, byte[] Entry, byte[] Added);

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

    /// <summary>
    /// Writes a program's image alone to a file: a setup exe without its installer's data, which is what the
    /// uninstaller is (TDD 5.3).  The headers' pointer to a signature is cleared, because a signature on the setup
    /// exe is after the data and is not copied.
    /// </summary>
    /// <param name="signature">A signature to put on the image: one <see cref="Signature"/> read from a program with
    /// the same image, which makes the copy that program, byte for byte.</param>
    /// <returns>False when the source isn't a Windows program, or has no place for the signature.</returns>
    public static bool CopyImage(Stream program, Stream destination, ProgramSignature? signature = null)
    {
        var end = End(program);
        if (end is null) return false;

        var fields = SigningFields(program, end.Value);
        if (fields is null && signature is not null) return false;

        var image = new byte[end.Value];
        program.Position = 0;
        if (program.ReadAtLeast(image, image.Length, throwOnEndOfStream: false) != image.Length) return false;

        if (fields is var (checksum, entry))
        {
            image.AsSpan(entry, EntryLength).Clear();
            if (signature is not null)
            {
                signature.Checksum.CopyTo(image, checksum);
                signature.Entry.CopyTo(image, entry);
            }
        }

        destination.Write(image);
        if (signature is not null) destination.Write(signature.Added);
        return true;
    }

    /// <summary>
    /// Reads the signature of a program that has nothing else after its image.  Whether Windows trusts it, or it
    /// fits the program, is not looked at.
    /// </summary>
    /// <returns>Null when the file isn't a Windows program, has no signature, or has something else after its image.</returns>
    public static ProgramSignature? Signature(Stream program)
    {
        if (End(program) is not { } end || SigningFields(program, end) is not var (checksum, entry)) return null;

        var signature = new ProgramSignature(new byte[ChecksumLength], new byte[EntryLength], []);
        if (!Read(program, checksum, signature.Checksum) || !Read(program, entry, signature.Entry)) return null;

        // The entry has where the signature starts, which is the first multiple of eight bytes after the image, and
        // its length, which takes it to the end of the file.
        long position = BinaryPrimitives.ReadUInt32LittleEndian(signature.Entry);
        long length = BinaryPrimitives.ReadUInt32LittleEndian(signature.Entry.AsSpan(4));
        if (position < end || position - end >= 8 || position + length != program.Length) return null;

        // The signature starts with its length and, at 6, its kind: 2 is the one Windows uses for programs.
        Span<byte> heading = stackalloc byte[8];
        if (length < heading.Length || !Read(program, position, heading)) return null;
        var first = BinaryPrimitives.ReadUInt32LittleEndian(heading);
        if (first < heading.Length || first > length || BinaryPrimitives.ReadUInt16LittleEndian(heading[6..]) != 2) return null;

        var added = new byte[program.Length - end];
        if (!Read(program, end, added) || added.AsSpan(0, (int)(position - end)).ContainsAnyExcept((byte)0)) return null;
        return signature with { Added = added };
    }

    /// <summary>Where the two fields of the headers that signing changes are, the checksum and the signature's entry
    /// in the list of tables, or null when the program's headers have no such entry.</summary>
    private static (int Checksum, int Entry)? SigningFields(Stream program, long end)
    {
        Span<byte> four = stackalloc byte[4];
        if (!Read(program, 0x3C, four)) return null;

        // After the 24 bytes End reads comes the optional heading, with the checksum at 64.  Its first two bytes tell
        // a 64-bit program from a 32-bit one, which have their list of tables at 112 and at 96, and the number of
        // tables just before it.  The fifth entry, 8 bytes, is the signature's.
        var optional = BinaryPrimitives.ReadInt32LittleEndian(four) + 24L;
        if (!Read(program, optional, four[..2])) return null;
        var tables = optional + (BinaryPrimitives.ReadUInt16LittleEndian(four) == 0x20B ? 112 : 96);
        var entry = tables + 4 * EntryLength;
        if (entry + EntryLength > end || !Read(program, tables - 4, four) || BinaryPrimitives.ReadUInt32LittleEndian(four) <= 4) return null;
        return ((int)(optional + 64), (int)entry);
    }

    public const int ChecksumLength = 4;
    public const int EntryLength = 8;

    private static bool Read(Stream stream, long position, Span<byte> buffer)
    {
        if (position < 0 || position > stream.Length - buffer.Length) return false;
        stream.Position = position;
        return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
    }
}
