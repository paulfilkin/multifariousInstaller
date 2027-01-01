namespace MultifariousInstaller.Tests;

/// <summary>
/// The sample scripts in <c>Scripts\</c>, read from disk: together they have every feature the reader supports
/// (TDD 4.1 to 4.4), and the tests here fail when a feature is added without a sample.
/// </summary>
public class SampleScriptTests
{
    private static readonly string[] Samples = ["Minimal.iss", "Preprocessor.iss", "Directives.iss", "Constants.iss", "Everything.iss", "Messages.iss", "Compile.iss", "Install.iss", "Wizard.iss", "Code.iss", "AllUsers.iss", "InstallMode.iss"];

    private static ScriptModel Read(string name, IReadOnlyDictionary<string, string>? defines = null)
    {
        var result = ScriptReader.Read(Path.Combine(TestScript.Samples, name), defines);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Script!;
    }

    [Fact]
    public void EverySampleScript_IsInTheList()
    {
        var onDisk = Directory.GetFiles(TestScript.Samples, "*.iss").Select(Path.GetFileName).Order();

        Assert.Equal(Samples.Order(), onDisk);
    }

    [Theory]
    [InlineData("Minimal.iss")]
    [InlineData("Preprocessor.iss")]
    [InlineData("Directives.iss")]
    [InlineData("Constants.iss")]
    [InlineData("Everything.iss")]
    [InlineData("Messages.iss")]
    [InlineData("Compile.iss")]
    [InlineData("Install.iss")]
    [InlineData("Wizard.iss")]
    [InlineData("Code.iss")]
    [InlineData("AllUsers.iss")]
    [InlineData("InstallMode.iss")]
    public void ASampleScript_IsRead(string name)
    {
        var script = Read(name);

        Assert.Equal(Path.Combine(TestScript.Samples, name), script.File);
        Assert.Equal(TestScript.Samples, script.Folder);
        Assert.Equal("Sample Notes", script.Directive("AppName"));
    }

    [Theory]
    [InlineData("Minimal.iss", 1)]
    [InlineData("Preprocessor.iss", 1)]
    [InlineData("Directives.iss", 1)]
    [InlineData("Constants.iss", 1)]
    [InlineData("Everything.iss", 2)]
    [InlineData("Messages.iss", 4)]
    [InlineData("Compile.iss", 2)]
    [InlineData("Install.iss", 2)]
    [InlineData("Wizard.iss", 3)]
    [InlineData("Code.iss", 1)]
    [InlineData("AllUsers.iss", 2)]
    [InlineData("InstallMode.iss", 3)]
    public void ASampleScriptsLanguages_Load_FromTheBundledFiles(string name, int count)
    {
        var result = SetupLanguages.Load(Read(name), TestLanguages.Bundled);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal(count, result.Languages!.Count);
    }

