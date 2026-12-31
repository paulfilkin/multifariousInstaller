using System.Runtime.InteropServices;
using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Tests;

/// <summary>
/// A folder of its own in the temporary folder, for the tests that compile: with the sample script
/// <c>Compile.iss</c> and its files, or empty for a script a test writes.  It is deleted when the test ends.
/// </summary>
internal sealed class TestInstaller : IDisposable
{
    private TestInstaller() => Directory.CreateDirectory(Folder);

    public string Folder { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "multifariousInstaller.Tests", Guid.NewGuid().ToString("N"));

    /// <summary>
    /// The program that stands in for the setup engine: the tests' own.  Any Windows program can be the front of an
    /// installer, and the published engine needs a NativeAOT build the tests don't wait for.
    /// </summary>
    public static string StandInEngine => System.IO.Path.Combine(AppContext.BaseDirectory, "multifariousInstaller.Tests.exe");

    /// <summary>The sample script, once it is copied.</summary>
    public string Script => Path("Compile.iss");

    /// <summary>The installer the sample script names.</summary>
    public string SampleInstaller => Path(@"Compile\Output\SampleNotesSetup-1.2.3.exe");

    public static TestInstaller Empty() => new();

    /// <summary>
    /// The sample script and its files, with what a repository can't hold added: the icon, a hidden file, and
    /// folders with nothing in them.
    /// </summary>
    public static TestInstaller Sample()
    {
        var test = new TestInstaller();
        test.CopySample("Compile");

        test.WriteBytes(@"Compile\Notes.ico", TestIcon.File(16, 32));
        File.SetAttributes(test.Write(@"Compile\Program\Hidden.cfg", "colour=teal\r\n"), FileAttributes.Hidden);
        Directory.CreateDirectory(test.Path(@"Compile\Program\Data"));
        Directory.CreateDirectory(test.Path(@"Compile\Program\Help\Drafts\Old"));
        return test;
    }

    /// <summary>Copies a sample script and the folder of its files, which has the script's name.</summary>
    public void CopySample(string name)
    {
        File.Copy(System.IO.Path.Combine(TestScript.Samples, name + ".iss"), Path(name + ".iss"));

        var from = System.IO.Path.Combine(TestScript.Samples, name);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var to = Path(System.IO.Path.Combine(name, System.IO.Path.GetRelativePath(from, file)));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
    }

    public string Path(string relative) => System.IO.Path.Combine(Folder, relative);

    /// <summary>Writes a text file, with the folders it needs, and gives its full path.</summary>
    public string Write(string relative, string text)
    {
        var path = Path(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    public string WriteBytes(string relative, byte[] bytes)
    {
        var path = Path(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Compiles the sample script, or the script named, with the stand-in engine.  It stops when the test
    /// run is stopped.</summary>
    public CompileResult Compile(string? script = null, IProgress<CompileProgress>? progress = null,
        Func<CompileRequest, CompileRequest>? change = null) =>
        CompileUntil(TestContext.Current.CancellationToken, script, progress, change);

    /// <summary>As <see cref="Compile"/>, for a test that cancels the compile itself.</summary>
    public CompileResult CompileUntil(CancellationToken cancelled, string? script = null,
        IProgress<CompileProgress>? progress = null, Func<CompileRequest, CompileRequest>? change = null)
    {
        var request = new CompileRequest(script ?? Script, StandInEngine) { CompilerFolder = TestLanguages.Bundled };
        return SetupCompiler.Compile(change?.Invoke(request) ?? request, progress, cancelled);
    }

    /// <summary>The installer of a compile that must succeed.</summary>
    public string Compiled(string? script = null)
    {
        var result = Compile(script);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Installer!;
    }

    /// <summary>The one error of a compile that must have exactly one, and no installer.</summary>
    public ScriptError Error(string? script = null, Func<CompileRequest, CompileRequest>? change = null)
    {
        var result = Compile(script, change: change);
        Assert.Null(result.Installer);
        return Assert.Single(result.Errors);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left for Windows to clear with the rest of the temporary folder.
        }
    }
}

/// <summary>An icon made for the tests: a square of one colour with a lighter square inside it, in each size asked for.</summary>
internal static class TestIcon
{
    public static byte[] File(params int[] sizes)
    {
        var pictures = sizes.Select(Picture).ToList();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);

        var position = 6 + sizes.Length * 16;
        for (var i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)sizes[i]);
            writer.Write((byte)sizes[i]);
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write((uint)pictures[i].Length);
            writer.Write((uint)position);
            position += pictures[i].Length;
        }

        foreach (var picture in pictures) writer.Write(picture);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>One size as an icon file holds it: a 32-bit bitmap of twice the height, the second half its mask.</summary>
    public static byte[] Picture(int size)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40u);
        writer.Write(size);
        writer.Write(size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0u);
        writer.Write((uint)(size * size * 4));
        writer.Write(0);
        writer.Write(0);
        writer.Write(0u);
        writer.Write(0u);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var inner = x >= size / 4 && x < size * 3 / 4 && y >= size / 4 && y < size * 3 / 4;
                writer.Write(inner ? 0xFFE0F0F0u : 0xFF0F6E6Eu);
            }
        }

        writer.Write(new byte[(size + 31) / 32 * 4 * size]);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>Reads a resource out of a program, to see what the compiler put there.</summary>
internal static class TestResources
{
    public const int Icon = 3;
    public const int GroupIcon = 14;

    /// <summary>The bytes of a resource with a number for its name, or null when the program has none.</summary>
    public static byte[]? Read(string program, int type, int name)
    {
        var module = LoadLibraryEx(program, 0, 0x2 | 0x20);
        Assert.NotEqual(0, module);
        try
        {
            var found = FindResource(module, name, type);
            if (found == 0) return null;

            var bytes = new byte[SizeofResource(module, found)];
            Marshal.Copy(LockResource(LoadResource(module, found)), bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibraryEx(string fileName, nint file, uint flags);

    [DllImport("kernel32.dll")]
    private static extern int FreeLibrary(nint module);

    [DllImport("kernel32.dll", EntryPoint = "FindResourceW")]
    private static extern nint FindResource(nint module, nint name, nint type);

    [DllImport("kernel32.dll")]
    private static extern nint LoadResource(nint module, nint resource);

    [DllImport("kernel32.dll")]
    private static extern nint LockResource(nint data);

    [DllImport("kernel32.dll")]
    private static extern uint SizeofResource(nint module, nint resource);
}

/// <summary>Takes the compiler's reports of progress as they are made, on whatever thread.</summary>
internal sealed class TestProgress(Action<CompileProgress>? each = null) : IProgress<CompileProgress>
{
    private readonly List<CompileProgress> reports = [];

    public IReadOnlyList<CompileProgress> Reports
    {
        get
        {
            lock (reports) return [.. reports];
        }
    }

    public void Report(CompileProgress value)
    {
        lock (reports) reports.Add(value);
        each?.Invoke(value);
    }
}
