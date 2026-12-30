namespace MultifariousInstaller.Tests;

/// <summary>Constants (TDD 4.4): checked when a script is read, expanded when asked.</summary>
public class ConstantsTests
{
    [Fact]
    public void TheConstantsTheScriptsUse_AreSupported()
    {
        string[] used =
        [
            "app", "group", "sys", "uninstallexe", "userappdata", "userprograms", "userstartup", "commondesktop",
            "autopf", "autoprograms", "autodesktop", "localappdata", "tmp", "win", "commonpf", "userdesktop",
        ];

        Assert.All(used, name => Assert.Contains(name, Constants.Names));
    }

    [Fact]
    public void EverySupportedConstant_IsRead_InAnyCase()
    {
        foreach (var name in Constants.Names)
        {
            var result = TestScript.Read($"[InstallDelete]\nType: files; Name: \"{{{name.ToUpperInvariant()}}}\\old.txt\"\n");

            Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        }
    }

    [Theory]
    [InlineData("{foo}")]
    [InlineData("{pf}")]
    [InlineData("{dotnet40}")]
    [InlineData("{srcexe}")]
    [InlineData("{code:GetFolder}")]
    [InlineData("{code:GetFolder|data}")]
    [InlineData("{reg:HKCU\\Software\\Sample,Path|none}")]
    [InlineData("{ini:{win}\\sample.ini,Main,Path}")]
    [InlineData("{%USERNAME}")]
    [InlineData("{drive:{src}}")]
    [InlineData("{\\}")]
    [InlineData("{}")]
    public void AConstantThatIsNotSupported_IsAnError(string constant)
    {
        var error = TestScript.Error($"[Icons]\nName: \"{{group}}\\A\"; Filename: \"{constant}\\a.exe\"\n");

        Assert.Equal("MI401", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
        Assert.Contains(constant, error.Message);
    }

    [Theory]
    [InlineData("{app")]
    [InlineData("{param:Dir|{app}")]
    public void AConstantThatIsNotClosed_IsAnError(string text)
    {
        Assert.Equal("MI402", TestScript.Error($"[UninstallDelete]\nType: files; Name: \"{text}\"\n").Id);
    }

    [Theory]
    [InlineData("{cm:}")]
    [InlineData("{cm:,argument}")]
    [InlineData("{param:}")]
    [InlineData("{param:|default}")]
    public void ACustomMessageOrParameterWithoutAName_IsAnError(string text)
    {
        Assert.Equal("MI403", TestScript.Error($"[Tasks]\nName: \"a\"; Description: \"{text}\"\n").Id);
    }

    [Fact]
    public void AConstantInsideAnother_IsChecked()
    {
        var result = TestScript.Read("""
            [Icons]
            Name: "{group}\A"; Filename: "{param:Dir|{nowhere}}\a.exe"; Comment: "{cm:Made,{app},{elsewhere}}"
            """);

        Assert.Equal(["MI401", "MI401"], result.Errors.Select(error => error.Id));
        Assert.Contains("{nowhere}", result.Errors[0].Message);
        Assert.Contains("{elsewhere}", result.Errors[1].Message);
    }

    [Fact]
    public void Expand_PutsFoldersIn_AndMakesADoubledBraceOne()
    {
        var values = new TestValues();

        Assert.Equal(@"C:\Programs\Sample Notes\Notes.exe", Constants.Expand(@"{app}\Notes.exe", values));
        Assert.Equal(@"C:\Programs\Sample Notes\Notes.exe", Constants.Expand(@"{APP}\Notes.exe", values));
        Assert.Equal("{0B6E3C52} in C:\\Start Menu\\Sample Notes", Constants.Expand("{{0B6E3C52} in {group}", values));
        Assert.Equal("no constants", Constants.Expand("no constants", values));
    }

    [Fact]
    public void Expand_GivesOneBackslash_WhereAValueEndsWithOneAndOneFollows()
    {
        var values = new TestValues();

        Assert.Equal(@"C:\Notes", Constants.Expand(@"{sd}\Notes", values));
        Assert.Equal(@"C:\", Constants.Expand("{sd}", values));
    }

    [Fact]
    public void Expand_GivesCustomMessagesTheirArguments_Expanded()
    {
        var values = new TestValues();

        Assert.Equal("<CreateDesktopIcon>", Constants.Expand("{cm:CreateDesktopIcon}", values));
        Assert.Equal("<LaunchProgram:Sample Notes>", Constants.Expand("{cm:LaunchProgram,Sample Notes}", values));
        Assert.Equal(@"<Made:C:\Programs\Sample Notes|two>", Constants.Expand("{cm:Made,{app},two}", values));
    }

    [Fact]
    public void Expand_TakesAParameterFromTheCommandLine_OrItsDefault()
    {
        var values = new TestValues();

        Assert.Equal("no", Constants.Expand("{param:RELAUNCH|no}", values));
        Assert.Equal("", Constants.Expand("{param:RELAUNCH}", values));
        Assert.Equal(@"C:\Programs\Sample Notes\data", Constants.Expand(@"{param:Data|{app}\data}", values));
        Assert.Equal("a|b", Constants.Expand("{param:Choice|a|b}", values));

        values.Parameters["RELAUNCH"] = "yes";
        Assert.Equal("yes", Constants.Expand("{param:relaunch|no}", values));
    }

    [Fact]
    public void Expand_WithNoValueForAConstant_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Constants.Expand(@"{tmp}\a", new TestValues()));

        Assert.Contains("{tmp}", error.Message);
    }
}
