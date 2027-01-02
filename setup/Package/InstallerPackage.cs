using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Package;

/// <summary>What a setup exe turned out to hold.</summary>
public enum PackageState
{
    /// <summary>No installer's data: the setup engine alone, or a file that isn't a program.</summary>
    None,

    /// <summary>Data that is cut short, changed, or of a layout this version doesn't read.</summary>
    Damaged,

    /// <summary>Data that is whole.</summary>
    Good,
}

/// <summary>
/// The installer's data in a setup exe (TDD 7.2), found after the engine's image and checked before anything in it is
/// used: its length against the file's, and the SHA-256 of all of it.  The setup engine opens its own file with this.
/// </summary>
public sealed class InstallerPackage : IDisposable
{
    private readonly FileStream file;
    private readonly long blocksStart;
    private readonly IReadOnlyList<PackageBlock> blocks;

    private InstallerPackage(FileStream file, long blocksStart, PackageContents contents)
    {
        this.file = file;
        this.blocksStart = blocksStart;
        blocks = contents.Blocks;
        Script = contents.Script;
        Languages = contents.Languages;
        Files = contents.Files;
        Folders = contents.Folders;
        UninstallerSignature = contents.UninstallerSignature;
    }

    /// <summary>The script's model.  The paths of the script and the files it includes are relative to the script's
    /// folder, or names alone: the installer doesn't record where it was made.</summary>
    public ScriptModel Script { get; }

    /// <summary>Each of the script's languages with its texts (TDD 4.5).</summary>
    public IReadOnlyList<Language> Languages { get; }

    /// <summary>The files, in the order their bytes come in <see cref="OpenContent"/>.</summary>
    public IReadOnlyList<PackagedFile> Files { get; }

    /// <summary>The empty folders setup makes.</summary>
    public IReadOnlyList<PackagedFolder> Folders { get; }

    /// <summary>The signature setup puts on the uninstaller (TDD 5.3), or null when the installer was made without a
    /// signed one.</summary>
    internal ProgramSignature? UninstallerSignature { get; }

    /// <summary>
    /// Looks for an installer's data in a setup exe and checks it.
    /// </summary>
    /// <param name="path">The setup exe.  It can be the program that is running.</param>
    /// <param name="package">The data when it is <see cref="PackageState.Good"/>, to be disposed of; otherwise null.</param>
    /// <exception cref="IOException">The file could not be opened or read.</exception>
    public static PackageState Open(string path, out InstallerPackage? package)
    {
        package = null;
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
        var state = PackageState.Damaged;
        try
        {
            state = Open(file, out package);
            return state;
        }
        finally
        {
            if (state != PackageState.Good) file.Dispose();
        }
    }

    private static PackageState Open(FileStream file, out InstallerPackage? package)
    {
        package = null;

        var start = PeImage.End(file);
        if (start is null) return PackageState.None;

        // Nothing after the image, or something that isn't ours, such as the signature of an engine signed as it is.
        Span<byte> heading = stackalloc byte[PackageFormat.HeadingLength];
        file.Position = start.Value;
        var read = file.ReadAtLeast(heading, heading.Length, throwOnEndOfStream: false);
        if (read < PackageFormat.Mark.Length || !heading[..PackageFormat.Mark.Length].SequenceEqual(PackageFormat.Mark))
            return PackageState.None;
        if (read < heading.Length) return PackageState.Damaged;

        var version = BinaryPrimitives.ReadInt32LittleEndian(heading[8..]);
        var length = BinaryPrimitives.ReadInt64LittleEndian(heading[16..]);
        var contentsLength = BinaryPrimitives.ReadInt64LittleEndian(heading[24..]);
        if (version != PackageFormat.Version) return PackageState.Damaged;

        // Cut short: the heading has the length the data was written with.
        if (length < PackageFormat.HeadingLength || length > file.Length - start.Value) return PackageState.Damaged;
        if (contentsLength < 0 || contentsLength > length - PackageFormat.HeadingLength || contentsLength > int.MaxValue) return PackageState.Damaged;

        // Changed: the SHA-256 is of everything after the heading, then the heading's first part.
        var contentsStart = start.Value + length - contentsLength;
        var contents = new byte[contentsLength];
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var buffer = new byte[1024 * 1024];
            var left = contentsStart - file.Position;
            while (left > 0)
            {
                var count = file.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (count == 0) return PackageState.Damaged;
                hash.AppendData(buffer, 0, count);
                left -= count;
            }

            if (file.ReadAtLeast(contents, contents.Length, throwOnEndOfStream: false) != contents.Length) return PackageState.Damaged;
            hash.AppendData(contents);
            hash.AppendData(heading[..PackageFormat.HashedHeadingLength]);

            Span<byte> computed = stackalloc byte[32];
            hash.GetHashAndReset(computed);
            if (!CryptographicOperations.FixedTimeEquals(computed, heading[PackageFormat.HashedHeadingLength..])) return PackageState.Damaged;
        }

