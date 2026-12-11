using Shouldly;

namespace Dracocephalum.Fortrania.Conformance.Tests;

public class SuiteReportTests
{
    [Fact]
    public void Compare_WhenBothPrintTheSameWithOtherLineEndings_ShouldSayTheyAreTheSame()
    {
        // Arrange
        var reference = new ProcessOutcome(0, " one\r\n two\r\n", string.Empty, false);
        var translated = new ProcessOutcome(0, " one\n two\n", "what a program says of itself is not compared", false);

        // Act
        var outcome = SuiteReport.Compare("FM001", reference, translated);

        // Assert
        outcome.ShouldBe(new ProgramOutcome("FM001", true, 2, string.Empty));
    }

    [Theory]
    [InlineData(" one\n two\n three\n", " one\n 2\n three\n", 0, 0, false, "line 2 of 3 is the first that differs")]
    [InlineData(" one\n two\n", " one\n", 0, 0, false, "line 2 of 2 is the first that differs")]
    [InlineData(" one\n", " one\n more\n", 0, 0, false, "line 2 of 1 is the first that differs")]
    [InlineData(" one \n", " one\n", 0, 0, false, "line 1 of 1 is the first that differs")]
    [InlineData(" one\n", " one\n", 0, 3, false, "it ends with 3, and the reference compiler's build with 0")]
    [InlineData(" one\n", " one\n", 0, -1, true, "the translation ran too long and was stopped")]
    public void Compare_WhenTheTwoDiffer_ShouldSayWhereFirst(string printed, string printedHere, int status, int statusHere, bool hasTimedOut, string expected)
    {
        // Act
        var outcome = SuiteReport.Compare(
            "FM002", new ProcessOutcome(status, printed, string.Empty, false), new ProcessOutcome(statusHere, printedHere, string.Empty, hasTimedOut));

        // Assert
        outcome.IsSame.ShouldBeFalse();
        outcome.Difference.ShouldBe(expected);
    }

    [Theory]
    [InlineData(-1073741571, -1073741571, "", "")]
    [InlineData(-1073741571, 0, "", " one\n")]
    [InlineData(139, 139, " one\n", " one\n")]
    public void Compare_WhenTheReferenceCompilersBuildEndedByAFault_ShouldNotTakeTheTwoToAgreeWhateverTheTranslationDid(int status, int statusHere, string printed, string printedHere)
    {
        // Act: both run their stack out, say, and print nothing.
        var outcome = SuiteReport.Compare(
            "FM003", new ProcessOutcome(status, printed, string.Empty, false), new ProcessOutcome(statusHere, printedHere, string.Empty, false));

        // Assert
        outcome.IsSame.ShouldBeFalse();
        outcome.Difference.ShouldBe($"the reference compiler's build ended by a fault, {status}, and the translation with {statusHere}");
    }

    [Fact]
    public void Write_WhenSomeProgramsDiffer_ShouldNameThemAndCountTheRest()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        ProgramOutcome[] outcomes =
        [
            new("FM001", true, 30, string.Empty),
            new("FM002", false, 12, "line 4 of 12 is the first that differs"),
            new("FM003", true, 1200, string.Empty),
        ];

        // Act
        SuiteReport.Write(output, outcomes);

        // Assert
        output.ToString().ShouldBe(
            "FM002: line 4 of 12 is the first that differs.\n"
            + "2 of 3 programs print what the reference compiler's builds print, 1230 lines.\n");
    }
}
