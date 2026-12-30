namespace MultifariousInstaller.Tests;

/// <summary>The sections, their parameters and flags (TDD 4.2).</summary>
public class SectionTests
{
    [Fact]
    public void Languages_AreRead()
    {
        var script = TestScript.Model("""
            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"
            Name: "de"; MessagesFile: "compiler:Languages\German.isl"
            """);

        Assert.Equal(["en", "de"], script.Languages.Select(language => language.Name));
        Assert.Equal(@"compiler:Languages\German.isl", script.Languages[1].MessagesFile);
    }

    [Fact]
    public void CustomMessages_AreRead_ForEveryLanguageAndForOne()
    {
        var script = TestScript.Model("""
            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"
            [CustomMessages]
            NoteType=Sample Notes note
            en.Greeting=Hello, %1 = you
            """);

        Assert.Equal(new CustomMessageEntry(new Origin(TestScript.Main, 4), null, "NoteType", "Sample Notes note"), script.CustomMessages[0]);
        Assert.Equal("en", script.CustomMessages[1].Language);
        Assert.Equal("Greeting", script.CustomMessages[1].Name);
        Assert.Equal("Hello, %1 = you", script.CustomMessages[1].Text);
    }

    [Fact]
    public void Tasks_AreRead()
    {
        var script = TestScript.Model("""
            [Tasks]
            Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
            Name: "startup"; Description: "Start with Windows"; Flags: unchecked
            """);

        Assert.Equal(new TaskEntry(new Origin(TestScript.Main, 2), "desktopicon", "{cm:CreateDesktopIcon}", "{cm:AdditionalIcons}", false),
            script.Tasks[0]);
        Assert.True(script.Tasks[1].Unchecked);
        Assert.Null(script.Tasks[1].GroupDescription);
    }

    [Fact]
    public void Files_AreRead()
    {
        var script = TestScript.Model("""
            [Files]
            Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
            Source: "icon.ico"; DestDir: "{app}"
            """);

        Assert.Equal(@"publish\*", script.Files[0].Source);
        Assert.Equal("{app}", script.Files[0].DestDir);
        Assert.Equal(FileFlags.IgnoreVersion | FileFlags.RecurseSubdirs | FileFlags.CreateAllSubdirs, script.Files[0].Flags);
        Assert.Equal(FileFlags.None, script.Files[1].Flags);
    }

    [Fact]
    public void Icons_AreRead()
    {
        var script = TestScript.Model("""
            [Tasks]
            Name: "desktopicon"; Description: "Desktop"
            [Icons]
            Name: "{group}\Sample Notes"; Filename: "{app}\Notes.exe"; WorkingDir: "{app}"; IconFilename: "{app}\icon.ico"; Parameters: "--open"; Comment: "Take notes"; Tasks: desktopicon
            Name: "{group}\Uninstall"; Filename: "{uninstallexe}"
            """);

        var icon = script.Icons[0];
        Assert.Equal(@"{group}\Sample Notes", icon.Name);
        Assert.Equal(@"{app}\Notes.exe", icon.Filename);
        Assert.Equal("{app}", icon.WorkingDir);
        Assert.Equal(@"{app}\icon.ico", icon.IconFilename);
        Assert.Equal("--open", icon.Parameters);
        Assert.Equal("Take notes", icon.Comment);
        Assert.Equal(new ConditionName("desktopicon"), icon.Tasks);
        Assert.Null(script.Icons[1].Tasks);
        Assert.Null(script.Icons[1].WorkingDir);
    }

    [Fact]
    public void Registry_IsRead()
    {
        var script = TestScript.Model("""
            [Tasks]
            Name: "open"; Description: "Open notes"
            [Registry]
            Root: HKCU; Subkey: "Software\Classes\.note"; ValueType: string; ValueName: ""; ValueData: "Sample.note"; Flags: uninsdeletevalue; Tasks: open
            Root: hklm; Subkey: "Software\Classes\.note\OpenWithProgids"; ValueType: none; ValueName: "Sample.note"; Flags: uninsdeletekey uninsdeletekeyifempty
            Root: HKCU; Subkey: "Software\Example Works"
            """);

        var first = script.Registry[0];
        Assert.Equal(RegistryRoot.Hkcu, first.Root);
        Assert.Equal(@"Software\Classes\.note", first.Subkey);
        Assert.Equal(RegistryValueType.String, first.ValueType);
        Assert.Equal("", first.ValueName);
        Assert.Equal("Sample.note", first.ValueData);
        Assert.Equal(RegistryFlags.UninsDeleteValue, first.Flags);
        Assert.Equal(new ConditionName("open"), first.Tasks);

        Assert.Equal(RegistryRoot.Hklm, script.Registry[1].Root);
        Assert.Equal(RegistryValueType.None, script.Registry[1].ValueType);
        Assert.Equal(RegistryFlags.UninsDeleteKey | RegistryFlags.UninsDeleteKeyIfEmpty, script.Registry[1].Flags);

        // A key alone: no value's name, and the type Inno Setup takes when none is given.
        Assert.Null(script.Registry[2].ValueName);
        Assert.Equal(RegistryValueType.None, script.Registry[2].ValueType);
    }

