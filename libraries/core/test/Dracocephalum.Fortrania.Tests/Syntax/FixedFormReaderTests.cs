using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

public class FixedFormReaderTests
{
    [Fact]
    public void Read_WhenStatementIsContinued_ShouldJoinTheStatementFields()
    {
        // Arrange
        string[] lines =
        [
            "      CALL VADD ( V1,",
            "     .            V2,",
            "     .            VOUT )",
        ];

        // Act
        var source = Read(lines);

        // Assert
        var statement = source.Statements.ShouldHaveSingleItem();
        statement.Text.ShouldBe("CALL VADD ( V1,            V2,            VOUT )");
        statement.Line.ShouldBe(1);
        statement.Label.ShouldBeNull();
    }

    [Fact]
    public void Read_WhenLinesAreSeparateStatements_ShouldReturnEachWithItsLine()
    {
        // Arrange
        string[] lines =
        [
            "      X = 1",
            "      Y = 2",
        ];

        // Act
        var source = Read(lines);

        // Assert
        source.Statements.Select(s => (s.Text, s.Line)).ShouldBe([("X = 1", 1), ("Y = 2", 2)]);
    }

    [Theory]
    [InlineData("  100 CONTINUE", 100)]
    [InlineData("1 0 0 CONTINUE", 100)]
    [InlineData("    7 CONTINUE", 7)]
    public void Read_WhenLabelFieldHasDigits_ShouldReturnTheLabel(string line, int expected)
    {
        // Act
        var source = Read(line);

        // Assert
        var statement = source.Statements.ShouldHaveSingleItem();
        statement.Label.ShouldBe(expected);
        statement.Text.ShouldBe("CONTINUE");
    }

    [Fact]
    public void Read_WhenCommentsSurroundStatements_ShouldAttachEachToItsPlace()
    {
        // Arrange
        string[] lines =
        [
            "C     Before the first.",
            "      CALL FOO ( A,",
            "C     Between the lines.",
            "     .           B )",
            string.Empty,
            "C     Before the second.",
            "      RETURN",
            "C     After the last.",
        ];

        // Act
        var source = Read(lines);

        // Assert
        source.Statements.Count.ShouldBe(2);
        source.Statements[0].LeadingComments.ShouldBe(["C     Before the first."]);
        source.Statements[0].InteriorComments.ShouldBe(["C     Between the lines."]);
        source.Statements[1].LeadingComments.ShouldBe([string.Empty, "C     Before the second."]);
        source.Statements[1].InteriorComments.ShouldBeEmpty();
        source.TrailingComments.ShouldBe(["C     After the last."]);
    }

    [Fact]
    public void Read_WhenTextRunsPastColumn72_ShouldIgnoreTheSequenceField()
    {
        // Arrange
        var line = "      X = 1".PadRight(FixedFormLine.LastSignificantColumn) + "SEQ00010";

        // Act
        var source = Read(line);

        // Assert
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe("X = 1");
    }

    [Fact]
    public void Read_WhenAHollerithConstantIsContinued_ShouldPadTheShortLineToColumn72()
    {
        // Arrange: the first line ends at column 23, so 49 blanks belong
        // to the constant, between the five characters typed before them
        // and the eight of the next line.
        string[] lines =
        [
            "      CALL S ( 62HABCDE",
            "     .12345678, 62 )",
        ];

        // Act
        var source = Read(lines);

        // Assert
        var expected = "CALL S ( 62HABCDE" + new string(' ', 49) + "12345678, 62 )";
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe(expected);
    }

    [Theory]
    [InlineData("      CALL S ( 9HDON'T STOP, 9 ) ! and no more", "CALL S ( 9HDON'T STOP, 9 )", "! and no more")]
    [InlineData("      CALL S ( 5HA ! B, 5 )", "CALL S ( 5HA ! B, 5 )", null)]
    [InlineData("      X = 3H'!'", "X = 3H'!'", null)]
    [InlineData("      DATA A / 2 * 2H!!/", "DATA A / 2 * 2H!!/", null)]
    [InlineData("      REAL*4 H ! the height", "REAL*4 H", "! the height")]
    public void Read_WhenMarksStandAmongTheCharactersOfAHollerithConstant_ShouldTakeThemAsCharacters(string line, string expected, string? comment)
    {
        // Act
        var statement = Read([line]).Statements.ShouldHaveSingleItem();

        // Assert
        statement.Text.ShouldBe(expected);
        statement.InteriorComments.ShouldBe(comment is null ? [] : [comment]);
    }

