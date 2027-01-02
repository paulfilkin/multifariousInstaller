using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Tests;

/// <summary>
/// An installer's data (TDD 7.2): found after the program's image, refused when it is cut short or changed, still
/// found when a signature is added after it, and read back whatever its size.
/// </summary>
public class PackageTests
{
    private static PackageState State(string file)
    {
        var state = InstallerPackage.Open(file, out var package);
        package?.Dispose();
        Assert.Equal(state == PackageState.Good, package is not null);
        return state;
    }

    /// <summary>Where the installer's data starts: the length of the stand-in engine once its resources are set,
    /// which is the installer's length less its data's.</summary>
    private static long DataStart(string installer)
    {
        using var stream = File.OpenRead(installer);
        return PeImage.End(stream)!.Value;
    }

    [Fact]
    public void AProgram_WithNothingAfterIt_HoldsNoInstaller()
    {
        Assert.Equal(PackageState.None, State(TestInstaller.StandInEngine));
    }

    [Fact]
    public void AFile_ThatIsNotAProgram_HoldsNoInstaller()
    {
        using var test = TestInstaller.Empty();

        Assert.Equal(PackageState.None, State(test.Write("Text.exe", "This is not a program.")));
        Assert.Equal(PackageState.None, State(test.WriteBytes("Empty.exe", [])));
        Assert.Equal(PackageState.None, State(test.WriteBytes("Short.exe", [(byte)'M', (byte)'Z'])));
    }

    [Fact]
    public void TheData_StartsWhereTheProgramsImageEnds()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();

        var start = DataStart(installer);
        var bytes = File.ReadAllBytes(installer);