    [Fact]
    public void Messages_HasALanguageFromEachPlace_AndTheScriptsTextsInBothForms()
    {
        var languages = SetupLanguages.Load(Read("Messages.iss"), TestLanguages.Bundled).Languages!;
        var (english, dutch, hebrew, sample) = (languages[0], languages[1], languages[2], languages[3]);

        Assert.Equal(["en", "nl", "he", "sample"], languages.Select(language => language.Name));
        Assert.Equal(["English", "Nederlands", "עִבְרִית", "Sample (échantillon)"], languages.Select(language => language.Options.Name));
        Assert.Equal([false, false, true, false], languages.Select(language => language.Options.RightToLeft));

        // The script's own file: every [LangOptions] entry, and Default.isl's text where it has none.
        Assert.Equal(0x0809, sample.Options.Id);
        Assert.Equal(1252, sample.Options.CodePage);
        Assert.Equal(["DialogFontBaseScaleHeight", "DialogFontBaseScaleWidth", "DialogFontName", "DialogFontSize", "WelcomeFontName", "WelcomeFontSize"],
            sample.Options.Fonts.Keys.Order());
        Assert.Equal("&Onwards >", sample.Message("ButtonNext"));
        Assert.Equal(english.Message("ButtonBack"), sample.Message("ButtonBack"));
        Assert.Equal("Set-up has not finished.\r\n\r\nLeave it now?", sample.Message("ExitSetupMessage"));
        Assert.Equal("Start Sample Notes now", sample.CustomMessage("LaunchProgram", "Sample Notes"));
        Assert.True(sample.CustomMessages.ContainsKey("SampleOnly"));
        Assert.False(english.CustomMessages.ContainsKey("SampleOnly"));

        // A translation that lacks a message has Default.isl's.
        Assert.Equal(english.Messages["HelpTextNote"], dutch.Messages["HelpTextNote"]);
        Assert.NotEqual(english.Message("ButtonNext"), dutch.Message("ButtonNext"));

        // The script's texts: for every language, for one, and over a text of the message files.
        Assert.All(languages, language => Assert.Equal("Sample Notes", language.CustomMessage("GroupName")));
        Assert.Equal("Sample Notes note", english.CustomMessage("NoteType"));
        Assert.Equal("Sample Notes-notitie", dutch.CustomMessage("NoteType"));
        Assert.Equal("Open .note files with Sample Notes,\r\nand list .note files in Sample Notes", hebrew.CustomMessage("OpenWith", ".note", "Sample Notes"));
        Assert.Equal("Sample Notes opens .note files", sample.CustomMessage("OpenWith", ".note", "Sample Notes"));
        Assert.Equal("Half the size: 50% smaller", english.CustomMessage("Saving"));
        Assert.Equal("Put Sample Notes on the &desktop", dutch.CustomMessage("CreateDesktopIcon"));
        Assert.Equal("Desktop shortcut, please", sample.CustomMessage("CreateDesktopIcon"));
    }

    [Fact]
    public void Preprocessor_HasEveryFormOfLine()
    {
        var script = Read("Preprocessor.iss");

        Assert.Equal("Sample Notes", script.Directive("AppName"));
        Assert.Equal("1.2.3", script.Directive("AppVersion"));
        Assert.Equal("Sample Notes 1.2.3", script.Directive("AppVerName"));
        Assert.Equal("Example Works", script.Directive("AppPublisher"));
        Assert.Equal("https://example.com/", script.Directive("AppPublisherURL"));
        Assert.Equal("Sample NotesSetup-1.2.3", script.Directive("OutputBaseFilename"));
        Assert.Equal("{cm:LaunchProgram,Sample Notes}", script.Run[0].Description);
    }

    [Fact]
    public void Preprocessor_TakesANameFromTheCommandLine()
    {
        var script = Read("Preprocessor.iss", new Dictionary<string, string> { ["AppVersion"] = "2.0.0" });

        Assert.Equal("2.0.0", script.Directive("AppVersion"));
        Assert.Equal("Sample NotesSetup-2.0.0", script.Directive("OutputBaseFilename"));
    }