    [Theory]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENTH + EIGHTH", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENTH+ LAST", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENTH    )", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENTH   AND ALSO 12345", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENT)01550005", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH + SIXTH + SEVENTH QAG 0010", 1)]
    [InlineData("      TOTAL = FIRST + SECOND + THIRD + FOURTH + FIFTH ! and a comment that is long", 0)]
    [InlineData("C     A comment that is long enough to go past the last column that is read, at 72", 0)]
    [InlineData("      TOTAL = FIRST", 0)]
    public void Read_WhenALineOfAStatementHasSomethingPastColumn72InAFileThatIsNoDeck_ShouldCountIt(string line, int expected)
    {
        // Act: one line of two has something there, which is not most.
        var source = Read(line, "      END");

        // Assert
        source.CutLines.ShouldBe(expected);
        source.FirstCutLine.ShouldBe(expected);
    }

    [Theory]
    [InlineData("DGEFA", "DGEFA", "DGEFA", 0, 0)]
    [InlineData("00010001", "00020001", "00030001", 0, 0)]
    [InlineData("MOD3 *", "", "REV A.", 0, 0)]
    [InlineData("", "", "00030001", 1, 3)]
    [InlineData("+ MORE", "", "", 1, 1)]
    [InlineData("DGEFA", "DGEFA   AND MORE", "DGEFA", 1, 2)]
    public void Read_WhenLinesHaveSomethingInTheColumnsOfACardsNumber_ShouldTakeTheFileForADeckWhereMostHave(
        string first, string second, string third, int expected, int expectedLine)
    {
        // Arrange: three lines of statements, each filled to column 72.
        static string Line(string text, string past) => text.PadRight(72) + past;

        // Act
        var source = Read(Line("      SUBROUTINE S", first), Line("      X = 1", second), Line("      END", third));

        // Assert
        source.CutLines.ShouldBe(expected);
        source.FirstCutLine.ShouldBe(expectedLine);
    }

    [Fact]
    public void Read_WhenCharacterConstantIsContinued_ShouldPadTheShortLineToColumn72()
    {
        // Arrange
        string[] lines =
        [
            "      S = 'AB",
            "     .CD'",
        ];

        // Act
        var source = Read(lines);

        // Assert
        // The first line ends at column 13, so 59 blanks belong to the constant.
        var expected = "S = 'AB" + new string(' ', 59) + "CD'";
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe(expected);
    }

    [Fact]
    public void Read_WhenDoubledApostropheIsInConstant_ShouldNotTreatTheLineAsOpen()
    {
        // Arrange
        string[] lines =
        [
            "      S = 'IT''S' //",
            "     .    'OK'",
        ];

        // Act
        var source = Read(lines);

        // Assert
        source.Statements.ShouldHaveSingleItem().Text.ShouldBe("S = 'IT''S' //    'OK'");
    }

    [Fact]
    public void Read_WhenContinuationHasNoStatement_ShouldThrow()
    {
        // Arrange
        string[] lines =
        [
            "C     A comment.",
            "     .    X = 1",
        ];

        // Act & Assert
        var exception = Should.Throw<FortranFixedFormSyntaxException>(() => Read(lines));
        exception.Line.ShouldBe(2);
    }

    [Fact]
    public void Read_WhenLabelFieldHasALetter_ShouldThrow()
    {
        // Act & Assert
        var exception = Should.Throw<FortranFixedFormSyntaxException>(() => Read("  X   Y = 1"));
        exception.Line.ShouldBe(1);
    }

    [Fact]
    public void Read_WhenSourceIsEmpty_ShouldReturnNothing()
    {
        // Act
        var source = Read();

        // Assert
        source.Statements.ShouldBeEmpty();
        source.TrailingComments.ShouldBeEmpty();
    }

    private static SourceStatements Read(params string[] lines)
    {
        using var reader = new StringReader(string.Join('\n', lines));
        return FixedFormReader.Read(reader);
    }
}
