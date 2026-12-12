using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

public class FreeFormReaderTests
{
    [Fact]
    public void Read_WhenALineEndsWithAnAmpersand_ShouldJoinTheNextToIt()
    {
        // Act
        var source = Read("   call vadd ( v1, &", "               v2, &", "               vout )");

        // Assert
        var statement = source.Statements.ShouldHaveSingleItem();
        statement.Text.ShouldBe("call vadd ( v1, v2, vout )");
        statement.Line.ShouldBe(1);
        statement.Label.ShouldBeNull();
    }

    [Fact]
    public void Read_WhenTheNextLineBeginsWithAnAmpersand_ShouldGoOnFromTheCharacterAfterIt()
    {
        // Act: a name and a character constant cut in two.
        var source = Read("tot&", "   &al = 'cut in &", "         &two'");

        // Assert
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe("total = 'cut in two'");
    }

    [Fact]
    public void Read_WhenALineHasSeveralStatements_ShouldPartThemAtEachSemicolon()
    {
        // Act
        var source = Read("x = 1 ; y = 2;", "; z = ';' ;");

        // Assert: a semicolon with nothing before it ends nothing, and one
        // in a character constant is a character.
        source.Statements.Select(statement => statement.Text).ShouldBe(["x = 1", "y = 2", "z = ';'"]);
        source.Statements.Select(statement => statement.Line).ShouldBe([1, 1, 2]);
    }

    [Fact]
    public void Read_WhenAStatementBeginsWithDigitsAndABlank_ShouldTakeThemForItsLabel()
    {
        // Act
        var source = Read("10 continue", "   x = 20", "   go to 10 ; 30 y = 1");

        // Assert
        source.Statements.Select(statement => statement.Label).ShouldBe([10, null, null, 30]);
        source.Statements.Select(statement => statement.Text).ShouldBe(["continue", "x = 20", "go to 10", "y = 1"]);
    }

    [Fact]
    public void Read_WhenCommentsStandAmongStatements_ShouldKeepEachWithTheStatementItBelongsTo()
    {
        // Act
        var source = Read(
            "! before the first",
            string.Empty,
            "x = 1   ! beside it",
            "y = x + &   ! where it goes on",
            "    ! between its lines",
            "    2",
            "s = 'no ! comment'",
            "! after the last");

        // Assert
        source.Statements[0].LeadingComments.ShouldBe(["! before the first", string.Empty]);
        source.Statements[0].InteriorComments.ShouldBe(["! beside it"]);
        source.Statements[1].Text.ShouldBe("y = x + 2");
        source.Statements[1].InteriorComments.ShouldBe(["! where it goes on", "! between its lines"]);
        source.Statements[2].Text.ShouldBe("s = 'no ! comment'");
        source.TrailingComments.ShouldBe(["! after the last"]);
    }

    [Fact]
    public void Read_WhenALineIsVeryLong_ShouldReadAllOfIt()
    {
        // Arrange: longer than the form allowed before the standard of
        // 2023, and nothing in the form gives a column a meaning.
        var line = "total = " + string.Join(" + ", Enumerable.Range(1, 400).Select(index => $"v({index})"));

        // Act
        var source = Read(line);

        // Assert
        line.Length.ShouldBeGreaterThan(132);
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe(line);
        source.CutLines.ShouldBe(0);
    }

    [Theory]
    [InlineData("x = 1 & y", "An ampersand is the last of its line, but for a comment.")]
    [InlineData("x = 1 &", "The last line ends with an ampersand, and no line follows to go on with.")]
    [InlineData("s = 'open", "A character constant is not closed on its line, and the line does not end with an ampersand.")]
    [InlineData("s = 'open &|   two'", "A character constant that goes on from the line before begins with an ampersand on this line.")]
    [InlineData("123456 continue", "A label has at most five digits.")]
    [InlineData("#ifdef X", "A line for the C preprocessor is not handled yet.")]
    public void Read_WhenTheSourceBreaksARuleOfTheForm_ShouldSayWhich(string text, string expected)
    {
        // Act & Assert
        Should.Throw<FortranSyntaxException>(() => Read(text.Split('|'))).Message.ShouldContain(expected);
    }

    private static SourceStatements Read(params string[] lines)
    {
        using var reader = new StringReader(string.Join('\n', lines));
        return FreeFormReader.Read(reader);
    }
}
