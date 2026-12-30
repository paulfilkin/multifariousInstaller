namespace MultifariousInstaller.Tests;

/// <summary>
/// A script's languages (TDD 4.5): which file each takes, the order the texts are laid over each other, the script's
/// own <c>[CustomMessages]</c>, and the check that every <c>{cm:Name}</c> has its message.
/// </summary>
public class LanguageTests
{
    private const string Dutch = """
        [LangOptions]
        LanguageName=Nederlands
        LanguageID=$0413

        [Messages]
        ButtonNext=&Volgende >

        [CustomMessages]
        StartProgram=%1 starten
        """;

    private const string TwoLanguages = TestLanguages.Setup + """
        [Languages]
        Name: "en"; MessagesFile: "compiler:Default.isl"
        Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

        """;

    private static readonly (string, string) DutchFile = (@"compiler:Languages\Dutch.isl", Dutch);

    // Which languages, and which files

    [Fact]
    public void AScriptWithNoLanguages_HasOne_NamedDefault_FromDefaultIsl()
    {
        var language = Assert.Single(TestLanguages.Languages(TestLanguages.Setup));

        Assert.Equal("default", language.Name);
        Assert.Equal("English", language.Options.Name);
        Assert.Equal(0x0409, language.Options.Id);
        Assert.Equal("&Next >", language.Messages["ButtonNext"]);
        Assert.Equal("Start %1", language.CustomMessages["StartProgram"]);
    }

    [Fact]
    public void Languages_AreInTheScriptsOrder_WithTheScriptsNames()
    {
        var languages = TestLanguages.Languages(TwoLanguages, DutchFile);

        Assert.Equal(["en", "nl"], languages.Select(language => language.Name));
        Assert.Equal(["English", "Nederlands"], languages.Select(language => language.Options.Name));
    }

    [Fact]
    public void Compiler_IsTheBundledFolder_WhateverItsCase()
    {
        var script = TestLanguages.Setup + """
            [Languages]
            Name: "nl"; MessagesFile: "COMPILER:Languages\Dutch.isl"
            """;

        var language = Assert.Single(TestLanguages.Languages(script, DutchFile));

        Assert.Equal("Nederlands", language.Options.Name);
    }

    [Fact]
    public void AnyOtherPath_IsRelativeToTheScriptsFolder()
    {
        var script = TestLanguages.Setup + """
            [Languages]
            Name: "nl"; MessagesFile: "Installer\Dutch.isl"
            Name: "up"; MessagesFile: "..\shared\Dutch.isl"
            """;

        var languages = TestLanguages.Languages(script, (@"Installer\Dutch.isl", Dutch), (@"..\shared\Dutch.isl", Dutch));

        Assert.All(languages, language => Assert.Equal("Nederlands", language.Options.Name));
    }

    [Fact]
    public void AFileNamedInAnIncludedFile_IsStillRelativeToTheScriptsFolder()
    {
        var script = TestLanguages.Setup + "#include \"Include\\Languages.iss\"\r\n";
        var included = "[Languages]\r\nName: \"nl\"; MessagesFile: \"Dutch.isl\"\r\n";

        var language = Assert.Single(TestLanguages.Languages(script, (@"Include\Languages.iss", included), ("Dutch.isl", Dutch)));

        Assert.Equal("Nederlands", language.Options.Name);
    }

    [Fact]
    public void TwoLanguagesCanTakeTheSameFile()
    {
        var script = TestLanguages.Setup + """
            [Languages]
            Name: "nl"; MessagesFile: "Dutch.isl"
            Name: "be"; MessagesFile: "Dutch.isl"

            [CustomMessages]
            be.StartProgram=%1 opstarten
            """;

        var languages = TestLanguages.Languages(script, ("Dutch.isl", Dutch));

        Assert.Equal("%1 starten", languages[0].CustomMessages["StartProgram"]);
        Assert.Equal("%1 opstarten", languages[1].CustomMessages["StartProgram"]);
    }

