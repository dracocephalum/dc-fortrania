using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Small forms that are not FORTRAN 77's and that libraries otherwise
/// written in it use: <c>EXIT</c> and <c>CYCLE</c>, a length in
/// parentheses after <c>CHARACTER</c>, and a comment that begins with an
/// exclamation mark anywhere on a line. With them a name that begins with
/// E or D directly after a length, which the lexer reads as a number. The
/// expected lines are what the reference compiler's program printed.
/// </summary>
public class CSharpEmitterSmallFormTests
{
    private const string Source =
        """
              PROGRAM SMALL
              ! A comment that begins anywhere on its line.
              INTEGER I, J, N, FOUND
              CHARACTER(8) NAME
              CHARACTER(LEN=4) TAG, WORD*6
              CHARACTER(1) C(3)
              REAL*8 E1, D2, X
              COMPLEX*16 D12, E3
              N = 0   ! one after a statement
              FOUND = 0
              DO I = 1, 10
                 IF ( MOD ( I, 2 ) .EQ. 0 ) CYCLE
                 IF ( I .GT. 7 ) EXIT
                 N = N + I
              END DO
              PRINT '(A,2I4)', 'odd to seven', N, I
              ! The innermost loop is the one left.
              DO 20 I = 1, 4
                 DO 10 J = 1, 4
                    IF ( J .EQ. I ) CYCLE
                    IF ( I * J .EQ. 6 ) THEN
                       FOUND = 10 * I + J
                       EXIT
                    END IF
                    N = N + 1
           10    CONTINUE
                 IF ( FOUND .NE. 0 ) EXIT
           20 CONTINUE
              PRINT '(A,4I4)', 'found', FOUND, I, J, N
              I = 0
              DO WHILE ( .TRUE. )
                 I = I + 1
                 IF ( I .LT. 3 ) CYCLE
                 IF ( I .EQ. 5 ) EXIT
              END DO
              PRINT '(A,I4)', 'while', I
              NAME = 'a ! in it'
              TAG = "it's"
              WORD = 'sixsix'
              C(1) = 'x'
              C(2) = '!'
              C(3) = 'z'
              PRINT '(7A)', NAME, '|', TAG, '|', WORD, '|', C   ! and here
              E1 = 1.5D0
              D2 = 2.5D0
              X = E1 * D2
              D12 = (1.0D0, 2.0D0)
              E3 = D12 * D12
              PRINT '(A,F8.3,2F8.2)', 'lengths', X, E3
              PRINT 30
           30 FORMAT ( 1X, 4HA!B!, 1X, 'c!d' )   ! kept whole
              END
        """;

    private static readonly string[] Expected =
    [
        "odd to seven  16   9",
        "found  23   2   3  20",
        "while   5",
        "a ! in i|it's|sixsix|x",
        "!z",
        "lengths   3.750   -3.00    4.00",
        " A!B! c!d",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().SMALL();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramUsesTheSmallFormsOfFortran90_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenALoopHasAnExitAndACycle_ShouldWriteEachAsAJumpToALabelOfTheLoop()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTEGER I, N|      N = 0|      DO I = 1, 9|         IF ( I .EQ. 2 ) CYCLE|         IF ( I .EQ. 5 ) EXIT|         N = N + I|      END DO|      N = N + 1|      DO I = 1, 3|         N = N + I|      END DO"))[0];

        // Assert: the labels are written for the loop that has the
        // statements, and for no other.
        translated.ShouldContain("goto _cycle1;");
        translated.ShouldContain("goto _exit1;");
        translated.ShouldContain("_cycle1: ;");
        translated.ShouldContain("_exit1: ;");
        translated.ShouldNotContain("_cycle2");
        translated.ShouldNotContain("_exit2");
    }

    [Theory]
    [InlineData("      EXIT", "EXIT is in no DO loop.")]
    [InlineData("      CYCLE", "CYCLE is in no DO loop.")]
    public void Emit_WhenAnExitOrACycleIsInNoLoop_ShouldSaySo(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenVariablesAreNamedExitAndCycle_ShouldTakeAnAssignmentToThemForAnAssignment()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTEGER EXIT, CYCLE|      EXIT = 1|      CYCLE = EXIT + 1"))[0];

        // Assert
        translated.ShouldContain("exit = 1;");
        translated.ShouldContain("cycle = exit + 1;");
    }

    [Theory]
    [InlineData("      REAL*8 E1, D2|      E1 = 1|      D2 = E1", "double e1")]
    [InlineData("      COMPLEX*16 D12|      D12 = 1", "FortranDoubleComplex d12")]
    [InlineData("      REAL*4 E1X ( 3 )|      E1X(1) = 1", "float* e1x")]
    [InlineData("      CHARACTER*8 E2|      E2 = 'A'", "byte* e2")]
    public void Emit_WhenANameStartingWithEOrDFollowsALength_ShouldDeclareTheNameWithTheLength(string body, string expected)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(body))[0];

        // Assert
        translated.ShouldContain(expected);
    }

    [Theory]
    [InlineData("      CHARACTER(8) A|      A = 'x'", 8)]
    [InlineData("      CHARACTER(LEN=12) A|      A = 'x'", 12)]
    [InlineData("      CHARACTER ( LEN = 3 ) A, B*5|      A = 'x'|      B = A", 3)]
    public void Emit_WhenACharacterLengthIsInParentheses_ShouldTakeItAsTheLength(string body, int length)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(body))[0];

        // Assert
        translated.ShouldContain($"a, {length},");
    }

    [Theory]
    [InlineData("      SUBROUTINE S|      INTEGER I|      I = 1|      END SUBROUTINE S|")]
    [InlineData("      SUBROUTINE S|      INTEGER I|      I = 1|      END SUBROUTINE|")]
    [InlineData("      INTEGER FUNCTION S ( )|      INTEGER I|      I = 1|      S = I|      END FUNCTION S|")]
    [InlineData("      PROGRAM S|      INTEGER I|      I = 1|      END PROGRAM S|")]
    public void Emit_WhenAUnitEndsWithItsKindAndName_ShouldTakeItForItsEnd(string source)
    {
        // Act
        var translated = TranslatedProgram.Translate(source.Replace('|', (char)10))[0];

        // Assert
        translated.ShouldContain("i = 1;");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
