namespace MultifariousInstaller.Tests;

/// <summary>The preprocessor (TDD 4.1).</summary>
public class PreprocessorTests
{
    [Fact]
    public void Define_ReplacesTheNameAnywhereInALine()
    {
        var script = TestScript.Model("""
            #define AppName "Sample Notes"
            #define AppVersion "1.2.3"
            [Setup]
            AppName={#AppName}
            AppVerName={#AppName} {#AppVersion}
            VersionInfoVersion={#AppVersion}.0
            """);

        Assert.Equal("Sample Notes", script.Directive("AppName"));
        Assert.Equal("Sample Notes 1.2.3", script.Directive("AppVerName"));
        Assert.Equal("1.2.3.0", script.Directive("VersionInfoVersion"));
    }

    [Fact]
    public void Define_WithoutAValue_IsEmpty()
    {
        var script = TestScript.Model("""
            #define Suffix
            [Setup]
            AppName=Sample{#Suffix} Notes
            """);

        Assert.Equal("Sample Notes", script.Directive("AppName"));
    }

    [Fact]
    public void Define_NamesAreNotCaseSensitive_AndALaterDefineReplacesAnEarlierOne()
    {
        var script = TestScript.Model("""
            #define AppName "First"
            #define APPNAME "Second"
            [Setup]
            AppName={#appname}
            """);

        Assert.Equal("Second", script.Directive("AppName"));
    }

    [Fact]
    public void Define_InsideAConstant_IsReplacedBeforeTheConstantIsRead()
    {
        var script = TestScript.Model("""
            #define AppName "Sample Notes"
            [Run]
            Filename: "{app}\Notes.exe"; Description: "{cm:LaunchProgram,{#AppName}}"
            """);

        Assert.Equal("{cm:LaunchProgram,Sample Notes}", script.Run[0].Description);
    }

    [Fact]
    public void Ifndef_GivesADefault_WhenTheNameIsNotDefined()
    {
        var script = TestScript.Model("""
            #ifndef AppVersion
              #define AppVersion "0.1.0"
            #endif
            [Setup]
            AppVersion={#AppVersion}
            """);

        Assert.Equal("0.1.0", script.Directive("AppVersion"));
    }

    [Fact]
    public void Ifndef_IsSkipped_WhenTheNameIsDefinedOnTheCommandLine()
    {
        var defines = new Dictionary<string, string> { ["AppVersion"] = "9.9.9" };
        var result = TestScript.Read("""
            #ifndef AppVersion
              #define AppVersion "0.1.0"
            [Unsupported]
            #endif
            [Setup]
            AppVersion={#AppVersion}
            """, defines);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal("9.9.9", result.Script!.Directive("AppVersion"));
    }

    [Fact]
    public void Ifndef_InsideASkippedBlock_IsSkippedToo()
    {
        var script = TestScript.Model("""
            #define Outer
            #ifndef Outer
              #ifndef Inner
                #define Name "inner"
              #endif
              #define Name "outer"
            #endif
            #ifndef Name
              #define Name "neither"
            #endif
            [Setup]
            AppName={#Name}
            """);

        Assert.Equal("neither", script.Directive("AppName"));
    }

    [Fact]
    public void Include_ReadsTheFileWhereTheLineIs()
    {
        var script = TestScript.Model("""
            [Setup]
            AppName=Sample Notes
            #include "Parts\Tasks.iss"
            [Files]
            Source: "a.txt"; DestDir: "{app}"
            """, (@"Parts\Tasks.iss", """
            [Tasks]
            Name: "desktopicon"; Description: "Desktop"
            """));

        Assert.Equal("desktopicon", Assert.Single(script.Tasks).Name);
        Assert.Equal(new Origin(TestScript.Full(@"Parts\Tasks.iss"), 2), script.Tasks[0].Origin);
        Assert.Equal(new Origin(TestScript.Main, 5), Assert.Single(script.Files).Origin);
    }

    [Fact]
    public void Include_ReportsAnErrorAgainstTheIncludedFilesOwnLine()
    {
        var error = TestScript.Error("""
            [Setup]
            AppName=Sample Notes
            #include "Parts\Tasks.iss"
            """, (@"Parts\Tasks.iss", """
            ; The tasks.
            [Tasks]
            Name: "desktopicon"; Description: "Desktop"; Colour: red
            """));

        Assert.Equal("MI206", error.Id);
        Assert.Equal(new Origin(TestScript.Full(@"Parts\Tasks.iss"), 3), error.Origin);
        Assert.Equal(TestScript.Full(@"Parts\Tasks.iss") + "(3): " + error.Message, error.ToString());
    }

    [Fact]
    public void Include_LooksInTheIncludingFilesFolderFirst_ThenInTheScripts()
    {
        var script = TestScript.Model("""
            #include "Parts\First.iss"
            [Setup]
            AppName={#Near} {#Far}
            """,
            (@"Parts\First.iss", """
            #include "Near.iss"
            #include "Far.iss"
            """),
            (@"Parts\Near.iss", "#define Near \"near\""),
            ("Near.iss", "#define Near \"wrong\""),
            ("Far.iss", "#define Far \"far\""));

        Assert.Equal("near far", script.Directive("AppName"));
    }

