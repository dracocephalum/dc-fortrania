using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Statements over arrays, which are written as the loops they stand for:
/// what a program of them writes set against what the reference compiler's
/// program wrote, the loops as they are written, and what is refused.
/// </summary>
public class CSharpEmitterArrayStatementTests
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
                        library.ARRS(report, log.Length);
                    }
                }

                var text = System.IO.File.ReadAllText(path);
                System.IO.File.Delete(path);
                return text;
            }
        """;

    [Fact]
    public void Run_WhenStatementsAreOverArrays_ShouldDoAsTheReferenceCompilersProgram()
    {
        // Arrange
        var program = TranslatedProgram.Compile(ArrayStatementSample.Source, Driver);

        // Act
        var report = program.Run<string>("Report").ReplaceLineEndings("\n").Split('\n');

        // Assert
        report.ShouldBe([.. ArrayStatementSample.ExpectedReport.ReplaceLineEndings("\n").Split('\n').Select(line => line[..^1]), string.Empty]);
    }

    [Fact]
    public void Emit_WhenASectionIsSetToAnExpressionOfSections_ShouldWriteALoopOverTheSubscriptsStoredTo()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      DOUBLE PRECISION Z ( 10, 6 )|      INTEGER I, J, C, D|      Z ( I:J, C ) = Z ( I:J, C ) + Z ( I:J, D )"))[0];

        // Assert
        translated.ShouldContain("for (i_1 = i; i_1 <= _last");
        translated.ShouldContain("z[i_1 + c * 10 - 11] = z[i_1 + c * 10 - 11] + z[i_1 + d * 10 - 11];");
    }

    [Fact]
    public void Emit_WhenAnElementOfWhatIsStoredToStandsOnTheRight_ShouldReadItOnceBeforeTheLoop()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      DOUBLE PRECISION A ( 6, 6 ), Q ( 4, 4 )|      INTEGER K, L, M|      A ( K:L, M ) = A ( K, M ) * Q ( 1, 1:4 )"))[0];

        // Assert: the first element of the column is stored at the first
        // turn, and every turn is to have what it was before.
        translated.ShouldContain("t_2 = a[k + m * 6 - 7];");
        translated.ShouldContain("= t_2 * q[");
    }

    [Fact]
    public void Emit_WhenAWholeArrayIsSetToASectionOfAsManyElements_ShouldTakeItWhateverTheSubscriptsAre()
    {
        // Act: two by three on both sides, whatever I is.
        var translated = TranslatedProgram.Translate(Unit("      DOUBLE PRECISION H ( 2, 3 ), B ( 6, 6 )|      INTEGER I|      H = B ( I-1:I, I-2:I )"))[0];

        // Assert
        translated.ShouldContain("for (i_2 = 1; i_2 <= 3; i_2 += 1)");
        translated.ShouldContain("for (i_1 = 1; i_1 <= 2; i_1 += 1)");
    }

    [Theory]
    [InlineData("      DOUBLE PRECISION H ( 2, 3 ), B ( 6, 6 )|      INTEGER I|      H = B ( I-1:I, I-1:I )", "B has 2 element(s) where 3 are stored to, in dimension 2 of the statement: the shapes do not agree.")]
    [InlineData("      DOUBLE PRECISION S ( 9 ), T ( 9 )|      INTEGER I|      S ( I:I+3 ) = T ( I:I+2 )", "T has 3 element(s) where 4 are stored to, in dimension 1 of the statement: the shapes do not agree.")]
    [InlineData("      DOUBLE PRECISION S ( 9 ), T ( 9 )|      INTEGER I, J|      S ( I:J+3 ) = T ( I:J+2 )", "T has 1 element(s) fewer than are stored to, in dimension 1 of the statement: the shapes do not agree.")]
    [InlineData("      DOUBLE PRECISION H ( 2, 3 ), S ( 9 )|      H = S ( 1:2 )", "S has 1 dimension(s) here, and what is stored to has 2: the shapes do not agree.")]
    [InlineData("      DOUBLE PRECISION B ( 6, 6 )|      B ( 1:2 ) = 0", "B has 2 dimension(s), and 1 subscript(s) are written.")]
    [InlineData("      CHARACTER*4 C ( 3 )|      C ( 2:3 ) = C ( 1:2 )", "C is text, and is stored to from another section of itself, which wants a copy first; that is not handled yet for text.")]
    [InlineData("      DOUBLE PRECISION S ( * )|      S = 0", "S has no upper bound in its last dimension, so the whole of it is not known and cannot stand in a statement over arrays.")]
    [InlineData("      DOUBLE PRECISION S ( * )|      S ( 2: ) = 0", "S has no upper bound in its last dimension, so a section of it has to say where it ends.")]
    [InlineData("      DOUBLE PRECISION S ( 9 )|      INTEGER I|      DO 10 I = 1, 2|   10 S ( 1:3 ) = I", "A statement over arrays is the labelled statement a DO loop ends at, which is not handled yet")]
    [InlineData("      DOUBLE PRECISION S ( 9 ), T ( 9 ), F|      EXTERNAL F|      S ( 1:3 ) = F ( T ( 1:3 ) )", "A section of an array is given to F in a statement over arrays, which is not handled yet.")]
    [InlineData("      DOUBLE PRECISION S ( 9 ), T ( 9 )|      INTEGER I ( 3 )|      S ( 1:3 ) = T ( I ( 1:3 ) )", "An array is a subscript of T, which is not handled yet.")]
    [InlineData("      CHARACTER*4 C ( 3 )|      C ( 2:3 ) = C ( 1 ) ( 1:2 )", "Text read from C, which the statement stores to, is not handled yet.")]
    public void Emit_WhenAStatementOverArraysCannotBeWrittenAsLoops_ShouldSayWhy(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    [Theory]
    [InlineData("      DOUBLE PRECISION S ( 9 )|      S ( 1:8 ) = S ( 2:9 )")]
    [InlineData("      DOUBLE PRECISION B ( 6, 6 )|      INTEGER I|      B ( 1:3, I ) = B ( 3:5, I )")]
    [InlineData("      DOUBLE PRECISION B ( 6, 6 )|      B ( 1:3, 2 ) = B ( 1:3, 4 ) + B ( 4:6, 5 )")]
    [InlineData("      DOUBLE PRECISION B ( 6, 6 )|      INTEGER I, J|      B ( I:J, 2 ) = B ( I:J, 2 ) * 2.0D0")]
    public void Emit_WhenNoTurnReadsWhatAnEarlierTurnStored_ShouldTakeTheStatementWithNoCopy(string body)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(body))[0];

        // Assert
        translated.ShouldNotContain("DynamicLayoutArena.Take");
    }

    [Theory]
    [InlineData("      DOUBLE PRECISION S ( 9 )|      S ( 2:5 ) = S ( 1:4 )")]
    [InlineData("      DOUBLE PRECISION B ( 6, 6 )|      INTEGER I, J|      B ( 1:3, I ) = B ( J, 1:3 )")]
    [InlineData("      DOUBLE PRECISION S ( 9 ), T ( 9 )|      EQUIVALENCE ( S ( 3 ), T ( 1 ) )|      S ( 1:4 ) = T ( 1:4 )")]
    public void Emit_WhenATurnMayReadWhatAnEarlierTurnStored_ShouldWorkTheValuesOutIntoATemporaryArrayFirst(string body)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(body))[0];

        // Assert
        translated.ShouldContain("DynamicLayoutArena.Take");
        translated.ShouldContain("DynamicLayoutArena.Release");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE TRY|" + body + "|      END|").Replace('|', (char)10);
}
