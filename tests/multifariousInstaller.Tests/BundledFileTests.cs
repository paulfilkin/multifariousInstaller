using System.Security.Cryptography;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Inno Setup's message files as they are bundled (TDD 11), read from beside the tests, where the build copies them:
/// every file is there and is byte for byte the one that was brought in, and every one reads.
/// </summary>
public class BundledFileTests
{
    private static readonly string Folder = TestLanguages.Bundled;

    /// <summary>The translations' names without <c>.isl</c>, from the folder.</summary>
    private static string[] Names =>
        [.. Directory.GetFiles(Path.Combine(Folder, "Languages"), "*.isl").Select(file => Path.GetFileNameWithoutExtension(file)!).Order()];

    public static TheoryData<string> Translations() => [.. Names];

    private static Language Load(string messagesFile)
    {
        var script = TestScript.Model(TestLanguages.Setup + $"[Languages]\r\nName: \"it\"; MessagesFile: \"{messagesFile}\"\r\n");
        var result = SetupLanguages.Load(script, Folder);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return Assert.Single(result.Languages!);
    }

    private static Language Translation(string name) => Load($@"compiler:Languages\{name}.isl");

    [Fact]
    public void TheFiles_AreTheOnesBroughtIn_ByteForByte()
    {
        // BundledFiles.sha256 was written when the files were brought in: each file's SHA-256, then its path.
        var recorded = File.ReadAllLines(Path.Combine(Folder, "BundledFiles.sha256"))
            .Where(line => line.Trim().Length > 0)
            .Select(line => line.Split("  ", 2))
            .ToDictionary(parts => parts[1].Trim(), parts => parts[0].Trim(), StringComparer.OrdinalIgnoreCase);

        var found = Directory.GetFiles(Path.Combine(Folder, "Languages"))
            .Append(Path.Combine(Folder, SetupLanguages.DefaultFile))
            .ToDictionary(file => Path.GetRelativePath(Folder, file),
                file => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))), StringComparer.OrdinalIgnoreCase);

        Assert.Equal(recorded.Keys.Order(StringComparer.OrdinalIgnoreCase), found.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(recorded, file => Assert.True(file.Value == found[file.Key], $"{file.Key} is not the file that was brought in."));
    }

    [Fact]
    public void TheLicence_AndTheNotices_AreWithThem()
    {
        var licence = File.ReadAllText(Path.Combine(Folder, "Languages", "license.txt"));
        var notices = File.ReadAllText(Path.Combine(Folder, "ThirdPartyNotices.txt"));

        Assert.StartsWith("Inno Setup License", licence);
        Assert.Contains("Inno Setup 6.5.4", notices);
        Assert.Contains(@"Languages\license.txt", notices);
    }

    [Fact]
    public void ThereAre28Translations()
    {
        Assert.Equal(28, Names.Length);
    }

    [Fact]
    public void DefaultIsl_IsRead()
    {
        var english = Load("compiler:Default.isl");

        Assert.Equal("English", english.Options.Name);
        Assert.Equal(0x0409, english.Options.Id);
        Assert.False(english.Options.RightToLeft);
        Assert.Equal(281, english.Messages.Count);
        Assert.Equal(12, english.CustomMessages.Count);
        Assert.Equal("&Next >", english.Message("ButtonNext"));
        Assert.Equal("Launch Sample Notes", english.CustomMessage("LaunchProgram", "Sample Notes"));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void ATranslation_IsRead_AndHasEveryMessage(string name)
    {
        var english = Load("compiler:Default.isl");
        var language = Translation(name);

        Assert.NotEqual("", language.Options.Name);
        Assert.NotEqual(0, language.Options.Id);
        Assert.DoesNotContain('<', language.Options.Name);
        Assert.Equal(english.Messages.Keys.Order(), language.Messages.Keys.Order());
        Assert.Equal(english.CustomMessages.Keys.Order(), language.CustomMessages.Keys.Order());

        // Its own texts, not Default.isl's under another name.
        Assert.NotEqual(english.Message("WizardReady"), language.Message("WizardReady"));
    }

    [Fact]
    public void AMessageATranslationLacks_IsDefaultIsls()
    {
        // HelpTextNote is the one message some of the translations lack; Default.isl sets it to nothing.
        var english = Load("compiler:Default.isl");
        var lacking = Names
            .Where(name => !File.ReadAllText(Path.Combine(Folder, "Languages", name + ".isl")).Contains("\nHelpTextNote="))
            .ToList();

        Assert.NotEmpty(lacking);
        Assert.All(lacking, name => Assert.Equal(english.Messages["HelpTextNote"], Translation(name).Messages["HelpTextNote"]));
    }

    [Fact]
    public void TheRightToLeftLanguages_AreMarked()
    {
        var rightToLeft = Names.Where(name => Translation(name).Options.RightToLeft);

        Assert.Equal(["Arabic", "Hebrew"], rightToLeft);
    }

    [Theory]
    [InlineData("Czech", "Čeština", 0x0405)]
    [InlineData("Japanese", "日本語", 0x0411)]
    [InlineData("Turkish", "Türkçe", 0x041F)]
    [InlineData("Russian", "Русский", 0x0419)]
    [InlineData("Spanish", "Español", 0x0C0A)]
    public void ALanguagesName_AndId_AreRead(string file, string name, int id)
    {
        var language = Translation(file);

        Assert.Equal(name, language.Options.Name);
        Assert.Equal(id, language.Options.Id);
    }
}
