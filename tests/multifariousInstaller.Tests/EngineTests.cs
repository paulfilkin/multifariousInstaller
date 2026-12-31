using System.Buffers.Binary;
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

    /// <summary>
    /// <c>/CHECKPAGES</c> (TDD 9.2): the published engine makes the language dialog and every page of the wizard from
    /// the sample <c>Wizard.iss</c>, saves a picture of each, and lists each page's controls in the order Tab takes.
    /// Nothing is installed.  <c>MFI_PAGES</c> names a folder to keep the pictures, the lists and the installer in,
    /// for looking at; without it they go with the test's folder.
    /// </summary>
    [Theory]
    [InlineData("en", 100, false)]
    [InlineData("en", 150, false)]
    [InlineData("nl", 100, false)]
    [InlineData("ar", 100, true)]
    [InlineData("ar", 150, true)]
    public void ThePublishedEngine_MakesEveryPage_AndNamesEveryControl(string language, int scale, bool rightToLeft)
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        // The sample has no icon, which a repository can't hold: one is made, and a copy of the script names it.
        using var test = TestInstaller.Empty();
        test.CopySample("Wizard");
        test.WriteBytes(@"Wizard\Notes.ico", TestIcon.File(16, 32, 48));
        var script = test.Write("WizardIcon.iss",
            File.ReadAllText(test.Path("Wizard.iss")).Replace("[Setup]", "[Setup]\r\nSetupIconFile=Wizard\\Notes.ico"));
        var result = test.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        var keep = Environment.GetEnvironmentVariable("MFI_PAGES");
        var folder = string.IsNullOrWhiteSpace(keep) ? test.Path("Pages") : Path.Combine(keep, $"{language}-{scale}");
        if (!string.IsNullOrWhiteSpace(keep))
        {
            Directory.CreateDirectory(keep);
            File.Copy(result.Installer!, Path.Combine(keep, Path.GetFileName(result.Installer!)), overwrite: true);
        }

        Assert.Equal(0, Run(result.Installer!, $"/CHECKPAGES=\"{folder}\" /LANG={language} /CHECKSCALE={scale}"));

        // A picture of the language dialog and of each page, each as wide as the wizard at that scale and its frame.
        string[] pictures = ["00-language", "01-welcome", "02-selectdir", "03-selectprogramgroup", "04-selecttasks", "05-ready", "06-installing", "07-finished"];
        foreach (var picture in pictures)
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, picture + ".png"));
            Assert.Equal<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
            if (picture != "00-language") Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), 600 * scale / 100, 600 * scale / 100 + 60);
        }

        // Every control Tab stops at has a name for a screen reader.
        var list = File.ReadAllText(Path.Combine(folder, "pages.txt"));
        Assert.Contains("Controls a person can reach that have no name: 0", list);
        Assert.DoesNotContain("NO NAME", list);
        Assert.Contains($"Language: {language}" + (rightToLeft ? ", right to left" : ""), list);
        foreach (var picture in pictures) Assert.Contains($"== {picture}.png", list);

        // Each language is named in itself, whatever language the dialog is in.
        if (language != "en") return;

        // In English, the texts themselves: the header, a box named by the text before it, the tasks under their
        // groups, the Ready page's list, and the programs to start at the end.
        Assert.Contains("Window \"Setup - Sample Notes\"", list);
        Assert.Contains("Text          \"Select Destination Location\"", list);
        Assert.Contains("Box           \"To continue, click Next. If you would like to select a different folder, click Browse.\"  tab stop  holds \"", list);
        Assert.Contains("Button        \"Browse...\"  key R  tab stop", list);
        Assert.Contains("Tick box      \"Don't create a Start Menu folder\"  key D  not ticked  tab stop", list);
        Assert.Contains("Tick box      \"Create a desktop shortcut\"  key D  ticked  tab stop", list);
        Assert.Contains("Tick box      \"Start with Windows\"  key W  not ticked  tab stop", list);
        Assert.Contains("Button        \"Install\"  key I  tab stop", list);
        Assert.Contains("Progress bar  \"", list);
        Assert.Contains("Tick box      \"Open the notes now\"  ticked  tab stop", list);
        Assert.Contains("Tick box      \"Run charmap.exe\"  ticked  tab stop", list);
        Assert.Contains("Button        \"Finish\"  key F  tab stop", list);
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
    private static int Check(string program) => Run(program, "/CHECK");

    /// <summary>Runs a program with switches that show nothing, and gives its exit code.</summary>
    private static int Run(string program, string switches)
    {
        using var process = Process.Start(new ProcessStartInfo(program, switches) { UseShellExecute = false })!;
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), $"'{program} {switches}' did not end.");
        return process.ExitCode;
    }
}
