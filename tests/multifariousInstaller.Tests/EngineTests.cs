using System.Diagnostics;
using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The published setup engine with an installer's data after it (TDD 7.2 and 9.2).  <c>MFI_ENGINE</c> names the
/// published engine, which takes a NativeAOT build to make; without the variable the test is skipped.  The engine is
/// run with <c>/CHECK</c>, which shows nothing: 0 for no data or good data read through to the end, 1 for data that
/// is cut short or changed.
/// </summary>
public class EngineTests
{
    private const string Variable = "MFI_ENGINE";

    [Fact]
    public void ThePublishedEngine_FindsItsData_ChecksIt_AndReadsItBack()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Sample();
        var result = test.Compile(change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;
        var bytes = File.ReadAllBytes(installer);

        // The engine alone, and the engine with its data.
        Assert.Equal(0, Check(engine!));
        Assert.Equal(0, Check(installer));

        // The script's version details and icon, on the real engine.
        Assert.Equal("Sample Notes Setup", FileVersionInfo.GetVersionInfo(installer).FileDescription);
        Assert.Equal(TestIcon.Picture(16), TestResources.Read(installer, TestResources.Icon, 1));

        // Cut short, and with one byte changed in the middle of the data.
        var engineLength = bytes.Length - DataLength(bytes);
        Assert.Equal(1, Check(test.WriteBytes("Cut.exe", bytes[..^1])));
        Assert.Equal(1, Check(test.WriteBytes("CutInHalf.exe", bytes[..((engineLength + bytes.Length) / 2)])));
        var changed = (byte[])bytes.Clone();
        changed[(engineLength + bytes.Length) / 2] ^= 0x01;
        Assert.Equal(1, Check(test.WriteBytes("Changed.exe", changed)));

        // Bytes after the data, as signing adds.
        Assert.Equal(0, Check(test.WriteBytes("Signed.exe", [.. bytes, .. new byte[(8 - bytes.Length % 8) % 8], .. new byte[9000]])));
    }

    /// <summary>The length of the data at the end of an installer: the heading has it, and the heading starts with
    /// its mark.</summary>
    private static int DataLength(byte[] installer)
    {
        var mark = installer.AsSpan().LastIndexOf("MFISETUP"u8);
        Assert.True(mark > 0);
        return (int)BitConverter.ToInt64(installer, mark + 16);
    }

    /// <summary>Runs a program with <c>/CHECK</c> and gives its exit code.</summary>
    private static int Check(string program)
    {
        using var process = Process.Start(new ProcessStartInfo(program, "/CHECK") { UseShellExecute = false })!;
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), $"'{program} /CHECK' did not end.");
        return process.ExitCode;
    }
}