    [Fact]
    public void Run_IsRead()
    {
        var script = TestScript.Model("""
            [Run]
            Filename: "{app}\Notes.exe"; Description: "Launch Sample Notes"; Flags: nowait postinstall skipifsilent; Check: not WasRunning
            Filename: "{app}\Notes.exe"; Flags: nowait
            """);

        Assert.Equal(@"{app}\Notes.exe", script.Run[0].Filename);
        Assert.Equal("Launch Sample Notes", script.Run[0].Description);
        Assert.Equal(RunFlags.NoWait | RunFlags.PostInstall | RunFlags.SkipIfSilent, script.Run[0].Flags);
        Assert.Equal(new ConditionNot(new ConditionName("WasRunning")), script.Run[0].Check);
        Assert.Equal(RunFlags.NoWait, script.Run[1].Flags);
        Assert.Null(script.Run[1].Check);
    }

    [Fact]
    public void InstallDelete_AndUninstallDelete_AreRead()
    {
        var script = TestScript.Model("""
            [InstallDelete]
            Type: files; Name: "{app}\old.exe"
            Type: filesandordirs; Name: "{app}\cache"
            [UninstallDelete]
            Type: dirifempty; Name: "{app}"
            """);

        Assert.Equal([DeleteType.Files, DeleteType.FilesAndOrDirs], script.InstallDelete.Select(entry => entry.Type));
        Assert.Equal(new DeleteEntry(new Origin(TestScript.Main, 5), DeleteType.DirIfEmpty, "{app}"), Assert.Single(script.UninstallDelete));
    }

    [Fact]
    public void Code_IsKeptAsWritten_WithItsLineNumbers()
    {
        var script = TestScript.Model("""
            [Setup]
            AppName=Sample Notes

            [Code]
            // Asked by [Run].
            function IsSilent: Boolean;
            begin
              ; Result := WizardSilent;
            end;

            [Files]
            Source: "a.txt"; DestDir: "{app}"
            """);

        Assert.Equal(new SourceLine(new Origin(TestScript.Main, 5), "// Asked by [Run]."), script.Code[0]);
        Assert.Equal(new SourceLine(new Origin(TestScript.Main, 8), "  ; Result := WizardSilent;"), script.Code[3]);
        Assert.Equal("end;", script.Code[4].Text);
        Assert.Equal(6, script.Code.Count);
        Assert.Single(script.Files);
    }

    [Fact]
    public void ASection_CanComeMoreThanOnce_AndItsNameInAnyCase()
    {
        var script = TestScript.Model("""
            [FILES]
            Source: "a.txt"; DestDir: "{app}"
            [Icons]
            Name: "{group}\A"; Filename: "{app}\a.txt"
            [files]
            Source: "b.txt"; DestDir: "{app}"
            """);

        Assert.Equal(["a.txt", "b.txt"], script.Files.Select(entry => entry.Source));
    }

