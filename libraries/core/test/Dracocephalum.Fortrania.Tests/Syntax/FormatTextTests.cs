using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

public class FormatTextTests
{
    [Theory]
    [InlineData("FORMAT ( I5 )", "( I5 )")]
    [InlineData("format(1x,a)", "(1x,a)")]
    [InlineData("F O R M A T( 3 ( 1X, I4 ), / 1X )", "( 3 ( 1X, I4 ), / 1X )")]
    [InlineData("FORMAT ( 1X, 'a ) and a ''mark''', I2 )", "( 1X, 'a ) and a ''mark''', I2 )")]
    [InlineData("FORMAT ( 6H(I'M), , 1X, 2H)) )", "( 6H(I'M), , 1X, 2H)) )")]
    [InlineData("FORMAT ( 1X5HA) (B, I2 )", "( 1X5HA) (B, I2 )")]
    public void TryRead_WhenTheTextIsAFormatStatement_ShouldGiveTheFormatAsWritten(string statement, string expected)
    {
        // Act
        var isFormat = FormatText.TryRead(statement, out var format);

        // Assert
        isFormat.ShouldBeTrue();
        format.ShouldBe(expected);
    }

    [Theory]
    [InlineData("FORMAT ( 2 ) = 5")]
    [InlineData("FORMAT ( 1 ) = FORMAT ( 2 )")]
    [InlineData("FORMAT = 1")]
    [InlineData("FORMAT ( I5")]
    [InlineData("FORMAT ( 1X, 'open )")]
    [InlineData("FORMATS ( I5 )")]
    [InlineData("X = FORMAT ( 1 )")]
    public void TryRead_WhenTheTextIsSomethingElse_ShouldSayItIsNoFormatStatement(string statement)
    {
        // Act & Assert
        FormatText.TryRead(statement, out _).ShouldBeFalse();
    }

    [Fact]
    public void TryRead_WhenDigitsAreAWidthBeforeAnH_ShouldNotCountCharactersAfterIt()
    {
        // Arrange: 5 is the width of the I before it, and the parenthesis
        // after the H closes the format.
        const string Statement = "FORMAT ( I5 )";

        // Act & Assert
        FormatText.TryRead(Statement, out var format).ShouldBeTrue();
        format.ShouldBe("( I5 )");
    }
}
