using System.Buffers.Binary;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// The version a program or library carries in its version details, which decides whether a file already installed
/// is replaced when its <c>[Files]</c> entry has no <c>ignoreversion</c> (TDD 5.2).
/// </summary>
internal static unsafe class FileVersion
{
    /// <summary>The file's version as one number, its four parts 16 bits each; null when the file has no version
    /// details, or can't be read.</summary>
    public static ulong? Of(string path)
    {
        var length = Native.GetFileVersionInfoSize(path, out _);
        if (length == 0) return null;

        var block = new byte[length];
        fixed (byte* data = block)
        {
            if (Native.GetFileVersionInfo(path, 0, length, data) == 0) return null;
            if (Native.VerQueryValue(data, "\\", out var fixedInfo, out var fixedLength) == 0 || fixedLength < 16) return null;

            // The fixed part starts with a mark and its own version, then the file's version in two halves.
            var info = new ReadOnlySpan<byte>((void*)fixedInfo, 16);
            if (BinaryPrimitives.ReadUInt32LittleEndian(info) != 0xFEEF04BD) return null;
            return ((ulong)BinaryPrimitives.ReadUInt32LittleEndian(info[8..]) << 32) | BinaryPrimitives.ReadUInt32LittleEndian(info[12..]);
        }
    }

    /// <summary>
    /// Whether a new file takes the place of the one that is there, by Inno Setup's rules for an entry without
    /// <c>ignoreversion</c> (its help, the [Files] section, read 31 December 2026): an older file is replaced; one of
    /// the same version or newer is kept; one with a version is kept when the new file has none; one with no version
    /// is replaced.
    /// </summary>
    public static bool Replaces(ulong? newVersion, ulong? existingVersion)
    {
        if (existingVersion is null) return true;
        if (newVersion is null) return false;
        return newVersion > existingVersion;
    }
}
