using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

public class SourceLinesTests
{
    private const string CarriageReturn = "\r";
    private const string LineFeed = "\n";

    [Theory]
    [InlineData("one|two|three|", "one two three")]
    [InlineData("one|two|three", "one two three")]
    [InlineData("one^|two^|three^|", "one two three")]
    [InlineData("one||two|", "one  two")]
    [InlineData("", "")]
    public void Split_WhenLinesEndWithLineFeeds_ShouldCutAtEachWithOrWithoutACarriageReturnBeforeIt(string text, string expected)
    {
        // Act
        var lines = SourceLines.Split(Write(text));

        // Assert
        string.Join(' ', lines.Lines).ShouldBe(expected);
        lines.StrayCarriageReturns.ShouldBe(0);
        lines.FirstStrayLine.ShouldBe(0);
    }

    [Theory]
    [InlineData("one^two^three^", "one two three")]
    [InlineData("one^two^three", "one two three")]
    [InlineData("one^two^three|four^", "one two three four")]
    [InlineData("one^two|", "one two")]
    public void Split_WhenCarriageReturnsOnTheirOwnAreAsManyAsLineFeeds_ShouldCutAtThemToo(string text, string expected)
    {
        // Act
        var lines = SourceLines.Split(Write(text));

        // Assert
        string.Join(' ', lines.Lines).ShouldBe(expected);
        lines.StrayCarriageReturns.ShouldBe(0);
    }

    [Theory]
    [InlineData("one|tw^o|three|", "one two three", 1, 2)]
    [InlineData("one^|tw^o^|three^|", "one two three", 1, 2)]
    [InlineData("one|two|th^r^ee|four|^five|", "one two three four five", 3, 3)]
    public void Split_WhenCarriageReturnsOnTheirOwnAreFewerThanLineFeeds_ShouldTakeThemOutAndCountThem(string text, string expected, int strays, int first)
    {
        // Act
        var lines = SourceLines.Split(Write(text));

        // Assert: one taken out fills no column, as the reference compiler has it.
        string.Join(' ', lines.Lines).ShouldBe(expected);
        lines.StrayCarriageReturns.ShouldBe(strays);
        lines.FirstStrayLine.ShouldBe(first);
    }

    // A caret is a carriage return and a bar a line feed.
    private static string Write(string text) =>
        text.Replace("^", CarriageReturn, StringComparison.Ordinal).Replace("|", LineFeed, StringComparison.Ordinal);
}
