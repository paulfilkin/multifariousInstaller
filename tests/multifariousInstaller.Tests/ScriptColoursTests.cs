using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Tests;

/// <summary>The runs the editor colours in a script (TDD 8.5), for each kind of line.</summary>
public class ScriptColoursTests
{
    /// <summary>The runs of one line of a script, the last unless another is asked for, each as its kind and text.</summary>
    private static string[] Runs(string script, int line = -1)
    {
        var lines = script.Split('\n');
        var spans = ScriptColours.Of(lines);
        var at = line < 0 ? lines.Length - 1 : line;
        return [.. spans[at].Select(s => $"{s.Kind}:{lines[at].Substring(s.Start, s.Length)}")];
    }

    [Fact]
    public void AHeading_IsASection_WithoutTheSpacesRoundIt()
    {
        Assert.Equal(["Section:[Setup]"], Runs("[Setup]"));
        Assert.Equal(["Section:[Files]"], Runs("  [Files]  "));
    }

    [Fact]
    public void ALineStartingWithASemicolon_IsAComment_WithNothingElseInIt()
    {
        Assert.Equal(["Comment:; Installs to {app}, version {#AppVersion}"], Runs("[Setup]\n  ; Installs to {app}, version {#AppVersion}"));
    }

    [Theory]
    [InlineData("#define AppName \"Sample Notes\"", "#define AppName \"Sample Notes\"")]
    [InlineData("  #ifdef Debug", "#ifdef Debug")]
    [InlineData("#include \"Include\\Languages.iss\"", "#include \"Include\\Languages.iss\"")]
    public void ALineStartingWithAHash_IsThePreprocessors(string line, string run)
    {
        Assert.Equal(["Preprocessor:" + run], Runs(line));
        // In [Code] too: the preprocessor takes the line before Pascal sees it.
        Assert.Equal(["Preprocessor:" + run], Runs("[Code]\n" + line));
    }

    [Fact]
    public void ADirective_HasItsName_AndTheConstantsInItsValue()
    {
        Assert.Equal(["Name:DefaultDirName", "Constant:{autopf}"], Runs("[Setup]\nDefaultDirName={autopf}\\Sample Notes"));
        Assert.Equal(["Name:AppName"], Runs("[Setup]\n  AppName = Sample Notes"));
    }

    [Fact]
    public void TwoBraces_AreABrace_NotAConstant()
    {
        Assert.Equal(["Name:AppId"], Runs("[Setup]\nAppId={{0B6E3C52-7F1A-4E0D-9C3B-5A2D8E4F6A10}"));
    }

    [Fact]
    public void ABraceThatNeverCloses_IsNotAConstant()
    {
        Assert.Equal(["Name:DefaultDirName"], Runs("[Setup]\nDefaultDirName={autopf\\Sample Notes"));
    }

    [Fact]
    public void WhatThePreprocessorReplaces_IsThePreprocessors_WhereverItIs()
    {
        Assert.Equal(["Name:AppVerName", "Preprocessor:{#AppName}", "Preprocessor:{#AppVersion}"],
            Runs("[Setup]\nAppVerName={#AppName} {#AppVersion}"));
        // Inside a constant, the constant is on both sides of it.
        Assert.Equal(["Name:Name", "Constant:{cm:Launch,", "Preprocessor:{#AppName}", "Constant:}"],
            Runs("[Icons]\nName: \"{cm:Launch,{#AppName}}\""));
        // One that never closes runs to the end of the line, as the preprocessor reads it.
        Assert.Equal(["Name:AppName", "Preprocessor:{#AppName"], Runs("[Setup]\nAppName={#AppName"));
    }

    [Fact]
    public void AnEntry_HasEachParametersName_AndTheConstantsInEachValue()
    {
        Assert.Equal(["Name:Source", "Name:DestDir", "Constant:{app}", "Name:Flags"],
            Runs("[Files]\nSource: \"publish\\*\"; DestDir: \"{app}\"; Flags: ignoreversion recursesubdirs"));
    }

    [Fact]
    public void AQuotedValue_RunsToItsClosingQuote_PastASemicolon()
    {
        Assert.Equal(["Name:Filename", "Constant:{app}", "Name:Parameters", "Constant:{tmp}", "Name:Flags"],
            Runs("[Run]\nFilename: \"{app}\\Notes.exe\"; Parameters: \"/open \"\"a; b\"\" {tmp}\"; Flags: nowait"));
    }

    [Fact]
    public void AConstantInsideAConstant_IsOneRun()
    {
        Assert.Equal(["Name:Name", "Constant:{reg:HKCU\\Software\\Example,Path|{autopf}}"],
            Runs("[Dirs]\nName: \"{reg:HKCU\\Software\\Example,Path|{autopf}}\""));
    }

    [Fact]
    public void AMessage_HasItsName_AndItsTextIsAsItIs()
    {
        Assert.Equal(["Name:en.OpenNotes"], Runs("[CustomMessages]\nen.OpenNotes=Open {app} now"));
    }

    [Fact]
    public void Code_HasPascalsWords_AndNoOthers()
    {
        Assert.Equal(["Keyword:function"], Runs("[Code]\nfunction NextPage(Page: Integer): Boolean;"));
        Assert.Equal(["Keyword:if", "Keyword:not", "Keyword:then", "Keyword:BEGIN"], Runs("[Code]\n  if not Done then BEGIN"));
    }

