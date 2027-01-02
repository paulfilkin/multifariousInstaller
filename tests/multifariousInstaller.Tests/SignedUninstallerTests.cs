using System.Buffers.Binary;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Changes a program as signing changes it, with no certificate: a checksum and the signature's entry in its headers,
/// then zeros to a multiple of eight bytes and a signature that is nothing but its heading and numbers.
/// </summary>
internal static class TestSignature
{
    public const int Length = 1360;

    public static byte[] Sign(byte[] program)
    {
        var position = (program.Length + 7) / 8 * 8;
        var signed = new byte[position + Length];
        program.CopyTo(signed, 0);

        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(Checksum(program)), 0x00C0FFEE);
        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(Entry(program)), (uint)position);
        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(Entry(program) + 4), Length);

        // The signature's length, the layout Windows uses now, and the kind it uses for programs.
        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(position), Length);
        BinaryPrimitives.WriteUInt16LittleEndian(signed.AsSpan(position + 4), 0x0200);
        BinaryPrimitives.WriteUInt16LittleEndian(signed.AsSpan(position + 6), 2);
        new Random(52).NextBytes(signed.AsSpan(position + 8));
        return signed;
    }

    /// <summary>Signs a program's file, and gives its path.</summary>
    public static string SignFile(string path)
    {
        File.WriteAllBytes(path, Sign(File.ReadAllBytes(path)));
        return path;
    }

    /// <summary>Where the checksum is in a 64-bit program.</summary>
    public static int Checksum(byte[] program) => Optional(program) + 64;

    /// <summary>Where the signature's entry is in a 64-bit program: the fifth in the list of tables.</summary>
    public static int Entry(byte[] program) => Optional(program) + 112 + 4 * 8;

    private static int Optional(byte[] program) => BinaryPrimitives.ReadInt32LittleEndian(program.AsSpan(0x3C)) + 24;
}

/// <summary>
/// An installer made with a signed uninstaller (TDD 5.3 and 7.1): the uninstaller written to be signed, its signature
/// taken into the installer, put back byte for byte when it installs, and refused when it isn't this script's.
/// </summary>
public class SignedUninstallerTests
{
    private static string Written(TestInstaller test, string? script = null, string name = @"Signing\unins000.exe")
    {
        var result = test.Compile(script, change: request => request with { WriteUninstaller = test.Path(name) });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Null(result.Installer);
        Assert.Equal(test.Path(name), result.Uninstaller);
        return result.Uninstaller!;
    }

    private static string MadeWith(TestInstaller test, string signed, string? script = null, string name = "Signed")
    {
        var result = test.Compile(script, change: request => request with { SignedUninstaller = signed, OutputFolder = test.Path("Made"), OutputName = name });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Null(result.Uninstaller);
        return result.Installer!;
    }

    private static InstallerPackage Open(string installer)
    {
        Assert.Equal(PackageState.Good, InstallerPackage.Open(installer, out var package));
        return package!;
    }

    // A program's signature, read and put back

    /// <param name="more">Bytes more in the program's last section, so its image doesn't end at a multiple of eight.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ASignature_PutOnTheProgramAsItWas_GivesTheSignedOne(int more)
    {
        var program = File.ReadAllBytes(TestInstaller.StandInEngine);
        if (more > 0) program = Longer(program, more);
        var signed = TestSignature.Sign(program);

        var signature = PeImage.Signature(new MemoryStream(signed))!;
        Assert.Equal(signed.Length - program.Length, signature.Added.Length);

        using var copy = new MemoryStream();
        Assert.True(PeImage.CopyImage(new MemoryStream(program), copy, signature));
        Assert.Equal(signed, copy.ToArray());
    }

    private static byte[] Longer(byte[] program, int more)
    {
        // The last section's entry in the table of sections, 40 bytes each, has the length of its bytes at 16.
        var heading = BinaryPrimitives.ReadInt32LittleEndian(program.AsSpan(0x3C));
        var sections = BinaryPrimitives.ReadUInt16LittleEndian(program.AsSpan(heading + 6));
        var table = heading + 24 + BinaryPrimitives.ReadUInt16LittleEndian(program.AsSpan(heading + 20));
        var last = Enumerable.Range(0, sections).Select(i => table + i * 40)
            .MaxBy(entry => BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(entry + 20)));

