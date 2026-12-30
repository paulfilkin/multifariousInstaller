using System.Text;

namespace MultifariousInstaller.Tests;

/// <summary>Reading a message file (TDD 4.5): its sections, its lines, its <c>[LangOptions]</c> and its encoding.</summary>
public class MessageFileTests
{
    private static readonly string Own = TestScript.Full("Own.isl");

    [Fact]
    public void AFile_GivesItsOptions_Messages_AndCustomMessages()
    {
        var language = TestLanguages.FromFile("""
            ; A comment, and a blank line after it.

            [LangOptions]
            LanguageName=Nederlands
            LanguageID=$0413
            LanguageCodePage=1252

            [Messages]
            ButtonNext=&Volgende >

            [CustomMessages]
            StartProgram=%1 starten
            Extra=Alleen hier
            """);

        Assert.Equal("xx", language.Name);
        Assert.Equal("Nederlands", language.Options.Name);
        Assert.Equal(0x0413, language.Options.Id);
        Assert.Equal(1252, language.Options.CodePage);
        Assert.False(language.Options.RightToLeft);
        Assert.Empty(language.Options.Fonts);
        Assert.Equal("&Volgende >", language.Messages["ButtonNext"]);
        Assert.Equal("%1 starten", language.CustomMessages["StartProgram"]);
        Assert.Equal("Alleen hier", language.CustomMessages["Extra"]);
    }

    [Fact]
    public void Names_AreNotCaseSensitive()
    {
        var language = TestLanguages.FromFile("""
            [langoptions]
            languagename=Nederlands
            righttoleft=YES
            [MESSAGES]
            buttonnext=Verder
            """);

        Assert.Equal("Nederlands", language.Options.Name);
        Assert.True(language.Options.RightToLeft);
        Assert.Equal("Verder", language.Messages["ButtonNext"]);
        Assert.Equal("Verder", language.Message("BUTTONNEXT"));
    }

    [Fact]
    public void ATextIsKeptAsWritten_WithTheSpacesAfterItsEqualsSign()
    {
        var language = TestLanguages.FromFile("""
            [Messages]
              ButtonNext =  Next = onwards ; not a comment
            Footer=
            """);

        Assert.Equal("  Next = onwards ; not a comment", language.Messages["ButtonNext"]);
        Assert.Equal("", language.Messages["Footer"]);
    }

    [Fact]
    public void ASectionCanComeMoreThanOnce()
    {
        var language = TestLanguages.FromFile("""
            [Messages]
            ButtonNext=Verder
            [CustomMessages]
            Extra=Een
            [Messages]
            ButtonCancel=Annuleren
            """);

        Assert.Equal("Verder", language.Messages["ButtonNext"]);
        Assert.Equal("Annuleren", language.Messages["ButtonCancel"]);
    }

    [Fact]
    public void ASectionThatIsNotSupported_IsAnError_AndItsLinesGiveNoMore()
    {
        var error = TestLanguages.FileError("""
            [Messages]
            ButtonNext=Verder
            [Setup]
            AppName=Sample Notes
            not a line at all
            """);

        Assert.Equal("MI604", error.Id);
        Assert.Equal(new Origin(Own, 3), error.Origin);
        Assert.Contains("[Setup]", error.Message);
    }

    [Fact]
    public void TextBeforeTheFirstSection_IsOneError()
    {
        var error = TestLanguages.FileError("""
            ButtonNext=Verder
            ButtonCancel=Annuleren
            [Messages]
            """);

        Assert.Equal("MI606", error.Id);
        Assert.Equal(new Origin(Own, 1), error.Origin);
    }

    [Theory]
    [InlineData("ButtonNext")]
    [InlineData("=Verder")]
    [InlineData("Button Next=Verder")]
    [InlineData("xx.ButtonNext=Verder")]
    [InlineData("1Button=Verder")]
    public void ALineThatIsNotNameEqualsText_IsAnError(string line)
    {
        var error = TestLanguages.FileError("[Messages]\r\n" + line);

        Assert.Equal("MI605", error.Id);
        Assert.Equal(new Origin(Own, 2), error.Origin);
    }

    [Theory]
    [InlineData("Messages", "ButtonNext")]
    [InlineData("CustomMessages", "Extra")]
    [InlineData("LangOptions", "LanguageName")]
    public void ANameSetTwiceInAFile_IsAnError(string section, string name)
    {
        var error = TestLanguages.FileError($"[{section}]\r\n{name}=One\r\n; between\r\n{name.ToUpperInvariant()}=Two");

        Assert.Equal("MI608", error.Id);
        Assert.Equal(new Origin(Own, 4), error.Origin);
        Assert.Contains("line 2", error.Message);
    }

    [Fact]
    public void EveryErrorInAFileIsGiven()
    {
        var result = TestLanguages.Load(TestLanguages.OneLanguage, ("Own.isl", """
            [Messages]
            no equals sign
            [LangOptions]
            Colour=blue
            RightToLeft=perhaps
            """));

        Assert.Null(result.Languages);
        Assert.Equal(["MI605", "MI609", "MI610"], result.Errors.Select(error => error.Id));
        Assert.Equal([2, 4, 5], result.Errors.Select(error => error.Origin.Line));
    }

    // [LangOptions]

    [Fact]
    public void TheFontEntries_AreKeptAsWritten()
    {
        var language = TestLanguages.FromFile("""
            [LangOptions]
            DialogFontName=Segoe UI
            DialogFontSize=9
            DialogFontBaseScaleWidth=7
            DialogFontBaseScaleHeight=15
            WelcomeFontName=Segoe UI Semibold
            WelcomeFontSize=14
            """);

        Assert.Equal(6, language.Options.Fonts.Count);
        Assert.Equal("Segoe UI", language.Options.Fonts["DialogFontName"]);
        Assert.Equal("9", language.Options.Fonts["dialogfontsize"]);
        Assert.Equal("Segoe UI Semibold", language.Options.Fonts["WelcomeFontName"]);
    }

