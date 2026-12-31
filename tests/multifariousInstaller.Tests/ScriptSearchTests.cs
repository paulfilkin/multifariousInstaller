using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Tests;

/// <summary>Find and replace in the editor's text (TDD 8.5): each direction and each option.</summary>
public class ScriptSearchTests
{
    private static readonly SearchOptions Plain = new(MatchCase: false, WholeWord: false);
    private static readonly SearchOptions Case = new(MatchCase: true, WholeWord: false);
    private static readonly SearchOptions Whole = new(MatchCase: false, WholeWord: true);

    //                          0         1         2
    //                          0123456789012345678901234
    private const string Text = "Name: one; name: two; NAME";

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 11)]
    [InlineData(11, 11)]
    [InlineData(12, 22)]
    // Past the last match: round to the first.
    [InlineData(23, 0)]
    [InlineData(26, 0)]
    public void Next_IsTheFirstMatchFromAPlace_GoingRoundAtTheEnd(int from, int expected)
    {
        Assert.Equal(expected, ScriptSearch.Next(Text, "name", from, Plain));
    }

    [Theory]
    [InlineData(26, 22)]
    [InlineData(22, 11)]
    [InlineData(15, 11)]
    // A match must end by the place: one that only starts before it is not before it.
    [InlineData(14, 0)]
    [InlineData(11, 0)]
    // Before the first match: round to the last.
    [InlineData(3, 22)]
    [InlineData(0, 22)]
    public void Previous_IsTheLastMatchThatEndsByAPlace_GoingRoundAtTheStart(int before, int expected)
    {
        Assert.Equal(expected, ScriptSearch.Previous(Text, "name", before, Plain));
    }

    [Fact]
    public void MatchCase_TakesCapitalsAndSmallLettersAsDifferent()
    {
        Assert.Equal(3, ScriptSearch.Count(Text, "name", Plain));
        Assert.Equal(1, ScriptSearch.Count(Text, "name", Case));
        Assert.Equal(11, ScriptSearch.Next(Text, "name", 0, Case));
        Assert.Equal(11, ScriptSearch.Previous(Text, "name", 0, Case));
        Assert.Equal(22, ScriptSearch.Next(Text, "NAME", 0, Case));
    }

    [Fact]
    public void WholeWord_PassesOverAMatchInsideAWord()
    {
        //                    0         1         2
        //                    0123456789012345678901234567
        const string text = "AppName Name Name_2 9Name Name";

        Assert.Equal(5, ScriptSearch.Count(text, "Name", Plain));
        Assert.Equal(2, ScriptSearch.Count(text, "Name", Whole));
        Assert.Equal(8, ScriptSearch.Next(text, "Name", 0, Whole));
        Assert.Equal(26, ScriptSearch.Next(text, "Name", 9, Whole));
        Assert.Equal(8, ScriptSearch.Previous(text, "Name", 26, Whole));
        Assert.Equal(26, ScriptSearch.Previous(text, "Name", 8, Whole));
    }

    [Fact]
    public void WholeWord_TakesPunctuationAndTheTextsEndsAsEdges()
    {
        Assert.Equal(0, ScriptSearch.Next("Name", "Name", 0, Whole));
        Assert.Equal(1, ScriptSearch.Next("{app}", "app", 0, Whole));
        Assert.Equal(-1, ScriptSearch.Next("{apps}", "app", 0, Whole));
    }

    [Theory]
    [InlineData("")]
    [InlineData("version")]
    public void NothingToFind_OrNothingFound_IsNoMatch(string what)
    {
        Assert.Equal(-1, ScriptSearch.Next(Text, what, 0, Plain));
        Assert.Equal(-1, ScriptSearch.Previous(Text, what, Text.Length, Plain));
        Assert.Equal(0, ScriptSearch.Count(Text, what, Plain));
        Assert.Equal((Text, 0), ScriptSearch.ReplaceAll(Text, what, "x", Plain));
    }

    [Fact]
    public void APlaceOutsideTheText_IsItsNearestEnd()
    {
        Assert.Equal(0, ScriptSearch.Next(Text, "name", -5, Plain));
        Assert.Equal(0, ScriptSearch.Next(Text, "name", 500, Plain));
        Assert.Equal(22, ScriptSearch.Previous(Text, "name", 500, Plain));
        Assert.Equal(22, ScriptSearch.Previous(Text, "name", -5, Plain));
    }

    [Fact]
    public void OneMatch_NeverStartsInsideAnother()
    {
        Assert.Equal(2, ScriptSearch.Count("aaaaa", "aa", Plain));
        Assert.Equal(("bba", 2), ScriptSearch.ReplaceAll("aaaaa", "aa", "b", Plain));
    }

    [Fact]
    public void ReplaceAll_ReplacesEveryMatch_AndDoesNotLookThroughWhatItPutIn()
    {
        Assert.Equal(("Title: one; Title: two; Title", 3), ScriptSearch.ReplaceAll(Text, "name", "Title", Plain));
        Assert.Equal(("Name: one; Title: two; NAME", 1), ScriptSearch.ReplaceAll(Text, "name", "Title", Case));
        Assert.Equal(("aaaa", 2), ScriptSearch.ReplaceAll("aa", "a", "aa", Plain));
        Assert.Equal(("AppName Title Name_2", 1), ScriptSearch.ReplaceAll("AppName Name Name_2", "Name", "Title", Whole));
        Assert.Equal((": one; : two; ", 3), ScriptSearch.ReplaceAll(Text, "name", "", Plain));
    }

    [Fact]
    public void IsMatch_IsWhetherTheSelectionIsWhatIsLookedFor()
    {
        Assert.True(ScriptSearch.IsMatch(Text, 11, 4, "NAME", Plain));
        Assert.False(ScriptSearch.IsMatch(Text, 11, 4, "NAME", Case));
        Assert.True(ScriptSearch.IsMatch(Text, 22, 4, "NAME", Case));
        // Part of a match, more than a match, and nothing selected.
        Assert.False(ScriptSearch.IsMatch(Text, 11, 3, "name", Plain));
        Assert.False(ScriptSearch.IsMatch(Text, 11, 5, "name", Plain));
        Assert.False(ScriptSearch.IsMatch(Text, 11, 0, "name", Plain));
        Assert.False(ScriptSearch.IsMatch(Text, 24, 4, "name", Plain));
        Assert.False(ScriptSearch.IsMatch("AppName", 3, 4, "Name", Whole));
        Assert.False(ScriptSearch.IsMatch(Text, 0, 0, "", Plain));
    }
}