    [Fact]
    public void Code_HasStringsNumbersAndComments()
    {
        Assert.Equal(["Text:'It''s'", "Text:#13#10", "Number:$1F", "Number:10", "Comment:// done; 'no' 5"],
            Runs("[Code]\n  Result := 'It''s' + #13#10 + IntToStr($1F) + 10; // done; 'no' 5"));
    }

    [Fact]
    public void AStringNextToACharacterCode_IsOneString()
    {
        Assert.Equal(["Text:'One'#13#10'Two'"], Runs("[Code]\n  Text := 'One'#13#10'Two';"));
    }

    [Fact]
    public void InCode_ALineStartingWithASemicolon_IsPascal()
    {
        Assert.Equal(["Keyword:end"], Runs("[Code]\n; end"));
    }

    [Theory]
    [InlineData("{", "}")]
    [InlineData("(*", "*)")]
    public void ACommentInCode_RunsOverLines_ToItsClosingMark(string open, string close)
    {
        var script = $"[Code]\nbegin {open} one\n  two 'not a string'\n  three {close} end;\nvar";

        Assert.Equal(["Keyword:begin", $"Comment:{open} one"], Runs(script, 1));
        Assert.Equal(["Comment:two 'not a string'"], Runs(script, 2));
        Assert.Equal([$"Comment:three {close}", "Keyword:end"], Runs(script, 3));
        Assert.Equal(["Keyword:var"], Runs(script, 4));
    }

    [Fact]
    public void ACommentInCode_OnOneLine_EndsThere()
    {
        Assert.Equal(["Comment:{ one }", "Keyword:begin", "Comment:(* two *)", "Keyword:end"], Runs("[Code]\n{ one } begin (* two *) end"));
    }

    [Fact]
    public void AHeading_EndsCode_AndAnyCommentLeftOpenInIt()
    {
        var script = "[Code]\n{ never closed\n[Setup]\nAppName=Sample Notes";

        Assert.Equal(["Section:[Setup]"], Runs(script, 2));
        Assert.Equal(["Name:AppName"], Runs(script, 3));
    }

    [Fact]
    public void ABlankLine_HasNoRuns()
    {
        Assert.Empty(Runs("[Setup]\n   "));
        Assert.Empty(Runs(""));
    }

    public static TheoryData<string> Samples()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(TestScript.Samples, "*.iss", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
            data.Add(Path.GetRelativePath(TestScript.Samples, file));
        return data;
    }

    /// <summary>
    /// Every sample script, whole: each line's runs are inside the line, in order, and none over another, so that
    /// with the plain text between them they make up the line with no character left out or drawn twice.  Outside
    /// <c>[Code]</c> every line that isn't blank has a run, since every such line has a heading, a name, a comment or
    /// a preprocessor's line in it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Samples))]
    public void ASampleScript_IsColouredWhole(string name)
    {
        var file = Path.Combine(TestScript.Samples, name);
        var lines = ScriptText.Lines(File.ReadAllBytes(file), file, []);
        Assert.NotNull(lines);

        Assert.Empty(Problems(name, lines));
    }

    /// <summary>What is wrong with the runs of a script that reads without an error, by the rule above; nothing,
    /// for a script coloured whole.  The test of real scripts asks it too.</summary>
    internal static List<string> Problems(string name, string[] lines)
    {
        var problems = new List<string>();
        var spans = ScriptColours.Of(lines);
        if (spans.Length != lines.Length) problems.Add($"{name}: {lines.Length} lines and runs for {spans.Length}");

        var inCode = false;
        for (var i = 0; i < Math.Min(lines.Length, spans.Length); i++)
        {
            var position = 0;
            foreach (var span in spans[i])
            {
                if (span.Length <= 0) problems.Add($"{name} line {i + 1}: an empty run");
                else if (span.Start < position) problems.Add($"{name} line {i + 1}: a run over the one before it");
                else if (span.End > lines[i].Length) problems.Add($"{name} line {i + 1}: a run past the end of the line");
                else if (char.IsWhiteSpace(lines[i][span.Start])) problems.Add($"{name} line {i + 1}: a run that starts with a space");
                position = Math.Max(position, span.End);
            }

            if (ScriptReader.SectionName(lines[i].Trim()) is { } section) inCode = section.Equals("Code", StringComparison.OrdinalIgnoreCase);
            if (!inCode && lines[i].Trim().Length > 0 && spans[i].Count == 0) problems.Add($"{name} line {i + 1}: no run in it");
        }

        return problems;
    }

    [Fact]
    public void BeforeAnyHeading_ALinesOwnFormIsTheGuide()
    {
        // A file another script includes has the other's section.
        Assert.Equal(["Name:Name", "Name:MessagesFile"], Runs("Name: \"en\"; MessagesFile: \"compiler:Default.isl\""));
        Assert.Equal(["Name:AppPublisher", "Constant:{cm:Publisher}"], Runs("AppPublisher={cm:Publisher}"));
        Assert.Equal(["Name:Source", "Constant:{src}"], Runs("Source: \"{src}\\a=b.txt\""));
    }

    [Fact]
    public void TheSampleScripts_HaveEveryKindOfRun()
    {
        var kinds = new HashSet<ColourKind>();
        foreach (var name in Samples())
        {
            var file = Path.Combine(TestScript.Samples, name.Data);
            var lines = ScriptText.Lines(File.ReadAllBytes(file), file, []);
            foreach (var line in ScriptColours.Of(lines!)) kinds.UnionWith(line.Select(s => s.Kind));
        }

        Assert.Equal(Enum.GetValues<ColourKind>().Order(), kinds.Order());
    }
}