        // The data is what was written.  What is left to go wrong is a mistake in the compiler, and that is reported
        // as damaged too, since the installer can't be used.
        PackageContents list;
        try
        {
            using var expanded = new MemoryStream();
            using (var brotli = new BrotliStream(new MemoryStream(contents), CompressionMode.Decompress))
            {
                brotli.CopyTo(expanded);
            }

            list = ContentsList.Read(expanded.ToArray());
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or FormatException or ArgumentException)
        {
            return PackageState.Damaged;
        }

        var blocksStart = start.Value + PackageFormat.HeadingLength;
        if (list.Blocks.Sum(block => (long)block.CompressedLength) != contentsStart - blocksStart) return PackageState.Damaged;
        if (list.Blocks.Sum(block => (long)block.Length) != list.Files.Sum(packaged => packaged.Size)) return PackageState.Damaged;
        if (list.Blocks.Any(block => block.CompressedLength <= 0 || block.Length <= 0 || block.Length > PackageFormat.BlockLength)) return PackageState.Damaged;

        package = new InstallerPackage(file, blocksStart, list);
        return PackageState.Good;
    }

    /// <summary>
    /// The files' bytes, one file after another in the order of <see cref="Files"/>, read forwards only.  Each file
    /// is its <see cref="PackagedFile.Size"/> long.  One of these at a time: they share the open file.
    /// </summary>
    public Stream OpenContent() => new ContentStream(file, blocksStart, blocks);

    /// <summary>
    /// Reads every file through to the end, as an installation would, without keeping anything.
    /// </summary>
    /// <returns>False when the blocks don't expand to the files' lengths.</returns>
    public bool ReadsBack()
    {
        try
        {
            using var content = OpenContent();
            var buffer = new byte[1024 * 1024];
            long total = 0;
            int count;
            while ((count = content.Read(buffer, 0, buffer.Length)) > 0) total += count;
            return total == Files.Sum(packaged => packaged.Size);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public void Dispose() => file.Dispose();

    /// <summary>The blocks expanded one at a time, as they are read.</summary>
    private sealed class ContentStream(FileStream file, long start, IReadOnlyList<PackageBlock> blocks) : Stream
    {
        private byte[] compressed = [];
        private byte[] expanded = [];
        private int expandedLength;
        private int position;
        private int next;
        private long filePosition = start;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (position == expandedLength && !NextBlock()) return 0;

            var count = Math.Min(buffer.Length, expandedLength - position);
            expanded.AsSpan(position, count).CopyTo(buffer);
            position += count;
            return count;
        }

        private bool NextBlock()
        {
            if (next == blocks.Count) return false;

            var block = blocks[next++];
            if (compressed.Length < block.CompressedLength) compressed = new byte[block.CompressedLength];
            if (expanded.Length < block.Length) expanded = new byte[block.Length];

            file.Position = filePosition;
            if (file.ReadAtLeast(compressed.AsSpan(0, block.CompressedLength), block.CompressedLength, throwOnEndOfStream: false) != block.CompressedLength)
                throw new InvalidDataException("The installer's data ends inside a block.");
            filePosition += block.CompressedLength;

            if (!BrotliDecoder.TryDecompress(compressed.AsSpan(0, block.CompressedLength), expanded, out var written) || written != block.Length)
                throw new InvalidDataException("A block of the installer's data doesn't expand to its length.");

            expandedLength = written;
            position = 0;
            return true;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
