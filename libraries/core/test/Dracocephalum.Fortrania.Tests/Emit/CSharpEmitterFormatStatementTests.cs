using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>FORMAT</c> statements: a format that statements name by a label,
/// with text after a count and an <c>H</c> and between quotation marks.
/// The expected lines are what the reference compiler's program printed.
/// </summary>
public class CSharpEmitterFormatStatementTests
{
    private const string Quote = "\"";

    private const string Source =
        """
              PROGRAM FMT
              INTEGER I, N(3), K
              DOUBLE PRECISION X
              CHARACTER*8 NAME
              CHARACTER*40 LINE
              LOGICAL OK
              DATA N / 1, 22, 333 /
              X = 3.14159265358979D0
              NAME = 'widget'
              WRITE (*,100) NAME, X
              WRITE (6,110) ( N(I), I = 1, 3 )
              PRINT 120, X, -X
              WRITE (*,130)
              WRITE (*,140) N
              PRINT 150
              WRITE (UNIT=*, FMT=160) 'quoted', N(2)
        C     A format is read with as it is written with, and one statement
        C     may serve several.
              LINE = '   42  7.5 T'
              READ (LINE,170) K, X, OK
              WRITE (*,170) K, X, OK
              WRITE (LINE,110) N
              READ (LINE,110) N(3), N(2), N(1)
              PRINT 110, N
        C     A format that is run through again for the items left over.
              WRITE (*,180) ( I * I, I = 1, 7 )
          100 FORMAT ( 1X, A, ' = ', F10.5 )
          110 FORMAT ( 3I5 )
          120 FORMAT ( 1X, 2E15.7 )
          130 FORMAT ( 1X, 11HHELLO WORLD, 3X, 14HIT'S (QUOTED), , 2H!! )
          140 FORMAT ( 1X, 'N =', 3 ( 1X, I4 ), / 1X, 'done' )
          150 FORMAT ( 1X, 'a format', 1X,
             .         'on two lines' )
          160 FORMAT ( 1X, "a ""mark"" and it's ", A, I4 )
          170 FORMAT ( I5, F5.1, L2 )
          180 FORMAT ( 1X, 'squares', 3I4, / ( 8X, 3I4 ) )
              END
        """;

    private static readonly string[] Expected =
    [
        " widget   =    3.14159",
        "    1   22  333",
        "   0.3141593E+01 -0.3141593E+01",
        " HELLO WORLD   IT'S (QUOTED),!!",
        " N =    1   22  333",
        " done",
        " a format on two lines",
        " a " + Quote + "mark" + Quote + " and it's quoted  22",
        "   42  7.5 T",
        "  333   22    1",
        " squares   1   4   9",
        "          16  25  36",
        "          49",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "|";
                context.GetOrCreate<Library>().FMT();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenStatementsNameFormatStatementsByLabel_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenAFormatIsALabel_ShouldPassTheTextOfItsFormatStatement()
    {
        // Act
        var translated = string.Join('|', TranslatedProgram.Translate(Source));

        // Assert: the format is the constant it could have been written
        // as, and the FORMAT statement itself leaves no statement behind.
        translated.ShouldContain("( 3I5 )");
        translated.ShouldContain("11HHELLO WORLD");
        translated.ShouldNotContain("L110:");
    }

    [Fact]
    public void Emit_WhenAnArrayIsNamedFormat_ShouldTakeAnAssignmentToItsElementForAnAssignment()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTEGER FORMAT(3)|      FORMAT(2) = 5|      FORMAT ( 1 ) = FORMAT ( 2 )"))[0];

        // Assert
        translated.ShouldContain("format[1] = 5;");
        translated.ShouldContain("format[0] = format[1];");
    }

    [Theory]
    [InlineData("      PRINT 100, 1", "The format is the label 100, and no FORMAT statement of the unit has it.")]
    [InlineData("      FORMAT ( I5 )", "A FORMAT statement has no label, so nothing can name it.")]
    [InlineData("      INTEGER K|      ASSIGN 10 TO K|      PRINT K, 1|   10 FORMAT ( I5 )", "a format given by an integer variable")]
    public void Emit_WhenAFormatCannotBeFound_ShouldSayWhy(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenTheFormatIsACharacterArrayNamedWhole_ShouldPassItsElementsEndToEnd()
    {
        // Act
        var translated = TranslatedProgram.Translate(
            "      SUBROUTINE S ( N )|      INTEGER N|      CHARACTER*5 PARTS(4)|      WRITE ( 6, PARTS ) N|      WRITE ( 6, PARTS(2) ) N|      END|".Replace('|', (char)10))[0];

        // Assert
        translated.ShouldContain("new(parts, 20)");
        translated.ShouldContain("new(parts + 1 * 5, 5)");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
