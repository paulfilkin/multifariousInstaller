using System.Buffers.Binary;
using System.IO.Compression;

namespace MultifariousInstaller.Setup.Package;

/// <summary>
/// The layout of an installer's data (TDD 7.2), which follows the setup engine's image in the setup exe:
/// <list type="bullet">
/// <item>a heading of 64 bytes: eight bytes that mark the data, the layout's version, the data's whole length, the
/// length of the contents list, and a SHA-256;</item>
/// <item>the files, as one stream cut into blocks of 16 MB, each block compressed on its own with Brotli;</item>
/// <item>the contents list, compressed with Brotli: the script's model, each language's texts, the files with their
/// lengths, each block's length, and the uninstaller's signature where there is one.</item>
/// </list>
/// The SHA-256 is of everything after the heading followed by the heading's first 32 bytes, so a change anywhere in
/// the data shows.  An installer always carries the engine it was made with, so the layout can change with the
/// version and no engine has to read an older one.
/// </summary>
internal static class PackageFormat
{
    public const int Version = 2;

    public const int HeadingLength = 64;

    /// <summary>The part of the heading the SHA-256 covers: everything before the SHA-256 itself.</summary>
    public const int HashedHeadingLength = 32;

    /// <summary>The files' stream is cut into blocks of this many bytes, so the blocks can be compressed at the same
    /// time on several processors.  Brotli looks back 16 MB at most, so little is lost by starting again.</summary>
    public const int BlockLength = 16 * 1024 * 1024;

    /// <summary>Brotli's highest level and its largest window (2 to the power 24 bytes).</summary>
    public const int Quality = 11;
    public const int Window = 24;

    public static ReadOnlySpan<byte> Mark => "MFISETUP"u8;

    /// <summary>The heading's first 32 bytes.</summary>
    public static void WriteHeading(Span<byte> heading, long length, long contentsLength)
    {
        heading.Clear();
        Mark.CopyTo(heading);
        BinaryPrimitives.WriteInt32LittleEndian(heading[8..], Version);
        BinaryPrimitives.WriteInt64LittleEndian(heading[16..], length);
        BinaryPrimitives.WriteInt64LittleEndian(heading[24..], contentsLength);
    }

    public static byte[] Compress(ReadOnlySpan<byte> bytes)
    {
        var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
        if (!BrotliEncoder.TryCompress(bytes, compressed, out var written, Quality, Window))
            throw new InvalidOperationException("Brotli could not compress the installer's contents list.");
        return compressed[..written];
    }
}
