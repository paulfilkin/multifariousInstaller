namespace MultifariousInstaller.Tests;

/// <summary>The <c>[Setup]</c> section (TDD 4.3).</summary>
public class SetupSectionTests
{
    [Fact]
    public void Directives_AreReadByName_WhateverTheCase()
    {
        var script = TestScript.Model("""
            [setup]
            ; The name people see.
            APPNAME = Sample Notes
            SolidCompression=yes
            UsePreviousAppDir=no
            """);

        Assert.Equal("Sample Notes", script.Directive("AppName"));
        Assert.Equal(new Origin(TestScript.Main, 3), script.Setup["appname"].Origin);
        Assert.True(script.Flag("SolidCompression", whenNotSet: false));
        Assert.False(script.Flag("UsePreviousAppDir", whenNotSet: true));
        Assert.True(script.Flag("ChangesAssociations", whenNotSet: true));
        Assert.Null(script.Directive("AppVersion"));
    }

    [Fact]
    public void ADirectiveThatIsNotSupported_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            AppName=Sample Notes
            LicenseFile=licence.txt
            """);

        Assert.Equal("MI302", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 3), error.Origin);
        Assert.Contains("LicenseFile", error.Message);
    }

    [Theory]
    [InlineData("Uninstallable=yes")]
    [InlineData("CreateAppDir=yes")]
    [InlineData("DiskSpanning=no")]
    [InlineData("Encryption=no")]
    public void ADirectiveOutsideTheList_IsAnError_AlsoWhenSetToInnoSetupsDefault(string line)
    {
        Assert.Equal("MI302", TestScript.Error("[Setup]\n" + line + "\n").Id);
    }

    [Fact]
    public void ADirectiveSetTwice_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            AppName=Sample Notes
            AppVersion=1.0
            appname=Other
            """);

        Assert.Equal("MI303", error.Id);
        Assert.Equal(4, error.Origin.Line);
        Assert.Contains("line 2", error.Message);
    }

    [Theory]
    [InlineData("AppName")]
    [InlineData("=Sample Notes")]
    [InlineData("App Name=Sample Notes")]
    public void ALineThatIsNotNameEqualsValue_IsAnError(string line)
    {
        Assert.Equal("MI301", TestScript.Error("[Setup]\n" + line + "\n").Id);
    }

    [Theory]
    [InlineData("PrivilegesRequired=poweruser")]
    [InlineData("PrivilegesRequiredOverridesAllowed=dialog everyone")]
    [InlineData("PrivilegesRequiredOverridesAllowed=")]
    [InlineData("UsePreviousPrivileges=sometimes")]
    [InlineData("ArchitecturesAllowed=x86")]
    [InlineData("ArchitecturesInstallIn64BitMode=arm64")]
    [InlineData("SolidCompression=maybe")]
    [InlineData("CloseApplications=always")]
    [InlineData("DisableDirPage=sometimes")]
    [InlineData("Compression=rar")]
    [InlineData("Compression=lzma2/")]
    [InlineData("VersionInfoVersion=1.2.3.4.5")]
    [InlineData("VersionInfoVersion=1.2.x")]
    [InlineData("VersionInfoVersion=1.70000")]
    [InlineData("MinVersion=ten")]
    public void AValueThatIsNotSupported_IsAnError(string line)
    {
        var error = TestScript.Error("[Setup]\n" + line + "\n");

        Assert.Equal("MI304", error.Id);
        Assert.Equal(2, error.Origin.Line);
    }

    [Theory]
    [InlineData("PrivilegesRequired=ADMIN")]
    [InlineData("PrivilegesRequiredOverridesAllowed=commandline dialog")]
    [InlineData("UsePreviousPrivileges=no")]
    [InlineData("ArchitecturesAllowed=x64")]
    [InlineData("SolidCompression=true")]
    [InlineData("AllowNoIcons=0")]
    [InlineData("CloseApplications=force")]
    [InlineData("ShowLanguageDialog=auto")]
    [InlineData("Compression=none")]
    [InlineData("Compression=lzma")]
    [InlineData("Compression=zip/9")]
    [InlineData("Compression=lzma2/ultra64")]
    [InlineData("VersionInfoVersion=1.2")]
    [InlineData("MinVersion=6.1sp1")]
    [InlineData("WizardStyle=classic")]
    [InlineData("AppSupportURL=")]
    public void AValueThatIsSupported_IsRead(string line)
    {
        var result = TestScript.Read("[Setup]\n" + line + "\n");

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
    }

    [Fact]
    public void ABraceInAppId_IsKeptAsWritten_AndExpandsToOneBrace()
    {
        var script = TestScript.Model("""
            [Setup]
            AppId={{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}
            """);

        Assert.Equal("{{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}", script.Directive("AppId"));
        Assert.Equal("{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}", Constants.Expand(script.Directive("AppId")!, new TestValues()));
    }

    [Fact]
    public void AConstantThatIsNotSupported_InADirective_IsAnError()
    {
        var error = TestScript.Error("""
            [Setup]
            DefaultDirName={pf}\Sample Notes
            """);

        Assert.Equal("MI401", error.Id);
        Assert.Contains("{pf}", error.Message);
    }

    [Fact]
    public void ABraceInADirectiveTheCompilerUses_IsNotAConstant()
    {
        var script = TestScript.Model("""
            [Setup]
            OutputBaseFilename=Setup-{build}
            """);

        Assert.Equal("Setup-{build}", script.Directive("OutputBaseFilename"));
    }
}
