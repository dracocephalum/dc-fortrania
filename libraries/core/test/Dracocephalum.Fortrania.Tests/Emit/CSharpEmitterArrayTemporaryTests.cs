using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Statements over arrays that want a temporary array: what a program of
/// them writes set against what the reference compiler's program wrote,
/// that the memory taken is given back, the statements as they are
/// written, and what is refused.
/// </summary>
public class CSharpEmitterArrayTemporaryTests
{
    private const string Driver =
        """
            public static string Report()
            {
                var path = System.IO.Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".txt");
                var log = System.Text.Encoding.UTF8.GetBytes(path);
                using (var library = new Standalone())
                {
                    fixed (byte* report = log)
                    {
                        library.TMPS(report, log.Length);
                    }

                    if (!library.Context.DynamicLayoutArena.IsEmpty)
                    {
                        return "The arena of frames holds a frame after the call.";
                    }
                }

                var text = System.IO.File.ReadAllText(path);
                System.IO.File.Delete(path);
                return text;
            }
        """;

    [Fact]
    public void Run_WhenStatementsOverArraysWantMemoryOfTheirOwn_ShouldDoAsTheReferenceCompilersProgramAndGiveTheMemoryBack()
    {
        // Arrange
        var program = TranslatedProgram.Compile(ArrayTemporarySample.Source, Driver);

        // Act
        var report = program.Run<string>("Report").ReplaceLineEndings("\n").Split('\n');

        // Assert
        report.ShouldBe([.. ArrayTemporarySample.ExpectedReport.ReplaceLineEndings("\n").Split('\n').Select(line => line[..^1]), string.Empty]);
    }

    [Fact]
    public void Emit_WhenASectionIsStoredToFromAnEarlierSectionOfItself_ShouldWorkTheValuesOutIntoATemporaryArrayFirst()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      S ( 2:5 ) = S ( 1:4 )"))[0];

        // Assert: taken from the arena of frames where the statement is,
        // and given back after it.
        translated.ShouldContain("double* t_2 = null;");
        translated.ShouldContain("var t_2_mark = _context.DynamicLayoutArena.GetMark();");
        translated.ShouldContain("t_2 = (double*)_context.DynamicLayoutArena.Take((long)4 * 8);");
        translated.ShouldContain("_context.DynamicLayoutArena.Release(t_2_mark);");
    }

    [Fact]
    public void Emit_WhenWhatTransferGivesIsAnArgument_ShouldPassATemporaryArrayWithTheStorageCopied()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      CALL SHOW ( N, TRANSFER ( S ( 1:2*N ), (/ (ZERO, ZERO) /), N ) )"))[0];

        // Assert
        translated.ShouldContain("FortranDoubleComplex* t_1 = null;");
        translated.ShouldContain("t_1 = (FortranDoubleComplex*)_context.DynamicLayoutArena.Take((long)n * 16);");
        translated.ShouldContain("Buffer.MemoryCopy(&s[0], &t_1[0], (long)n * 16, Math.Min((long)n * 16, (long)(2 * n) * 8));");
        translated.ShouldContain("_context.DynamicLayoutArena.Release(t_1_mark);");
    }

    [Theory]
    [InlineData("      S ( 1:2 ) = TRANSFER ( S ( 3:4 ), S )", "TRANSFER is taken with its size given")]
    [InlineData("      S ( 1:2 ) = TRANSFER ( ZERO, S, 2 )", "TRANSFER is taken of an array or a section of one")]
    [InlineData("      S ( 1:2 ) = TRANSFER ( S ( 1:4:2 ), S, 2 )", "TRANSFER is taken of elements that lie together in one dimension")]
    [InlineData("      N = TRANSFER ( S ( 1:1 ), N, 1 )", "TRANSFER stands where it is not handled yet")]
    [InlineData("      S ( 1:2 ) = (/ S ( 3:4 ), ZERO /)", "An array among the values of an array constructor is not handled yet")]
    [InlineData("      N = SIZE ( (/ 1, 2 /) )", "An array constructor stands where it is not handled yet")]
    [InlineData("      CALL SHOW ( *10, (/ 1, 2 /) )|   10 CONTINUE", "has an array worked out among its arguments and labels to return to")]
    [InlineData("      S ( 1:1 ) = (/ ( N, ZERO ) /)", "N is a part of a complex constant, and is not a named constant that is a number.")]
    public void Emit_WhenAnArrayWorkedOutIsOfAKindNotHandled_ShouldSayWhich(string statement, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(statement))).Message.ShouldContain(expected);
    }

    private static string Unit(string statement) =>
        ("      SUBROUTINE TRY|      DOUBLE PRECISION S ( 9 ), ZERO|      INTEGER N, SIZE|      PARAMETER ( ZERO = 0.0D0 )|      EXTERNAL SIZE|"
            + statement + "|      END|").Replace('|', (char)10);
}
