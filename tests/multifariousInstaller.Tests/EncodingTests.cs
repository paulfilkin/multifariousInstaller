using System.Text;

namespace MultifariousInstaller.Tests;

/// <summary>How a script file is read: UTF-8, with or without a byte-order mark, and nothing else.</summary>
public class EncodingTests
{
    private const string Script = "[Setup]\r\nAppName=Notizen für später\r\nAppPublisher=例\r\n";

    [Fact]
    public void Utf8WithoutAMark_IsRead()
    {
        var result = TestScript.ReadBytes(new UTF8Encoding(false).GetBytes(Script));

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal("Notizen für später", result.Script!.Directive("AppName"));
        Assert.Equal("例", result.Script.Directive("AppPublisher"));
    }

    [Fact]
    public void Utf8WithAMark_IsRead_AndTheMarkIsNotPartOfTheFirstLine()
    {
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(Script)).ToArray();

        var result = TestScript.ReadBytes(bytes);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal("Notizen für später", result.Script!.Directive("AppName"));
    }

    [Fact]
    public void AFileInWindowsCodePage_IsAnErrorNamingTheFile()
    {
        // "für" as Windows-1252 writes it: the ü is one byte, which is not UTF-8.
        byte[] bytes = [.. Encoding.ASCII.GetBytes("[Setup]\r\nAppName=f"), 0xFC, .. Encoding.ASCII.GetBytes("r\r\n")];

        var result = TestScript.ReadBytes(bytes);

        Assert.Null(result.Script);
        var error = Assert.Single(result.Errors);
        Assert.Equal("MI002", error.Id);
        Assert.Equal(new Origin(TestScript.Main, 0), error.Origin);
        Assert.Equal(TestScript.Main + ": " + error.Message, error.ToString());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void AFileInUtf16_IsAnError(bool bigEndian, bool mark)
    {
        var encoding = new UnicodeEncoding(bigEndian, mark);
        var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(Script)).ToArray();

        var error = Assert.Single(TestScript.ReadBytes(bytes).Errors);

        Assert.Equal("MI003", error.Id);
        Assert.Equal(TestScript.Main, error.Origin.File);
    }

    [Fact]
    public void AnIncludedFileThatIsNotUtf8_IsAnErrorNamingThatFile()
    {
        var included = TestScript.Full("Texts.iss");
        var files = new Dictionary<string, byte[]>
        {
            [TestScript.Main] = Encoding.UTF8.GetBytes("[Setup]\nAppName=Sample Notes\n#include \"Texts.iss\"\n"),
            [included] = [0x5B, 0xFF, 0x5D],
        };

        var result = ScriptReader.Read(TestScript.Main, null, path => files.GetValueOrDefault(path));

        var error = Assert.Single(result.Errors);
        Assert.Equal("MI002", error.Id);
        Assert.Equal(included, error.Origin.File);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void Lines_AreCountedTheSame_WhateverEndsThem(string ending)
    {
        var text = string.Join(ending, "; One", "[Setup]", "AppName=Sample Notes", "Unsupported=yes", "");

        var error = TestScript.Error(text);

        Assert.Equal(4, error.Origin.Line);
    }

    [Fact]
    public void AScriptThatIsNotThere_IsAnError()
    {
        var path = Path.Combine(TestScript.Samples, "NotThere.iss");

        var result = ScriptReader.Read(path);

        Assert.Null(result.Script);
        var error = Assert.Single(result.Errors);
        Assert.Equal("MI001", error.Id);
        Assert.Equal(new Origin(path, 0), error.Origin);
    }

    [Fact]
    public void AnEmptyScript_ReadsAsAScriptWithNothingInIt()
    {
        var result = TestScript.ReadBytes([]);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Script!.Setup);
        Assert.Empty(result.Script.Files);
        Assert.Equal(TestScript.Main, result.Script.File);
        Assert.Equal(TestScript.Folder, result.Script.Folder);
    }
}