    [Fact]
    public void AFileThatIsNotThere_IsAnErrorOnTheLanguagesLine()
    {
        var error = TestLanguages.Error(TwoLanguages);

        Assert.Equal("MI601", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 6), error.Origin);
        Assert.Contains(@"compiler:Languages\Dutch.isl", error.Message);
    }

    [Fact]
    public void WithoutTheBundledDefaultIsl_NothingLoads()
    {
        var result = TestLanguages.LoadBytes(TwoLanguages, ("compiler:Default.isl", null));

        Assert.Null(result.Languages);
        var error = Assert.Single(result.Errors);
        Assert.Equal("MI602", error.Id);
        Assert.Equal(new Origin(TestLanguages.DefaultPath, 0), error.Origin);
    }

    [Fact]
    public void SeveralFilesForOneLanguage_AreNotSupported()
    {
        var script = TestLanguages.Setup + """
            [Languages]
            Name: "nl"; MessagesFile: "compiler:Default.isl,compiler:Languages\Dutch.isl"
            """;

        var error = TestLanguages.Error(script, DutchFile);

        Assert.Equal("MI603", error.Id);
        Assert.Equal(5, error.Origin.Line);
    }

    [Fact]
    public void ALanguageNamedTwice_IsAnError()
    {
        var script = TestLanguages.Setup + """
            [Languages]
            Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
            Name: "NL"; MessagesFile: "compiler:Default.isl"
            """;

        var error = TestLanguages.Error(script, DutchFile);

        Assert.Equal("MI612", error.Id);
        Assert.Equal(6, error.Origin.Line);
        Assert.Contains("line 5", error.Message);
    }

    // The order the texts are laid over each other

    [Fact]
    public void AMessageAFileLacks_IsDefaultIsls()
    {
        var dutch = TestLanguages.Languages(TwoLanguages, DutchFile)[1];

        Assert.Equal("&Volgende >", dutch.Messages["ButtonNext"]);
        Assert.Equal("Cancel", dutch.Messages["ButtonCancel"]);
        Assert.Equal("", dutch.Messages["Footer"]);
        Assert.Equal(5, dutch.Messages.Count);

        Assert.Equal("%1 starten", dutch.CustomMessages["StartProgram"]);
        Assert.Equal("Put a shortcut on the &desktop", dutch.CustomMessages["DesktopShortcut"]);
    }

    [Fact]
    public void AnOptionAFileLacks_IsDefaultIsls()
    {
        var file = "[LangOptions]\r\nLanguageName=Nederlands\r\n";
        var defaults = TestLanguages.Default.Replace("LanguageCodePage=0", "LanguageCodePage=0\r\nDialogFontName=Segoe UI\r\nRightToLeft=yes");

        var language = Assert.Single(TestLanguages.Languages(TestLanguages.OneLanguage, ("Own.isl", file), ("compiler:Default.isl", defaults)));

        Assert.Equal("Nederlands", language.Options.Name);
        Assert.Equal(0x0409, language.Options.Id);
        Assert.True(language.Options.RightToLeft);
        Assert.Equal("Segoe UI", language.Options.Fonts["DialogFontName"]);
    }

    [Fact]
    public void AMessageDefaultIslDoesNotHave_IsAnError_WithTheFilesLine()
    {
        var file = "[Messages]\r\nButtonNext=Verder\r\nButtonNxet=Verder\r\nButtonFuture=Later\r\n";

        var result = TestLanguages.Load(TestLanguages.OneLanguage, ("Own.isl", file));

        Assert.Null(result.Languages);
        Assert.Equal(["MI607", "MI607"], result.Errors.Select(error => error.Id));
        Assert.Equal([new Origin(TestScript.Full("Own.isl"), 3), new Origin(TestScript.Full("Own.isl"), 4)], result.Errors.Select(error => error.Origin));
        Assert.Contains("'ButtonNxet'", result.Errors[0].Message);
    }

    [Fact]
    public void ACustomMessageCanHaveAnyName()
    {
        var language = TestLanguages.FromFile("[CustomMessages]\r\nAnythingAtAll=Here\r\n");

        Assert.Equal("Here", language.CustomMessages["AnythingAtAll"]);
    }

    // The script's [CustomMessages]

    [Fact]
    public void TheScriptsTexts_AddToALanguages_AndReplaceThem()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            NoteType=Sample Notes note
            StartProgram=Open %1
            """;

        var languages = TestLanguages.Languages(script, DutchFile);

        Assert.All(languages, language => Assert.Equal("Sample Notes note", language.CustomMessages["NoteType"]));
        Assert.All(languages, language => Assert.Equal("Open %1", language.CustomMessages["StartProgram"]));
        Assert.All(languages, language => Assert.Equal("Put a shortcut on the &desktop", language.CustomMessages["DesktopShortcut"]));
    }

    [Fact]
    public void ATextForOneLanguage_IsThatLanguagesOnly()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            nl.NoteType=Sample Notes-notitie
            en.NoteType=Sample Notes note
            NL.StartProgram=%1 openen
            """;

        var languages = TestLanguages.Languages(script, DutchFile);

        Assert.Equal("Sample Notes note", languages[0].CustomMessages["NoteType"]);
        Assert.Equal("Start %1", languages[0].CustomMessages["StartProgram"]);
        Assert.Equal("Sample Notes-notitie", languages[1].CustomMessages["NoteType"]);
        Assert.Equal("%1 openen", languages[1].CustomMessages["StartProgram"]);
    }

    [Fact]
    public void ATextForOneLanguage_ReplacesTheOneForEveryLanguage_WhereverTheLinesAre()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            nl.NoteType=Sample Notes-notitie
            NoteType=Sample Notes note
            """;

        var languages = TestLanguages.Languages(script, DutchFile);

        Assert.Equal("Sample Notes note", languages[0].CustomMessages["NoteType"]);
        Assert.Equal("Sample Notes-notitie", languages[1].CustomMessages["NoteType"]);
    }

    [Fact]
    public void OfTwoTextsWithTheSameName_TheLaterOneIsKept()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            NoteType=First
            notetype=Second
            """;

        var languages = TestLanguages.Languages(script, DutchFile);

        Assert.All(languages, language => Assert.Equal("Second", language.CustomMessages["NoteType"]));
    }

    // {cm:Name}

    [Fact]
    public void ACustomMessageConstant_WithItsMessageInEveryLanguage_IsAccepted()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            en.NoteType=Sample Notes note
            nl.NoteType=Sample Notes-notitie

            [Tasks]
            Name: "desktop"; Description: "{cm:desktopshortcut}"; GroupDescription: "{cm:NoteType}"

            [Run]
            Filename: "{app}\SampleNotes.exe"; Description: "{cm:StartProgram,Sample Notes}"; Flags: postinstall
            """;

        var languages = TestLanguages.Languages(script, DutchFile);

        Assert.Equal("Sample Notes starten", languages[1].CustomMessage("StartProgram", "Sample Notes"));
    }

    [Fact]
    public void ACustomMessageConstant_WithNoMessage_IsAnErrorOnItsLine()
    {
        var script = TwoLanguages + """
            [Tasks]
            Name: "desktop"; Description: "{cm:DesktopShortcut}"
            Name: "other"; Description: "{cm:NoSuchText}"
            """;

        var error = TestLanguages.Error(script, DutchFile);

        Assert.Equal("MI611", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 9), error.Origin);
        Assert.Contains("'en', 'nl'", error.Message);
        Assert.Contains("'NoSuchText'", error.Message);
    }

    [Fact]
    public void ACustomMessageConstant_WithItsMessageInOneLanguageOnly_NamesTheLanguageWithout()
    {
        var script = TwoLanguages + """
            [CustomMessages]
            nl.NoteType=Sample Notes-notitie

            [Registry]
            Root: HKCU; Subkey: "Software\Classes\SampleNotes.note"; ValueType: string; ValueData: "{cm:NoteType}"
            """;

        var error = TestLanguages.Error(script, DutchFile);

        Assert.Equal("MI611", error.Id);
        Assert.Equal(11, error.Origin.Line);
        Assert.Contains("the language 'en'", error.Message);
        Assert.DoesNotContain("'nl'", error.Message);
    }

    [Fact]
    public void ACustomMessageConstant_InsideAnother_AndInADirective_IsChecked()
    {
        var script = """
            [Setup]
            AppName=Sample Notes
            AppVersion=1.2.3
            DefaultGroupName={cm:GroupName}

            [Run]
            Filename: "{app}\SampleNotes.exe"; Description: "{cm:StartProgram,{cm:Inner}}"; Flags: postinstall
            """;

        var result = TestLanguages.Load(script);

        Assert.Null(result.Languages);
        Assert.Equal(["MI611", "MI611"], result.Errors.Select(error => error.Id));
        Assert.Equal([4, 7], result.Errors.Select(error => error.Origin.Line));
        Assert.Contains("the language 'default'", result.Errors[0].Message);
        Assert.Contains("'Inner'", result.Errors[1].Message);
    }

    [Fact]
    public void TheModel_HasEachUseOfACustomMessage_WithItsLine()
    {
        var script = TestScript.Model(TestLanguages.Setup + """
            [Tasks]
            Name: "desktop"; Description: "{cm:DesktopShortcut}"; GroupDescription: "{CM: Group ,{cm:Inner}}"
            """);

        Assert.Equal(["DesktopShortcut", "Group", "Inner"], script.CustomMessageUses.Select(use => use.Name));
        Assert.All(script.CustomMessageUses, use => Assert.Equal(new Origin(TestScript.Main, 5), use.Origin));
    }

    // Texts

    [Theory]
    [InlineData("Start %1", "Start Sample Notes")]
    [InlineData("%2 before %1, and %1 again", "Second before Sample Notes, and Sample Notes again")]
    [InlineData("One%nTwo%n%nThree", "One\r\nTwo\r\n\r\nThree")]
    [InlineData("Save 10%% today", "Save 10% today")]
    [InlineData("%%1 and %%n", "%1 and %n")]
    [InlineData("%3 is not given", "%3 is not given")]
    [InlineData("100% of %0, %x and a last %", "100% of %0, %x and a last %")]
    [InlineData("", "")]
    public void AText_HasItsArgumentsPutIn(string text, string expected)
    {
        Assert.Equal(expected, Language.Format(text, "Sample Notes", "Second"));
    }

    [Fact]
    public void AnArgumentIsNotReadAgain()
    {
        Assert.Equal("Start %2 and %n", Language.Format("Start %1", "%2 and %n", "Second"));
    }

    [Fact]
    public void AMessage_IsGivenWithItsArguments()
    {
        var language = Assert.Single(TestLanguages.Languages(TestLanguages.Setup));

        Assert.Equal("The installation is not finished.\r\n\r\nLeave it now?", language.Message("LeaveQuestion"));
        Assert.Equal(@"Installing Sample Notes into C:\Programs", language.Message("Installing", "Sample Notes", @"C:\Programs"));
        Assert.Equal("Start Sample Notes", language.CustomMessage("startprogram", "Sample Notes"));
        Assert.Throws<InvalidOperationException>(() => language.Message("NoSuchMessage"));
        Assert.Throws<InvalidOperationException>(() => language.CustomMessage("NoSuchText"));
    }

    [Fact]
    public void ALanguage_GivesAConstantItsText()
    {
        var script = TwoLanguages + """
            [Run]
            Filename: "{app}\SampleNotes.exe"; Description: "{cm:StartProgram,Sample Notes}"; Flags: postinstall
            """;
        var model = TestScript.Model(script);
        var dutch = TestLanguages.Languages(script, DutchFile)[1];

        var text = Constants.Expand(model.Run[0].Description!, new LanguageValues(dutch));

        Assert.Equal("Sample Notes starten", text);
    }

    /// <summary>Constants as setup will give them once it has a language: the custom messages come from it.</summary>
    private sealed class LanguageValues(Language language) : IConstantValues
    {
        public string? Value(string name) => null;

        public string CustomMessage(string name, IReadOnlyList<string> arguments) => language.CustomMessage(name, arguments);

        public string? Parameter(string name) => null;
    }
}