    [Fact]
    public void AValueInQuotes_KeepsSemicolonsAndSpaces_AndADoubledQuoteIsOne()
    {
        var script = TestScript.Model(""""
            [Registry]
            Root: HKCU; Subkey: "Software\Sample"; ValueType: string; ValueName: " a; b "; ValueData: """{app}\Notes.exe"" ""%1"""
            """");

        Assert.Equal(" a; b ", script.Registry[0].ValueName);
        Assert.Equal("\"{app}\\Notes.exe\" \"%1\"", script.Registry[0].ValueData);
    }

    [Fact]
    public void AValueWithoutQuotes_LosesTheSpacesRoundIt_AndParametersCanBeInAnyOrder()
    {
        var script = TestScript.Model("""
            [Files]
              DestDir:   {app}\data  ;Flags:ignoreversion;   Source: C:\files\a.txt ;
            """);

        Assert.Equal(@"{app}\data", script.Files[0].DestDir);
        Assert.Equal(@"C:\files\a.txt", script.Files[0].Source);
        Assert.Equal(FileFlags.IgnoreVersion, script.Files[0].Flags);
    }

    [Theory]
    [InlineData("Types")]
    [InlineData("Components")]
    [InlineData("Dirs")]
    [InlineData("INI")]
    [InlineData("Messages")]
    [InlineData("LangOptions")]
    [InlineData("UninstallRun")]
    [InlineData("Whatever")]
    public void ASectionThatIsNotSupported_IsOneError_WhateverIsInIt(string section)
    {
        var error = TestScript.Error($"""
            [Setup]
            AppName=Sample Notes
            [{section}]
            Name: "full"; Description: "Everything"
            Nonsense
            [Files]
            Source: "a.txt"; DestDir: "{"{app}"}"
            """);

        Assert.Equal("MI201", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 3), error.Origin);
        Assert.Contains($"[{section}]", error.Message);
    }