    [Fact]
    public void Directives_HasEveryDirective()
    {
        var script = Read("Directives.iss");

        Assert.Equal(SetupDirectives.Names.Order(StringComparer.OrdinalIgnoreCase), script.Setup.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(37, script.Setup.Count);
    }

    [Fact]
    public void Constants_HasEveryConstant()
    {
        var script = Read("Constants.iss");
        var texts = script.InstallDelete.Select(entry => entry.Name)
            .Concat(script.Icons.Select(icon => icon.Filename))
            .ToList();

        Assert.All(Constants.Names, name => Assert.Contains(texts, text => text.StartsWith("{" + name + "}")));
        Assert.Contains("{cm:", script.Run[0].Description);
        Assert.Contains("{param:", script.Directive("DefaultDirName"));
        Assert.Contains("{{", script.Directive("AppId"));

        // A constant inside another, and a brace inside that.
        var values = new TestValues();
        Assert.Equal(@"<Made:C:\Programs\Sample Notes|{standard>", Constants.Expand(script.Run[1].Description!, values));
    }

    [Fact]
    public void Everything_HasEverySection_Parameter_AndFlag()
    {
        var script = Read("Everything.iss");

        Assert.Equal("Sample Notes", script.Directive("AppName"));
        Assert.Equal("1.2.3.0", script.Directive("VersionInfoVersion"));

        Assert.Equal(["en", "de"], script.Languages.Select(language => language.Name));
        Assert.Contains(script.CustomMessages, message => message.Language is null);
        Assert.Contains(script.CustomMessages, message => message is { Language: "de", Text: ".note-Dateien mit Sample Notes öffnen" });

        Assert.Contains(script.Tasks, task => task.Unchecked);
        Assert.Contains(script.Tasks, task => task.GroupDescription is not null);

        Assert.Equal(FileFlags.IgnoreVersion | FileFlags.RecurseSubdirs | FileFlags.CreateAllSubdirs,
            script.Files.Aggregate(FileFlags.None, (all, file) => all | file.Flags));

        Assert.Equal([DeleteType.Files, DeleteType.FilesAndOrDirs, DeleteType.DirIfEmpty], script.InstallDelete.Select(entry => entry.Type));
        Assert.Single(script.UninstallDelete);

        var icon = script.Icons[0];
        Assert.NotNull(icon.WorkingDir);
        Assert.NotNull(icon.IconFilename);
        Assert.Equal("--open \"last note\"", icon.Parameters);
        Assert.NotNull(icon.Comment);
        Assert.Contains(script.Icons, entry => entry.Tasks is ConditionName);
        Assert.Contains(script.Icons, entry => entry.Tasks is ConditionAnd { Right: ConditionNot });
        Assert.Contains(script.Icons, entry => entry.Tasks is ConditionOr);

        Assert.Equal([RegistryRoot.Hkcu, RegistryRoot.Hklm], script.Registry.Select(entry => entry.Root).Distinct());
        Assert.Equal([RegistryValueType.String, RegistryValueType.None], script.Registry.Select(entry => entry.ValueType).Distinct());
        Assert.Equal(RegistryFlags.UninsDeleteKey | RegistryFlags.UninsDeleteKeyIfEmpty | RegistryFlags.UninsDeleteValue,
            script.Registry.Aggregate(RegistryFlags.None, (all, entry) => all | entry.Flags));
        Assert.Contains(script.Registry, entry => entry.ValueName is null);
        Assert.Contains(script.Registry, entry => entry.ValueName == "");
        Assert.Contains(script.Registry, entry => entry.ValueData == "\"{app}\\SampleNotes.exe\" \"%1\"");
        Assert.Contains(script.Registry, entry => entry.Tasks is not null);

        Assert.Equal(RunFlags.NoWait | RunFlags.PostInstall | RunFlags.SkipIfSilent, script.Run[0].Flags);
        Assert.Equal("{cm:LaunchProgram,Sample Notes}", script.Run[0].Description);
        Assert.Equal(new ConditionNot(new ConditionName("WasRunning")), script.Run[0].Check);
        Assert.Equal(new ConditionAnd(new ConditionName("WasRunning"), new ConditionName("IsSilent")), script.Run[1].Check);

        Assert.Contains(script.Code, line => line.Text == "function WasRunning: Boolean;");
    }

    [Fact]
    public void Everything_KeepsWhereEachLineWasWritten()
    {
        var script = Read("Everything.iss");
        var main = Path.Combine(TestScript.Samples, "Everything.iss");
        var included = Path.Combine(TestScript.Samples, "Include", "Languages.iss");

        Assert.All(script.Languages, language => Assert.Equal(included, language.Origin.File));
        Assert.Equal(5, script.Languages[0].Origin.Line);
        Assert.All(script.CustomMessages, message => Assert.Equal(included, message.Origin.File));
        Assert.All(script.Tasks, task => Assert.Equal(main, task.Origin.File));

        // [Code]'s lines are the file's, so an error from the interpreter can name its line.
        var lines = File.ReadAllLines(main);
        Assert.All(script.Code, line => Assert.Equal(lines[line.Origin.Line - 1], line.Text));
    }
}