        Assert.True(start < bytes.Length);
        Assert.Equal("MFISETUP"u8.ToArray(), bytes[(int)start..((int)start + 8)]);
        Assert.Equal(bytes.Length - start, BitConverter.ToInt64(bytes, (int)start + 16));
    }

    [Fact]
    public void AnInstaller_CutBackToItsProgram_HoldsNoInstaller()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();
        var bytes = File.ReadAllBytes(installer);

        Assert.Equal(PackageState.None, State(test.WriteBytes("Cut.exe", bytes[..(int)DataStart(installer)])));
    }

    [Fact]
    public void Data_CutShort_IsRefused_WhereverItIsCut()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();
        var bytes = File.ReadAllBytes(installer);
        var start = (int)DataStart(installer);

        // Inside the heading, just after it, in the middle, and one byte from the end.
        foreach (var length in new[] { start + 8, start + 40, start + 64, start + 65, (start + bytes.Length) / 2, bytes.Length - 1 })
            Assert.Equal(PackageState.Damaged, State(test.WriteBytes("Cut.exe", bytes[..length])));

        Assert.Equal(PackageState.Good, State(test.WriteBytes("Whole.exe", bytes)));
    }

    [Fact]
    public void Data_WithOneByteChanged_IsRefused_WhereverTheByteIs()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();
        var bytes = File.ReadAllBytes(installer);
        var start = (int)DataStart(installer);

        // The layout's version, the length, the length of the contents list, the SHA-256, the first block, the middle,
        // and the last byte.
        foreach (var position in new[] { start + 8, start + 16, start + 24, start + 32, start + 63, start + 64, (start + bytes.Length) / 2, bytes.Length - 1 })
        {
            var changed = (byte[])bytes.Clone();
            changed[position] ^= 0x01;
            Assert.Equal(PackageState.Damaged, State(test.WriteBytes("Changed.exe", changed)));
        }
    }

    [Fact]
    public void Data_WithEveryByteOfItsHeadingChangedInTurn_IsNeverTakenAsGood()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();
        var bytes = File.ReadAllBytes(installer);
        var start = (int)DataStart(installer);

        for (var position = start; position < start + 64; position++)
        {
            var changed = (byte[])bytes.Clone();
            changed[position] ^= 0x80;
            Assert.NotEqual(PackageState.Good, State(test.WriteBytes("Changed.exe", changed)));
        }
    }

    [Fact]
    public void Bytes_AddedAfterTheData_AsSigningAdds_DoNotHideIt()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();
        var bytes = File.ReadAllBytes(installer);

        // A signature goes at the end of the file, after padding to a multiple of eight bytes.
        var padding = (8 - bytes.Length % 8) % 8;
        var signed = test.WriteBytes("Signed.exe", [.. bytes, .. new byte[padding], .. Enumerable.Range(0, 9000).Select(i => (byte)(i * 7))]);

        Assert.Equal(PackageState.Good, InstallerPackage.Open(signed, out var package));
        using (package)
        {
            Assert.Equal(11, package!.Files.Count);
            Assert.True(package.ReadsBack());
        }
    }

    [Fact]
    public void AnInstaller_WithNoFiles_IsStillAnInstaller()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", "[Setup]\r\nAppName=Sample Notes\r\nAppVersion=1.2.3\r\nDefaultDirName={autopf}\\Sample Notes\r\nArchitecturesInstallIn64BitMode=x64compatible\r\n");

        Assert.Equal(PackageState.Good, InstallerPackage.Open(test.Compiled(script), out var package));
        using (package)
        {
            Assert.Empty(package!.Files);
            Assert.True(package.ReadsBack());
            using var content = package.OpenContent();
            Assert.Equal(0, content.Read(new byte[16], 0, 16));
        }
    }

    [Fact]
    public void Files_LongerThanABlock_AndEmptyOnes_ReadBackAsTheyWere()
    {
        using var test = TestInstaller.Empty();

        // 40 MB that Brotli makes short work of: one line over and over with a number in it.  It crosses two block
        // ends, and the files after it start in the middle of a block.
        var big = new byte[40 * 1024 * 1024];
        for (var i = 0; i < big.Length; i++) big[i] = (byte)(i % 64 == 63 ? '\n' : 'a' + (i / 64 + i) % 26);
        test.WriteBytes(@"Files\Big.dat", big);
        test.WriteBytes(@"Files\Empty.dat", []);
        test.Write(@"Files\Small.txt", "A small file after the big one.");
        var script = test.Write("Sample.iss", """
            [Setup]
            AppName=Sample Notes
            AppVersion=1.2.3
            DefaultDirName={autopf}\Sample Notes
            ArchitecturesInstallIn64BitMode=x64compatible

            [Files]
            Source: "Files\*"; DestDir: "{app}"
            """);

        var installer = test.Compiled(script);

        Assert.True(new FileInfo(installer).Length < big.Length / 10);
        Assert.Equal(PackageState.Good, InstallerPackage.Open(installer, out var package));
        using (package)
        {
            Assert.Equal([("Big.dat", (long)big.Length), ("Empty.dat", 0L), ("Small.txt", 31L)], package!.Files.Select(file => (file.Path, file.Size)));

            using var content = package.OpenContent();
            var read = new byte[big.Length];
            content.ReadExactly(read);
            Assert.True(read.AsSpan().SequenceEqual(big));

            var small = new byte[31];
            content.ReadExactly(small);
            Assert.Equal("A small file after the big one.", System.Text.Encoding.UTF8.GetString(small));
            Assert.Equal(0, content.Read(new byte[1], 0, 1));
        }
    }

    // The contents list, written and read back

    /// <summary>Every sample script beside the tests, so one added later is written and read back too.</summary>
    public static TheoryData<string> SampleScripts() =>
        [.. Directory.GetFiles(TestScript.Samples, "*.iss").Select(file => Path.GetFileName(file)).Order()];

    [Theory]
    [MemberData(nameof(SampleScripts))]
    public void ASampleScriptsModelAndLanguages_ComeBackFromTheContentsList_AsTheyWent(string name)
    {
        var script = ScriptReader.Read(Path.Combine(TestScript.Samples, name)).Script!;
        var languages = SetupLanguages.Load(script, TestLanguages.Bundled).Languages!;
        PackagedFile[] files = [new(0, @"Sub\Name.txt", 12345678901, new DateTime(2026, 12, 31, 8, 30, 15, DateTimeKind.Utc).AddTicks(1234567))];
        PackagedFolder[] folders = [new(0, @"Sub\Empty")];
        PackageBlock[] blocks = [new(1000, 16 * 1024 * 1024), new(5, 7)];

        var read = ContentsList.Read(ContentsList.Write(new PackageContents(script, languages, files, folders, blocks)));

        Assert.Equal(ModelText.Lines(script, forData: true), ModelText.Lines(read.Script, forData: false));
        Assert.Equal(ModelText.Lines(languages), ModelText.Lines(read.Languages));
        Assert.Equal(files, read.Files);
        Assert.Equal(DateTimeKind.Utc, read.Files[0].Modified.Kind);
        Assert.Equal(folders, read.Folders);
        Assert.Equal(blocks, read.Blocks);

        // Names stay findable whatever their case.
        Assert.Equal(script.Directive("AppName"), read.Script.Directive("APPNAME"));
        Assert.Equal(languages[0].Messages["ButtonNext"], read.Languages[0].Messages["BUTTONNEXT"]);
    }

    [Fact]
    public void AContentsList_WithSomethingLeftOver_OrCutShort_IsNotRead()
    {
        var script = ScriptReader.Read(Path.Combine(TestScript.Samples, "Minimal.iss")).Script!;
        var bytes = ContentsList.Write(new PackageContents(script, [], [], [], []));

        Assert.Throws<InvalidDataException>(() => ContentsList.Read([.. bytes, 0]));
        Assert.ThrowsAny<IOException>(() => ContentsList.Read(bytes[..^3]));
    }

    [Fact]
    public void AnUninstallersSignature_ComesBackFromTheContentsList_AsItWent_AndCutShortIsNotRead()
    {
        var script = ScriptReader.Read(Path.Combine(TestScript.Samples, "Minimal.iss")).Script!;
        var signature = new ProgramSignature([1, 2, 3, 4], [5, 6, 7, 8, 9, 10, 11, 12], [.. Enumerable.Range(0, 1000).Select(i => (byte)(i * 7))]);
        var bytes = ContentsList.Write(new PackageContents(script, [], [], [], []) { UninstallerSignature = signature });

        var read = ContentsList.Read(bytes).UninstallerSignature!;

        Assert.Equal(signature.Checksum, read.Checksum);
        Assert.Equal(signature.Entry, read.Entry);
        Assert.Equal(signature.Added, read.Added);
        Assert.Throws<EndOfStreamException>(() => ContentsList.Read(bytes[..^1]));
        Assert.Null(ContentsList.Read(ContentsList.Write(new PackageContents(script, [], [], [], []))).UninstallerSignature);
    }

    [Theory]
    [InlineData(@"C:\work\sample\Sample.iss", @"C:\work\sample", "Sample.iss")]
    [InlineData(@"C:\work\sample\Parts\Tasks.iss", @"C:\work\sample", @"Parts\Tasks.iss")]
    [InlineData(@"C:\work\shared\Tasks.iss", @"C:\work\sample", "Tasks.iss")]
    [InlineData(@"D:\elsewhere\Tasks.iss", @"C:\work\sample", "Tasks.iss")]
    [InlineData("Sample.iss", "", "Sample.iss")]
    public void AScriptFilesPath_InTheData_IsRelativeToTheScriptsFolder_OrItsNameAlone(string file, string folder, string expected)
    {
        Assert.Equal(expected, ContentsList.PathInData(file, folder));
    }
}
