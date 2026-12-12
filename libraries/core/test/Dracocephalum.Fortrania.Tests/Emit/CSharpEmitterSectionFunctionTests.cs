using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The functions that give one value from all of a section of an array,
/// <c>MAXLOC</c> and its like: what a program of them writes set against
/// what the reference compiler's program wrote, the call as it is
/// written, and what is refused.
/// </summary>
public class CSharpEmitterSectionFunctionTests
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
                        library.SECS(report, log.Length);
                    }
                }

                var text = System.IO.File.ReadAllText(path);
                System.IO.File.Delete(path);
                return text;
            }
        """;

    [Fact]
    public void Run_WhenTheLargestOfSectionsAndItsPlaceAreAskedFor_ShouldDoAsTheReferenceCompilersProgram()
    {
        // Arrange
        var program = TranslatedProgram.Compile(SectionFunctionSample.Source, Driver);

        // Act
        var report = program.Run<string>("Report").ReplaceLineEndings("\n").Split('\n');

        // Assert
        report.ShouldBe([.. SectionFunctionSample.ExpectedReport.ReplaceLineEndings("\n").Split('\n').Select(line => line[..^1]), string.Empty]);
    }

    [Theory]
    [InlineData("      K = MAXLOC ( WORK ( (N+J):(2*N) ), 1 )", "k = MaxLocation(&work[(n + j) - 1], (2 * n) - (n + j) + 1, 1);")]
    [InlineData("      K = MINLOC ( WORK ( 1:9 ), 1 )", "k = MinLocation(&work[0], 9, 1);")]
    [InlineData("      D = MAXVAL ( Q ( J, 1:N ) )", "d = MaxValue(&q[j - 1], n, 4);")]
    [InlineData("      D = MINVAL ( Q ( 2:4, J ) )", "d = MinValue(&q[j * 4 - 3], 3, 1);")]
    [InlineData("      D = MAXVAL ( WORK ( 9:1:-2 ) )", "d = MaxValue(&work[8], 5, -2);")]
    public void Emit_WhenAFunctionIsOverASection_ShouldGiveTheRuntimeItsFirstElementItsCountAndItsStride(string statement, string expected)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(statement))[0];

        // Assert
        translated.ShouldContain(expected);
    }

    [Theory]
    [InlineData("      K = MAXLOC ( WORK ( 1:9 ) )", "MAXLOC with no dimension gives an array of places, which is not handled yet")]
    [InlineData("      K = MAXLOC ( Q ( 1:4, 1:4 ), 2 )", "MAXLOC is taken over one dimension with nothing left out")]
    [InlineData("      D = MAXVAL ( Q ( 1:4, 1:4 ) )", "MAXVAL over more than one dimension is not handled yet.")]
    [InlineData("      D = MINVAL ( Q )", "MINVAL over more than one dimension is not handled yet.")]
    [InlineData("      D = MAXVAL ( ABS ( WORK ( 1:9 ) ) )", "MAXVAL of an expression of arrays is not handled yet")]
    [InlineData("      D = MAXVAL ( D )", "MAXVAL is taken of an array or a section of one.")]
    public void Emit_WhenAFunctionOverAnArrayIsOfAKindNotHandled_ShouldSayWhich(string statement, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(statement))).Message.ShouldContain(expected);
    }

    private static string Unit(string statement) =>
        ("      SUBROUTINE TRY|      DOUBLE PRECISION WORK ( 20 ), Q ( 4, 4 ), D|      INTEGER N, J, K|" + statement + "|      END|").Replace('|', (char)10);
}