        byte[] longer = [.. program, .. new byte[more]];
        var length = longer.AsSpan(last + 16);
        BinaryPrimitives.WriteUInt32LittleEndian(length, BinaryPrimitives.ReadUInt32LittleEndian(length) + (uint)more);
        Assert.Equal(longer.Length, PeImage.End(new MemoryStream(longer)));
        return longer;
    }

    [Fact]
    public void AProgram_WithNoSignature_OrSomethingElseAfterIt_HasNone()
    {
        var program = File.ReadAllBytes(TestInstaller.StandInEngine);
        var signed = TestSignature.Sign(program);
        var entry = TestSignature.Entry(program);

        Assert.NotNull(PeImage.Signature(new MemoryStream(signed)));
        Assert.Null(PeImage.Signature(new MemoryStream("Not a program."u8.ToArray())));
        Assert.Null(PeImage.Signature(new MemoryStream(program)));

        // Something after the program that its headers don't know of, and something after the signature.
        Assert.Null(PeImage.Signature(new MemoryStream([.. program, .. new byte[TestSignature.Length]])));
        Assert.Null(PeImage.Signature(new MemoryStream([.. signed, 0])));

        // Cut short, an entry that starts inside the program, one with no length, and a signature of another kind.
        Assert.Null(PeImage.Signature(new MemoryStream(signed[..^8])));
        Assert.Null(Changed(entry, (uint)program.Length - 8));
        Assert.Null(Changed(entry + 4, 0));
        Assert.Null(Changed(program.Length + 4, 0x00010200));
        Assert.Null(Changed(program.Length, TestSignature.Length + 8));

        ProgramSignature? Changed(int at, uint value)
        {
            var changed = (byte[])signed.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(at), value);
            return PeImage.Signature(new MemoryStream(changed));
        }
    }

    [Fact]
    public void Bytes_BetweenTheProgramAndItsSignature_AreZeros_OrItHasNone()
    {
        var program = Longer(File.ReadAllBytes(TestInstaller.StandInEngine), 3);
        var signed = TestSignature.Sign(program);
        Assert.NotNull(PeImage.Signature(new MemoryStream(signed)));

        signed[program.Length] = 1;
        Assert.Null(PeImage.Signature(new MemoryStream(signed)));
    }

    // The uninstaller, written to be signed

    [Fact]
    public void TheUninstallerWritten_IsTheOneAnInstallerWithoutASignatureInstalls_AndNoInstallerIsMade()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.Delete(test.SetupProgram);

        var progress = new TestProgress();
        var written = test.Files.Path(@"Signing\unins000.exe");
        var result = test.Files.Compile(test.Files.Path("Install.iss"), progress, request => request with { WriteUninstaller = written });

        Assert.Equal(written, result.Uninstaller);
        Assert.Equal(File.ReadAllBytes(test.App("unins000.exe")), File.ReadAllBytes(written));
        Assert.Equal(["unins000.exe"], Directory.EnumerateFileSystemEntries(test.Files.Path("Signing")).Select(Path.GetFileName));
        Assert.False(File.Exists(test.SetupProgram));
        Assert.Empty(progress.Reports);

        // Written again over the last one, it is the same.
        var first = File.ReadAllBytes(written);
        Written(test.Files, test.Files.Path("Install.iss"));
        Assert.Equal(first, File.ReadAllBytes(written));
    }

    [Fact]
    public void WritingTheUninstaller_MakesEveryCheckOfACompile()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", TestInstallation.Setup + "\r\n[Files]\r\nSource: \"Missing.txt\"; DestDir: \"{app}\"\r\n");

        var error = test.Error(script, request => request with { WriteUninstaller = test.Path("unins000.exe") });

        Assert.Equal("MI701", error.Id);
        Assert.False(File.Exists(test.Path("unins000.exe")));
    }

    [Fact]
    public void TheUninstaller_IsNotWrittenOver_WhatItIsMadeFrom()
    {
        using var test = TestInstaller.Sample();
        var engine = test.Path("Engine.exe");
        File.Copy(TestInstaller.StandInEngine, engine);
        var source = Directory.EnumerateFiles(test.Path(@"Compile\Program")).First();

        foreach (var file in new[] { test.Script, engine, source, test.SampleInstaller })
        {
            var before = File.Exists(file) ? File.ReadAllBytes(file) : null;
            var error = test.Error(change: request => request with { Engine = engine, WriteUninstaller = file });

            Assert.Equal(("MI723", file), (error.Id, error.Origin.File));
            Assert.Equal(before, File.Exists(file) ? File.ReadAllBytes(file) : null);
        }
    }

    [Fact]
    public void AnUninstaller_ThatIsOpenElsewhere_IsAnError_AndStaysAsItWas()
    {
        using var test = TestInstaller.Sample();
        var file = test.Write("unins000.exe", "An older uninstaller.");

        ScriptError error;
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            error = test.Error(change: request => request with { WriteUninstaller = file });
        }

        Assert.Equal("MI722", error.Id);
        Assert.Equal("An older uninstaller.", File.ReadAllText(file));
        Assert.False(File.Exists(file + ".tmp"));
    }

    // The installer made with the signed one

    [Fact]
    public void TheSignedUninstaller_IsInstalledByteForByte_AndSoIsItsCopy()
    {
        using var test = TestInstallation.Sample();
        var script = test.Files.Path("Install.iss");
        var signed = TestSignature.SignFile(Written(test.Files, script));
        var installer = MadeWith(test.Files, signed, script);

        // The signature alone is added to the installer, and not a second copy of the program.
        var added = new FileInfo(installer).Length - new FileInfo(test.SetupProgram).Length;
        Assert.InRange(added, 1, TestSignature.Length + 200);

        using var package = Open(installer);
        var result = test.Install(test.Request() with { Package = package, SetupProgram = installer });

        Assert.Equal(InstallOutcome.Installed, result.Outcome);
        Assert.Equal(File.ReadAllBytes(signed), File.ReadAllBytes(test.App("unins000.exe")));
        Assert.Equal(PackageState.None, InstallerPackage.Open(test.App("unins000.exe"), out _));

        var temporary = Directory.CreateDirectory(test.Files.Path("Temp")).FullName;
        var copy = Uninstaller.Copy(test.App("unins000.exe"), new TemporaryFolders(temporary, restricted: false));
        Assert.Equal(File.ReadAllBytes(signed), File.ReadAllBytes(copy));
    }

    [Fact]
    public void AnUpgrade_ReplacesTheUninstaller_SignedOrNot()
    {
        using var test = TestInstallation.Sample();
        var script = test.Files.Path("Install.iss");
        test.Installed();
        var plain = File.ReadAllBytes(test.App("unins000.exe"));

        var signed = TestSignature.SignFile(Written(test.Files, script));
        var installer = MadeWith(test.Files, signed, script);
        using var package = Open(installer);
        Assert.Equal(InstallOutcome.Installed, test.Install(test.Request() with { Package = package, SetupProgram = installer }).Outcome);
        Assert.Equal(File.ReadAllBytes(signed), File.ReadAllBytes(test.App("unins000.exe")));

        test.Installed();
        Assert.Equal(plain, File.ReadAllBytes(test.App("unins000.exe")));
    }

    /// <summary>Signing the installer changes the same fields of its headers, which the uninstaller must not take.</summary>
    [Fact]
    public void AnInstallerSignedAfterwards_StillInstallsTheSignedUninstaller()
    {
        using var test = TestInstallation.Sample();
        var script = test.Files.Path("Install.iss");
        var signed = TestSignature.SignFile(Written(test.Files, script));
        var installer = TestSignature.SignFile(MadeWith(test.Files, signed, script));

        using var package = Open(installer);
        Assert.True(package.ReadsBack());
        Assert.Equal(InstallOutcome.Installed, test.Install(test.Request() with { Package = package, SetupProgram = installer }).Outcome);

        Assert.Equal(File.ReadAllBytes(signed), File.ReadAllBytes(test.App("unins000.exe")));
    }

    [Fact]
    public void WithoutASignedUninstaller_TheInstallerHasNoSignatureForOne()
    {
        using var test = TestInstallation.Sample();

        Assert.Null(test.Package.UninstallerSignature);
    }

    // What is refused

    [Fact]
    public void AnUninstaller_ThatIsNotThere_OrNotSigned_IsRefused()
    {
        using var test = TestInstaller.Sample();
        var unsigned = Written(test);
        var text = test.Write("Text.exe", "This is not a program.");

        Refused(test, test.Path("None.exe"), "MI719");
        Refused(test, test.Folder, "MI719");
        Refused(test, unsigned, "MI720");
        Refused(test, text, "MI720");
    }

    [Fact]
    public void AnUninstaller_ThatIsNotThisScriptsAndEngines_IsRefused()
    {
        using var test = TestInstaller.Sample();
        var signed = File.ReadAllBytes(TestSignature.SignFile(Written(test)));

        // One byte changed in the program, near its start and in the middle.
        foreach (var at in new[] { 0x40, signed.Length / 2 })
        {
            var changed = (byte[])signed.Clone();
            changed[at] ^= 0x01;
            Refused(test, test.WriteBytes("Changed.exe", changed), "MI721");
        }

        // Another program altogether, another version of the script, and another engine.
        Refused(test, test.WriteBytes("Other.exe", TestSignature.Sign(File.ReadAllBytes(TestInstaller.StandInEngine))), "MI721");

        var later = test.Write("Later.iss", File.ReadAllText(test.Script).Replace("1.2.3", "1.2.4"));
        Refused(test, TestSignature.SignFile(Written(test, later, "Later.exe")), "MI721");

        var engine = File.ReadAllBytes(TestInstaller.StandInEngine);
        engine[0x40] ^= 0x01;
        var other = test.WriteBytes("Engine.exe", engine);
        var error = test.Error(change: request => request with { Engine = other, SignedUninstaller = test.WriteBytes("Good.exe", signed) });
        Assert.Equal("MI721", error.Id);

        // Nothing is wrong with the one it was made from.
        MadeWith(test, test.Path("Good.exe"));
    }

    private static void Refused(TestInstaller test, string uninstaller, string id)
    {
        var error = test.Error(change: request => request with { SignedUninstaller = uninstaller, OutputFolder = test.Path("Refused") });

        Assert.Equal((id, uninstaller), (error.Id, error.Origin.File));
        Assert.True(!Directory.Exists(test.Path("Refused")) || !Directory.EnumerateFileSystemEntries(test.Path("Refused")).Any());
    }

    [Fact]
    public void WritingTheUninstaller_AndUsingASignedOne_AreNotOneCompile()
    {
        using var test = TestInstaller.Sample();

        Assert.Throws<ArgumentException>(() => test.Compile(change: request => request with { WriteUninstaller = "a.exe", SignedUninstaller = "b.exe" }));
    }

    // A setup engine that is signed

    [Fact]
    public void ASignedEngine_IsTaken_AndItsSignatureLeftOut()
    {
        using var test = TestInstallation.Sample();
        var script = test.Files.Path("Install.iss");
        var engine = test.Files.WriteBytes("Engine.exe", TestSignature.Sign(File.ReadAllBytes(TestInstaller.StandInEngine)));

        var result = test.Files.Compile(script, change: request => request with { Engine = engine, OutputName = "FromSigned" });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        // The same installer as from the engine before it was signed, apart from the checksum signing set.
        var expected = File.ReadAllBytes(test.SetupProgram);
        var made = File.ReadAllBytes(result.Installer!);
        Assert.Equal(expected.Length, made.Length);
        var checksum = TestSignature.Checksum(expected);
        expected.AsSpan(checksum, 4).Clear();
        made.AsSpan(checksum, 4).Clear();
        Assert.Equal(expected, made);

        // And an uninstaller signed with the one engine fits the other.
        var signed = TestSignature.SignFile(Written(test.Files, script));
        var both = test.Files.Compile(script, change: request => request with { Engine = engine, SignedUninstaller = signed, OutputName = "Both" });
        Assert.True(both.Succeeded, string.Join(Environment.NewLine, both.Errors));
    }
}