    [Fact]
    public void TheEntriesInnoSetupStoppedUsing_AreReadAndNotKept()
    {
        var language = TestLanguages.FromFile("""
            [LangOptions]
            TitleFontName=Arial
            TitleFontSize=29
            CopyrightFontName=Arial
            CopyrightFontSize=8
            """);

        Assert.Empty(language.Options.Fonts);
    }

    [Fact]
    public void AnEntryThatIsNotSupported_IsAnError()
    {
        var error = TestLanguages.FileError("[LangOptions]\r\nColour=blue");

        Assert.Equal("MI609", error.Id);
        Assert.Contains("'Colour'", error.Message);
    }

    [Theory]
    [InlineData("LanguageID", "0409x")]
    [InlineData("LanguageID", "$")]
    [InlineData("LanguageID", "$12345")]
    [InlineData("LanguageID", "70000")]
    [InlineData("LanguageID", "")]
    [InlineData("LanguageCodePage", "utf-8")]
    [InlineData("LanguageCodePage", "")]
    [InlineData("DialogFontSize", "9pt")]
    [InlineData("WelcomeFontSize", "-1")]
    [InlineData("RightToLeft", "perhaps")]
    [InlineData("RightToLeft", "")]
    public void AValueThatCannotBeRead_IsAnError(string name, string value)
    {
        var error = TestLanguages.FileError($"[LangOptions]\r\n{name}={value}");

        Assert.Equal("MI610", error.Id);
        Assert.Equal(new Origin(Own, 2), error.Origin);
        Assert.Contains($"'{name}'", error.Message);
    }

    [Theory]
    [InlineData("$0409", 0x0409)]
    [InlineData("$c0a", 0x0C0A)]
    [InlineData("$041B", 0x041B)]
    [InlineData("1033", 1033)]
    [InlineData("0", 0)]
    [InlineData("$0", 0)]
    public void ALanguageId_IsHexadecimalAfterADollar_OrDecimal(string written, int id)
    {
        var language = TestLanguages.FromFile($"[LangOptions]\r\nLanguageID= {written} ");

        Assert.Equal(id, language.Options.Id);
    }

    [Theory]
    [InlineData("<010C>e<0161>tina", "Čeština")]
    [InlineData("T<00FC>rk<00E7>e", "Türkçe")]
    [InlineData("<65E5><672C><8A9E>", "日本語")]
    [InlineData("Português Brasileiro", "Português Brasileiro")]
    [InlineData("a < b", "a < b")]
    [InlineData("<12>", "<12>")]
    [InlineData("<wxyz>", "<wxyz>")]
    [InlineData("<00e9", "<00e9")]
    [InlineData("<00e9>", "é")]
    public void ALanguageName_HasItsCodesDecoded(string written, string name)
    {
        var language = TestLanguages.FromFile($"[LangOptions]\r\nLanguageName={written}");

        Assert.Equal(name, language.Options.Name);
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData("True", true)]
    [InlineData("1", true)]
    [InlineData("no", false)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    public void RightToLeft_IsYesOrNo(string written, bool rightToLeft)
    {
        var language = TestLanguages.FromFile($"[LangOptions]\r\nRightToLeft={written}");

        Assert.Equal(rightToLeft, language.Options.RightToLeft);
    }

    // Encoding

    private const string Accented ="[LangOptions]\r\nLanguageName=Français\r\n[Messages]\r\nButtonNext=Verder één\r\n";

    private static LanguagesResult LoadBytes(byte[] bytes) => TestLanguages.LoadBytes(TestLanguages.OneLanguage, ("Own.isl", bytes));

    [Fact]
    public void Utf8WithoutAMark_IsRead()
    {
        var result = LoadBytes(Encoding.UTF8.GetBytes(Accented));

        Assert.Equal("Français", result.Languages![0].Options.Name);
        Assert.Equal("Verder één", result.Languages[0].Messages["ButtonNext"]);
    }

    [Fact]
    public void Utf8WithAMark_IsRead_AndTheMarkIsNotInTheFirstLine()
    {
        var result = LoadBytes([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Accented)]);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal("Français", result.Languages![0].Options.Name);
    }

    [Fact]
    public void AFileInACodePage_IsAnError_WhateverCodePageItNames()
    {
        var text = "[LangOptions]\r\nLanguageCodePage=1252\r\nLanguageName=Français\r\n";
        var result = LoadBytes(Encoding.Latin1.GetBytes(text));

        Assert.Null(result.Languages);
        var error = Assert.Single(result.Errors);
        Assert.Equal("MI002", error.Id);
        Assert.Equal(new Origin(Own, 0), error.Origin);
    }

    [Fact]
    public void Utf16_IsAnError()
    {
        var result = LoadBytes(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Accented)).ToArray());

        Assert.Equal("MI003", Assert.Single(result.Errors).Id);
        Assert.Equal(Own, result.Errors[0].Origin.File);
    }

    [Fact]
    public void LinesCanEndInAnyOfTheThreeWays()
    {
        var language = TestLanguages.FromFile("[Messages]\nButtonNext=Een\rButtonCancel=Twee\r\nFooter=Drie");

        Assert.Equal(["Een", "Twee", "Drie"], [language.Messages["ButtonNext"], language.Messages["ButtonCancel"], language.Messages["Footer"]]);
    }
}