    [Fact]
    public void Include_KeepsDefinesMadeInTheIncludedFile()
    {
        var script = TestScript.Model("""
            #include "Version.iss"
            [Setup]
            AppVersion={#AppVersion}
            """, ("Version.iss", "#define AppVersion \"4.5.6\""));

        Assert.Equal("4.5.6", script.Directive("AppVersion"));
    }

    [Fact]
    public void Include_OfAFileThatIsNotThere_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            #include "Missing.iss"
            """);

        Assert.Equal("MI109", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
        Assert.Contains("Missing.iss", error.Message);
    }

    [Fact]
    public void Include_OfAFileThatIncludesItself_IsAnError()
    {
        var error = TestScript.Error("""
            #include "Loop.iss"
            """, ("Loop.iss", """
            ; Round again.
            #include "Loop.iss"
            """));

        Assert.Equal("MI110", error.Id);
        Assert.Equal(new Origin(TestScript.Full("Loop.iss"), 2), error.Origin);
    }

    [Theory]
    [InlineData("#include <Shared.iss>", "MI107")]
    [InlineData("#include Shared.iss", "MI107")]
    [InlineData("#include \"compiler:Shared.iss\"", "MI108")]
    public void Include_InAnotherForm_IsAnError(string line, string id)
    {
        Assert.Equal(id, TestScript.Error(line).Id);
    }

    [Theory]
    [InlineData("#if Ver > 1")]
    [InlineData("#ifdef Name")]
    [InlineData("#else")]
    [InlineData("#undef Name")]
    [InlineData("#pragma option -v+")]
    [InlineData("#for {i = 0; i < 2; i++} Emit")]
    [InlineData("#sub Emit")]
    [InlineData("#expr 1 + 1")]
    [InlineData("#13#10")]
    public void AnUnsupportedPreprocessorLine_IsAnError(string line)
    {
        var error = TestScript.Error("; A comment.\n" + line + "\n[Setup]\nAppName=Sample Notes\n");

        Assert.Equal("MI101", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 2), error.Origin);
        Assert.Contains(line, error.Message);
    }

    [Fact]
    public void AnUnsupportedConditional_InASkippedBlock_IsStillAnError()
    {
        var error = TestScript.Error("""
            #define Name
            #ifndef Name
              #ifdef Other
              #pragma option -v+
            #endif
            """);

        Assert.Equal("MI101", error.Id);
        Assert.Equal(3, error.Origin.Line);
    }

    [Theory]
    [InlineData("#define")]
    [InlineData("#define Name value")]
    [InlineData("#define Name \"a\" + \"b\"")]
    [InlineData("#define Name 1 + 2")]
    [InlineData("#define 1Name \"a\"")]
    public void Define_WithAnythingButANameAndAQuotedValue_IsAnError(string line)
    {
        Assert.Equal("MI102", TestScript.Error(line).Id);
    }

    [Fact]
    public void ANameThatIsNotDefined_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            AppName={#AppName}
            """);

        Assert.Equal("MI111", error.Id);
        Assert.Equal(2, error.Origin.Line);
        Assert.Contains("AppName", error.Message);
    }

    [Theory]
    [InlineData("AppName={#AppName + \"x\"}")]
    [InlineData("AppName={#AppName")]
    [InlineData("AppName={#}")]
    public void ASubstitutionThatIsNotOneName_IsAnError(string line)
    {
        var error = TestScript.Error("#define AppName \"Sample\"\n[Setup]\n" + line + "\n");

        Assert.Equal("MI112", error.Id);
        Assert.Equal(3, error.Origin.Line);
    }

    [Fact]
    public void ANameThatIsNotDefined_InAComment_IsNoError()
    {
        var script = TestScript.Model("""
            ; Pass {#AppVersion} to the compiler.
            [Setup]
            ; {#NotDefined} again
            AppName=Sample Notes
            """);

        Assert.Equal("Sample Notes", script.Directive("AppName"));
    }

    [Fact]
    public void Ifndef_WithoutEndif_IsAnErrorOnItsOwnLine()
    {
        var error = TestScript.Error("""
            [Setup]
            #ifndef AppVersion
            AppVersion=1.0
            """);

        Assert.Equal("MI106", error.Id);
        Assert.Equal(2, error.Origin.Line);
    }

    [Fact]
    public void Endif_WithoutIfndef_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            #endif
            """);

        Assert.Equal("MI105", error.Id);
        Assert.Equal(2, error.Origin.Line);
    }

    [Theory]
    [InlineData("#ifndef", "MI103")]
    [InlineData("#ifndef One Two", "MI103")]
    public void Ifndef_WithoutOneName_IsAnError(string line, string id)
    {
        var result = TestScript.Read(line + "\n#endif\n");

        Assert.Equal(id, Assert.Single(result.Errors).Id);
    }

    [Fact]
    public void Endif_WithTextAfterIt_IsAnError()
    {
        var error = TestScript.Error("""
            #ifndef Name
            #endif Name
            """);

        Assert.Equal("MI104", error.Id);
    }
}
