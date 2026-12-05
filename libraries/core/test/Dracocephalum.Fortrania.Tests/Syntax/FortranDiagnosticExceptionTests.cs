using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Emit;
using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

/// <summary>
/// What the translator catches to report a fault of the source as a
/// message, whichever stage found it.
/// </summary>
public class FortranDiagnosticExceptionTests
{
    [Fact]
    public void Line_WhenAStageSaysWhereTheSourceIsAtFault_ShouldBeTheBasesWhicheverStageItIs()
    {
        // Arrange
        FortranDiagnosticException[] thrown =
        [
            new FortranFixedFormSyntaxException(3, "a continuation with nothing to continue."),
            new FortranSyntaxException(4, "a constant that never ends."),
            new FortranAnalysisException(5, "common.inc", "a name declared twice."),
            new FortranUnsupportedConstructException(6, "COMPLEX variables"),
        ];

        // Act
        var lines = thrown.Select(exception => exception.Line);
        var messages = thrown.Select(exception => exception.Message);

        // Assert
        lines.ShouldBe([3, 4, 5, 6]);
        messages.ShouldBe(
        [
            "Line 3: a continuation with nothing to continue.",
            "Line 4: a constant that never ends.",
            "Line 5 of include file 'common.inc': a name declared twice.",
            "Line 6: COMPLEX variables cannot be translated yet.",
        ]);
    }
}