    [Theory]
    [InlineData("[Files]", "Source: \"a\"; DestDir: \"{app}\"; Excludes: \"*.pdb\"", "Excludes")]
    [InlineData("[Files]", "Source: \"a\"; DestDir: \"{app}\"; Tasks: desktopicon", "Tasks")]
    [InlineData("[Icons]", "Name: \"{group}\\A\"; Filename: \"{app}\\a\"; HotKey: \"ctrl+a\"", "HotKey")]
    [InlineData("[Run]", "Filename: \"{app}\\a\"; Parameters: \"/x\"", "Parameters")]
    [InlineData("[Registry]", "Root: HKCU; Subkey: \"S\"; Permissions: users-modify", "Permissions")]
    [InlineData("[Tasks]", "Name: \"a\"; Description: \"A\"; Components: main", "Components")]
    [InlineData("[Languages]", "Name: \"en\"; MessagesFile: \"compiler:Default.isl\"; LicenseFile: \"l.txt\"", "LicenseFile")]
    [InlineData("[InstallDelete]", "Type: files; Name: \"{app}\\a\"; Tasks: a", "Tasks")]
    public void AParameterTheSectionDoesNotHave_IsAnError(string section, string line, string parameter)
    {
        var error = TestScript.Error(section + "\n" + line + "\n");

        Assert.Equal("MI206", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
        Assert.Contains($"'{parameter}'", error.Message);
    }

    [Theory]
    [InlineData("[Files]", "Source: \"a\"; DestDir: \"{app}\"; Flags: ignoreversion onlyifdoesntexist", "onlyifdoesntexist")]
    [InlineData("[Registry]", "Root: HKCU; Subkey: \"S\"; Flags: createvalueifdoesntexist", "createvalueifdoesntexist")]
    [InlineData("[Run]", "Filename: \"{app}\\a\"; Flags: runhidden", "runhidden")]
    [InlineData("[Tasks]", "Name: \"a\"; Description: \"A\"; Flags: exclusive", "exclusive")]
    public void AFlagThatIsNotSupported_IsAnError(string section, string line, string flag)
    {
        var error = TestScript.Error(section + "\n" + line + "\n");

        Assert.Equal("MI209", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
        Assert.Contains($"'{flag}'", error.Message);
    }

    [Theory]
    [InlineData("[Registry]", "Root: HKCU; Subkey: \"S\"; ValueType: dword; ValueName: \"n\"; ValueData: \"1\"", "dword")]
    [InlineData("[Registry]", "Root: HKCR; Subkey: \".note\"", "HKCR")]
    [InlineData("[InstallDelete]", "Type: everything; Name: \"{app}\"", "everything")]
    public void AValueThatIsNotOneOfAParametersWords_IsAnError(string section, string line, string value)
    {
        var error = TestScript.Error(section + "\n" + line + "\n");

        Assert.Equal("MI210", error.Id);
        Assert.Contains($"'{value}'", error.Message);
    }

    [Theory]
    [InlineData("[Files]", "Source: \"a\"", "DestDir")]
    [InlineData("[Files]", "DestDir: \"{app}\"", "Source")]
    [InlineData("[Icons]", "Name: \"{group}\\A\"", "Filename")]
    [InlineData("[Tasks]", "Name: \"a\"", "Description")]
    [InlineData("[Registry]", "Subkey: \"S\"", "Root")]
    [InlineData("[Run]", "Description: \"Launch\"", "Filename")]
    [InlineData("[Languages]", "Name: \"en\"", "MessagesFile")]
    [InlineData("[UninstallDelete]", "Name: \"{app}\"", "Type")]
    public void AnEntryWithoutAParameterItNeeds_IsAnError(string section, string line, string parameter)
    {
        var error = TestScript.Error(section + "\n" + line + "\n");

        Assert.Equal("MI208", error.Id);
        Assert.Contains($"'{parameter}'", error.Message);
    }

    [Theory]
    [InlineData("Source \"a\"; DestDir: \"{app}\"", "MI203")]
    [InlineData("Source: \"a\"; DestDir", "MI203")]
    [InlineData("Source: \"a; DestDir: \"{app}", "MI205")]
    [InlineData("Source: \"a\"; DestDir: \"{app}", "MI204")]
    [InlineData("Source: \"a\" b; DestDir: \"{app}\"", "MI205")]
    [InlineData("Source: \"a\"; DestDir: \"{app}\"; Source: \"b\"", "MI207")]
    public void AnEntryThatCannotBeRead_IsAnError(string line, string id)
    {
        var error = TestScript.Error("[Files]\n" + line + "\n");

        Assert.Equal(id, error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
    }

    [Fact]
    public void TextBeforeTheFirstSection_IsOneError()
    {
        var error = TestScript.Error("""
            ; A comment is fine here.

            AppName=Sample Notes
            AppVersion=1.0
            [Setup]
            AppName=Sample Notes
            """);

        Assert.Equal("MI202", error.Id);
        Assert.Equal(3, error.Origin.Line);
    }

    [Theory]
    [InlineData("Name=")]
    [InlineData("=text")]
    [InlineData("two words=text")]
    [InlineData("en.=text")]
    [InlineData("no equals sign")]
    public void ACustomMessageThatIsNotNameEqualsText_IsAnError(string line)
    {
        var result = TestScript.Read("[Languages]\nName: \"en\"; MessagesFile: \"compiler:Default.isl\"\n[CustomMessages]\n" + line + "\n");

        if (line == "Name=")
        {
            // A text can be empty.
            Assert.True(result.Succeeded);
            return;
        }

        Assert.Equal("MI211", Assert.Single(result.Errors).Id);
    }

    [Fact]
    public void ACustomMessageForALanguageThatIsNotInLanguages_IsAnError()
    {
        var error = TestScript.Error("""
            [CustomMessages]
            fr.Greeting=Bonjour
            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"
            """);

        Assert.Equal("MI212", error.Id);
        Assert.Equal(2, error.Origin.Line);
        Assert.Contains("'fr'", error.Message);
    }

    [Fact]
    public void ATaskThatIsNotInTasks_IsAnError_WhereverTasksComesInTheScript()
    {
        var result = TestScript.Read("""
            [Icons]
            Name: "{autodesktop}\A"; Filename: "{app}\a"; Tasks: DesktopIcon
            Name: "{userstartup}\A"; Filename: "{app}\a"; Tasks: startup or desktopicon
            [Registry]
            Root: HKCU; Subkey: "S"; Tasks: not associate
            [Tasks]
            Name: "desktopicon"; Description: "Desktop"
            """);

        Assert.Null(result.Script);
        Assert.Equal(["MI213", "MI213"], result.Errors.Select(error => error.Id));
        Assert.Equal([3, 5], result.Errors.Select(error => error.Origin.Line));
        Assert.Contains("'startup'", result.Errors[0].Message);
        Assert.Contains("'associate'", result.Errors[1].Message);
    }

    [Fact]
    public void EveryErrorInAScript_IsGiven_NotOnlyTheFirst()
    {
        var result = TestScript.Read("""
            [Setup]
            AppName=Sample Notes
            LicenseFile=licence.txt
            #pragma option -v+
            [Files]
            Source: "a"; DestDir: "{pf}"; Flags: ignoreversion sign
            [Dirs]
            Name: "{app}\data"
            [Run]
            Filename: "{app}\a"; Check: IsReady(1)
            """);

        Assert.Null(result.Script);
        Assert.False(result.Succeeded);
        Assert.Equal(["MI302", "MI101", "MI401", "MI209", "MI201", "MI502"], result.Errors.Select(error => error.Id));
        Assert.Equal([3, 4, 6, 6, 7, 10], result.Errors.Select(error => error.Origin.Line));
    }
}
