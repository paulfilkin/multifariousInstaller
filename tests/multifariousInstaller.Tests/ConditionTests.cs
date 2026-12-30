namespace MultifariousInstaller.Tests;

/// <summary><c>Tasks</c> and <c>Check</c> (TDD 4.2): names with <c>not</c>, <c>and</c>, <c>or</c> and brackets.</summary>
public class ConditionTests
{
    private static Condition? Tasks(string text)
    {
        var script = TestScript.Model($"""
            [Tasks]
            Name: "a"; Description: "A"
            Name: "b"; Description: "B"
            Name: "c"; Description: "C"
            [Icons]
            Name: "x"; Filename: "y"; Tasks: {text}
            """);
        return script.Icons[0].Tasks;
    }

    private static ScriptError TasksError(string text) =>
        TestScript.Error($"[Tasks]\nName: \"a\"; Description: \"A\"\nName: \"b\"; Description: \"B\"\n[Icons]\nName: \"x\"; Filename: \"y\"; Tasks: {text}\n");

    private static Condition? Check(string text) =>
        TestScript.Model($"[Run]\nFilename: \"x\"; Check: {text}\n").Run[0].Check;

    [Fact]
    public void AName_IsACondition()
    {
        Assert.Equal(new ConditionName("a"), Tasks("a"));
        Assert.Equal(new ConditionName("a"), Tasks("\"a\""));
    }

    [Fact]
    public void Not_BindsTighterThanAnd_AndAndTighterThanOr()
    {
        var expected = new ConditionOr(
            new ConditionAnd(new ConditionName("a"), new ConditionNot(new ConditionName("b"))),
            new ConditionName("c"));

        Assert.Equal(expected, Tasks("a and not b or c"));
    }

    [Fact]
    public void Brackets_GroupNames()
    {
        var expected = new ConditionAnd(
            new ConditionName("a"),
            new ConditionNot(new ConditionOr(new ConditionName("b"), new ConditionName("c"))));

        Assert.Equal(expected, Tasks("a and not (b or c)"));
        Assert.Equal(expected, Tasks("a and not(b or c)"));
    }

    [Fact]
    public void TheWords_AreNotCaseSensitive()
    {
        Assert.Equal(new ConditionOr(new ConditionNot(new ConditionName("a")), new ConditionName("b")), Tasks("NOT a Or b"));
    }

    [Theory]
    [InlineData("a and not b or c", true, false, false, true)]
    [InlineData("a and not b or c", true, true, false, false)]
    [InlineData("a and not b or c", false, true, true, true)]
    [InlineData("a and (not b or c)", false, true, true, false)]
    [InlineData("not (a or b)", false, false, true, true)]
    [InlineData("not (a or b)", false, true, true, false)]
    public void Evaluate_TakesEachNamesValue(string text, bool a, bool b, bool c, bool expected)
    {
        var values = new Dictionary<string, bool> { ["a"] = a, ["b"] = b, ["c"] = c };

        Assert.Equal(expected, Tasks(text)!.Evaluate(name => values[name]));
    }

    [Fact]
    public void Names_AreEveryNameInTheCondition()
    {
        Assert.Equal(["a", "b", "c", "a"], Tasks("a and not (b or c) or a")!.Names());
    }

    [Fact]
    public void Check_TakesTheSameWords_WithFunctionsNames()
    {
        Assert.Equal(new ConditionNot(new ConditionName("AppWasRunning")), Check("not AppWasRunning"));
        Assert.Equal(new ConditionAnd(new ConditionName("IsSilent"), new ConditionName("Was_Running2")), Check("IsSilent and Was_Running2"));
    }

    [Fact]
    public void AValueThatIsEmpty_IsNoCondition()
    {
        Assert.Null(Tasks("\"\""));
        Assert.Null(Check(""));
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("a and")]
    [InlineData("and a")]
    [InlineData("a or or b")]
    [InlineData("(a or b")]
    [InlineData("a or b)")]
    [InlineData("not")]
    [InlineData("()")]
    [InlineData("a, b")]
    public void ATasksValueThatCannotBeRead_IsAnError(string text)
    {
        var error = TasksError(text);

        Assert.Equal("MI501", error.Id);
        Assert.Equal(5, error.Origin.Line);
        Assert.Contains("'Tasks'", error.Message);
    }

    [Theory]
    [InlineData("IsReady(1)")]
    [InlineData("IsReady('x') and Other")]
    [InlineData("not IsReady(ExpandConstant('{app}'))")]
    public void ACheckFunctionCalledWithArguments_IsAnError(string text)
    {
        var error = TestScript.Error($"[Run]\nFilename: \"x\"; Check: \"{text}\"\n");

        Assert.Equal("MI502", error.Id);
        Assert.Contains("'IsReady'", error.Message);
    }

    [Theory]
    [InlineData("Is-Ready")]
    [InlineData("1st")]
    [InlineData("a\\b")]
    public void ACheckValueThatIsNotAFunctionsName_IsAnError(string text)
    {
        var error = TestScript.Error($"[Run]\nFilename: \"x\"; Check: {text}\n");

        Assert.Equal("MI501", error.Id);
        Assert.Contains("'Check'", error.Message);
    }

    [Fact]
    public void ATasksName_CanHoldTheSlashOfATaskUnderAnother()
    {
        var script = TestScript.Model("""
            [Tasks]
            Name: "icons\desktop"; Description: "Desktop"
            [Icons]
            Name: "x"; Filename: "y"; Tasks: icons\desktop
            """);

        Assert.Equal(new ConditionName(@"icons\desktop"), script.Icons[0].Tasks);
    }
}
