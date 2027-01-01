using System.Text;
using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Tests;

/// <summary>A script's file as the editor reads and saves it (TDD 8.5): the byte-order mark and the line ending kept.</summary>
public class ScriptFileTests
{
    private static byte[] Bytes(string text, bool mark) =>
        [.. mark ? new UTF8Encoding(true).GetPreamble() : [], .. new UTF8Encoding(false).GetBytes(text)];

    private static ScriptFile Read(byte[] bytes)
    {
        var file = ScriptFile.Read(bytes, TestScript.Main, out var error);
        Assert.Null(error);
        return file!;
    }

    public static TheoryData<bool, string, bool> Files()
    {
        var data = new TheoryData<bool, string, bool>();
        foreach (var mark in new[] { false, true })
        foreach (var ending in new[] { "\r\n", "\n", "\r" })
        foreach (var endsWithOne in new[] { true, false })
            data.Add(mark, ending, endsWithOne);
        return data;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileReadAndWritten_HasTheSameBytes(bool mark, string ending, bool endsWithOne)
    {
        var text = string.Join(ending, "; Notizen für später", "[Setup]", "AppName=例", "", "[Files]") + (endsWithOne ? ending : "");
        var bytes = Bytes(text, mark);

        var file = Read(bytes);

        Assert.Equal(mark, file.ByteOrderMark);
        Assert.Equal(text.Replace(ending, "\r\n"), file.Text);
        Assert.Equal(bytes, file.Write(file.Text));
    }

    [Theory]
    [InlineData("\r\n", LineEnding.CrLf)]
    [InlineData("\n", LineEnding.Lf)]
    [InlineData("\r", LineEnding.Cr)]
    public void WhatTheEditorHas_IsSavedWithTheFilesLineEnding(string ending, LineEnding expected)
    {
        var file = Read(Bytes("[Setup]" + ending + "AppName=Sample Notes" + ending, mark: false));

        // Typed lines end as the editor ends them; pasted ones may end any way.
        var saved = file.Write("[Setup]\r\nAppName=Sample Notes\nAppVersion=1.0\r[Files]\r\n");

        Assert.Equal(expected, file.Ending);
        Assert.Equal(Bytes(string.Join(ending, "[Setup]", "AppName=Sample Notes", "AppVersion=1.0", "[Files]", ""), mark: false), saved);
    }

    [Theory]
    [InlineData("one\r\ntwo\r\nthree\nfour", LineEnding.CrLf, "one\r\ntwo\r\nthree\r\nfour")]
    [InlineData("one\ntwo\nthree\r\nfour", LineEnding.Lf, "one\ntwo\nthree\nfour")]
    [InlineData("one\rtwo\rthree\nfour", LineEnding.Cr, "one\rtwo\rthree\rfour")]
    // As many of one as of another, and none at all: Windows' ending.
    [InlineData("one\ntwo\r\nthree", LineEnding.CrLf, "one\r\ntwo\r\nthree")]
    [InlineData("one\rtwo\r\nthree", LineEnding.CrLf, "one\r\ntwo\r\nthree")]
    [InlineData("one", LineEnding.CrLf, "one")]
    // As many of the two others, and fewer of Windows' or none: Windows' ending all the same.
    [InlineData("one\ntwo\rthree", LineEnding.CrLf, "one\r\ntwo\r\nthree")]
    [InlineData("one\ntwo\rthree\nfour\rfive\r\nsix", LineEnding.CrLf, "one\r\ntwo\r\nthree\r\nfour\r\nfive\r\nsix")]
    public void AFileWithMoreThanOneLineEnding_IsSavedWithTheOneMostOfItsLinesHave(string text, LineEnding expected, string saved)
    {
        var file = Read(Bytes(text, mark: false));

        Assert.Equal(expected, file.Ending);
        Assert.Equal(Bytes(saved, mark: false), file.Write(file.Text));
    }

    [Fact]
    public void AFileThatIsNotUtf8_IsRefused_WithTheCompilersError()
    {
        // "für" as Windows-1252 writes it.
        byte[] bytes = [.. Encoding.ASCII.GetBytes("[Setup]\r\nAppName=f"), 0xFC, .. Encoding.ASCII.GetBytes("r\r\n")];

        var file = ScriptFile.Read(bytes, TestScript.Main, out var error);

        Assert.Null(file);
        Assert.Equal("MI002", error!.Id);
        Assert.Equal(TestScript.Main, error.Origin.File);
        // What the compiler gives for the same bytes.
        Assert.Equal(Assert.Single(TestScript.ReadBytes(bytes).Errors), error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileInUtf16_IsRefused_WithTheCompilersError(bool mark)
    {
        var encoding = new UnicodeEncoding(false, mark);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("[Setup]\r\nAppName=Sample Notes\r\n")];

        var file = ScriptFile.Read(bytes, TestScript.Main, out var error);

        Assert.Null(file);
        Assert.Equal("MI003", error!.Id);
    }

    [Fact]
    public void ANewScript_HasNoMark_AndWindowsLineEnding()
    {
        var file = ScriptFile.New();

        Assert.Equal("", file.Text);
        Assert.False(file.ByteOrderMark);
        Assert.Equal(LineEnding.CrLf, file.Ending);
        Assert.Equal(Bytes("[Setup]\r\n", mark: false), file.Write("[Setup]\n"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEmptyFile_IsRead_AndSavedAsItWas(bool mark)
    {
        var bytes = Bytes("", mark);

        var file = Read(bytes);

        Assert.Equal("", file.Text);
        Assert.Equal(bytes, file.Write(""));
    }

    [Fact]
    public void Lines_AreCutAtEveryKindOfLineEnding_WithWhereEachStarts()
    {
        var (lines, starts) = ScriptFile.Lines("one\r\ntwo\nthree\rfour");

        Assert.Equal(["one", "two", "three", "four"], lines);
        Assert.Equal([0, 5, 9, 15], starts);
    }

    [Fact]
    public void ATextThatEndsWithALineEnding_HasAnEmptyLineAfterIt_AsTheEditorShows()
    {
        var (lines, starts) = ScriptFile.Lines("one\r\n");

        Assert.Equal(["one", ""], lines);
        Assert.Equal([0, 5], starts);
        Assert.Equal([""], ScriptFile.Lines("").Lines);
    }
}
