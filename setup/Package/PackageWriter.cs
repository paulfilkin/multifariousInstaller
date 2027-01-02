using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Package;

/// <summary>
/// Writes an installer's data (<see cref="PackageFormat"/>) at the end of a copy of the setup engine.  The files are
/// read one after another as one stream, cut into blocks, and the blocks are compressed at the same time on as many
/// processors as there are, up to sixteen, then written in order.
/// </summary>
internal static class PackageWriter
{
    /// <summary>How much of a block is given to Brotli at a time, so progress is reported and a cancellation is
    /// noticed inside a block, which takes most of a minute to compress.</summary>
    private const int Step = 256 * 1024;

    /// <summary>A block read from the files, or compressed, in a buffer taken from the pool.</summary>
    private readonly record struct Block(byte[] Buffer, int Length, int RawLength);

    /// <param name="output">The copy of the engine, at its end.</param>
    /// <param name="signature">The uninstaller's signature, or null when there is none.</param>
    /// <param name="progress">Told how many of the files' bytes are compressed so far, never fewer than before.</param>
    /// <exception cref="SourceFileException">A source file could not be read, or changed since it was found.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public static void Write(Stream output, ScriptModel script, IReadOnlyList<Language> languages,
        IReadOnlyList<SourceFile> files, IReadOnlyList<PackagedFolder> folders, ProgramSignature? signature,
        Action<long>? progress, CancellationToken cancellation)
    {
        var start = output.Position;
        Span<byte> heading = stackalloc byte[PackageFormat.HeadingLength];
        output.Write(heading);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var blocks = WriteBlocks(output, hash, files, progress, cancellation);
        cancellation.ThrowIfCancellationRequested();

        var contents = PackageFormat.Compress(ContentsList.Write(
            new PackageContents(script, languages, files.Select(file => file.Packaged).ToList(), folders, blocks)
            {
                UninstallerSignature = signature,
            }));
        output.Write(contents);
        hash.AppendData(contents);

        var end = output.Position;
        PackageFormat.WriteHeading(heading, end - start, contents.Length);
        hash.AppendData(heading[..PackageFormat.HashedHeadingLength]);
        hash.GetHashAndReset(heading[PackageFormat.HashedHeadingLength..]);

        output.Position = start;
        output.Write(heading);
        output.Position = end;
    }

    private static List<PackageBlock> WriteBlocks(Stream output, IncrementalHash hash, IReadOnlyList<SourceFile> files,
        Action<long>? progress, CancellationToken cancellation)
    {
        var blocks = new List<PackageBlock>();
        var compressing = new Queue<Task<Block>>();
        var atOnce = Math.Clamp(Environment.ProcessorCount, 1, 16);
        long done = 0;
        var reporting = new object();

        // An error in one block stops the others, which would otherwise run on for up to a minute.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        void Compressed(int count)
        {
            if (progress is null) return;
            lock (reporting)
            {
                done += count;
                progress(done);
            }
        }

        void WriteNext()
        {
            var block = compressing.Dequeue().GetAwaiter().GetResult();
            try
            {
                output.Write(block.Buffer, 0, block.Length);
                hash.AppendData(block.Buffer, 0, block.Length);
                blocks.Add(new PackageBlock(block.Length, block.RawLength));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(block.Buffer);
            }
        }

        try
        {
            foreach (var raw in RawBlocks(files, stop.Token))
            {
                compressing.Enqueue(Task.Run(() => Compress(raw, Compressed, stop.Token)));
                while (compressing.Count >= atOnce) WriteNext();
            }

            while (compressing.Count > 0) WriteNext();
        }
        catch
        {
            // The blocks still being compressed end before their buffers and the output go.
            stop.Cancel();
            foreach (var task in compressing)
            {
                try
                {
                    ArrayPool<byte>.Shared.Return(task.GetAwaiter().GetResult().Buffer);
                }
                catch (Exception)
                {
                    // The first error is the one reported.
                }
            }

            throw;
        }

        return blocks;
    }

    /// <summary>The files' bytes, one file after another, in blocks.  Each file must be as long as it was when it was
    /// found, because the contents list has that length.</summary>
    private static IEnumerable<Block> RawBlocks(IReadOnlyList<SourceFile> files, CancellationToken cancellation)
    {
        byte[]? buffer = null;
        var filled = 0;

        foreach (var file in files)
        {
            cancellation.ThrowIfCancellationRequested();

            FileStream stream;
            try
            {
                stream = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (buffer is not null) ArrayPool<byte>.Shared.Return(buffer);
                throw new SourceFileException(file, error.Message, error);
            }

            using (stream)
            {
                var left = file.Packaged.Size;
                if (stream.Length != left)
                {
                    if (buffer is not null) ArrayPool<byte>.Shared.Return(buffer);
                    throw new SourceFileException(file, "The file changed while the installer was being made.");
                }

                while (left > 0)
                {
                    buffer ??= ArrayPool<byte>.Shared.Rent(PackageFormat.BlockLength);
                    var wanted = (int)Math.Min(left, PackageFormat.BlockLength - filled);
                    int read;
                    try
                    {
                        read = stream.ReadAtLeast(buffer.AsSpan(filled, wanted), wanted, throwOnEndOfStream: false);
                    }
                    catch (IOException error)
                    {
                        ArrayPool<byte>.Shared.Return(buffer);
                        throw new SourceFileException(file, error.Message, error);
                    }

                    if (read != wanted)
                    {
                        ArrayPool<byte>.Shared.Return(buffer);
                        throw new SourceFileException(file, "The file changed while the installer was being made.");
                    }

                    filled += read;
                    left -= read;
                    if (filled < PackageFormat.BlockLength) continue;

                    yield return new Block(buffer, filled, filled);
                    buffer = null;
                    filled = 0;
                }
            }
        }

        if (buffer is not null) yield return new Block(buffer, filled, filled);
    }

    /// <summary>Compresses one block, and gives its buffer back to the pool.</summary>
    private static Block Compress(Block raw, Action<int> compressed, CancellationToken cancellation)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(BrotliEncoder.GetMaxCompressedLength(raw.Length));
        var encoder = new BrotliEncoder(PackageFormat.Quality, PackageFormat.Window);
        try
        {
            var written = 0;
            for (var position = 0; position < raw.Length;)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = raw.Buffer.AsSpan(position, Math.Min(Step, raw.Length - position));
                while (source.Length > 0)
                {
                    var status = encoder.Compress(source, buffer.AsSpan(written), out var consumed, out var produced, isFinalBlock: false);
                    if (status == OperationStatus.InvalidData || (consumed == 0 && produced == 0))
                        throw new InvalidOperationException("Brotli could not compress a block of the installer's files.");
                    source = source[consumed..];
                    position += consumed;
                    written += produced;
                    compressed(consumed);
                }
            }

            OperationStatus end;
            do
            {
                end = encoder.Compress(ReadOnlySpan<byte>.Empty, buffer.AsSpan(written), out _, out var produced, isFinalBlock: true);
                written += produced;
                if (end == OperationStatus.DestinationTooSmall && produced == 0)
                    throw new InvalidOperationException("Brotli could not compress a block of the installer's files.");
            }
            while (end != OperationStatus.Done);

            return new Block(buffer, written, raw.Length);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
        finally
        {
            encoder.Dispose();
            ArrayPool<byte>.Shared.Return(raw.Buffer);
        }
    }
}
