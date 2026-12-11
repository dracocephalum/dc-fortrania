using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The first forms of Fortran 90 beyond the small ones: a subroutine
/// that calls itself, and declarations with attributes after the type and
/// two colons before the names. The expected lines are what the reference
/// compiler's program printed.
/// </summary>
public class CSharpEmitterRecursionTests
{
    private const string Source =
        """
              SUBROUTINE REC
              INTEGER, PARAMETER :: N = 6, M = N + 1
              INTEGER :: R, DEPTH
              DOUBLE PRECISION, DIMENSION(4) :: V
              REAL, EXTERNAL :: HALF
              INTEGER, SAVE :: KEPT
              EXTERNAL :: SHOW
              INTRINSIC :: ABS
              CHARACTER*3, DIMENSION(2) :: TAGS
              CHARACTER(LEN=5) :: WORD
              DATA V /1.0D0, 2.0D0, 3.0D0, 4.0D0/
              TAGS(1) = 'ONE'
              TAGS(2) = 'TWO'
              WORD = 'HELLO'
              KEPT = 0
              R = 0
              CALL FACT(N, R)
              PRINT *, 'FACT', N, R, M
              DEPTH = 0
              CALL DOWN(5, DEPTH)
              PRINT *, 'DEPTH', DEPTH
              CALL HANOI(4, 1, 3, 2, R)
              PRINT *, 'HANOI', R
              CALL SHOW(V, 4)
              PRINT *, HALF(3.0), ABS(-2), TAGS, WORD
              CALL SUMARR(V, 4, V(1))
              PRINT *, V(1)
              END
              RECURSIVE SUBROUTINE FACT(N, R)
              INTEGER, INTENT(IN) :: N
              INTEGER, INTENT(OUT) :: R
              INTEGER :: T
              IF (N .LE. 1) THEN
                 R = 1
              ELSE
                 CALL FACT(N - 1, T)
                 R = N * T
              END IF
              END
              RECURSIVE SUBROUTINE DOWN(N, DEPTH)
              INTEGER, INTENT(IN) :: N
              INTEGER, INTENT(INOUT) :: DEPTH
              INTEGER LOCAL(3), CALLS
              SAVE CALLS
              DATA CALLS /0/
              CALLS = CALLS + 1
              LOCAL(1) = N
              LOCAL(2) = N * 10
              LOCAL(3) = N * 100
              IF (N .GT. 0) CALL DOWN(N - 1, DEPTH)
              DEPTH = DEPTH + LOCAL(1) + LOCAL(2) + LOCAL(3)
              IF (N .EQ. 5) PRINT *, 'CALLS', CALLS
              END
              RECURSIVE SUBROUTINE HANOI(N, FROM, TO, VIA, MOVES)
              INTEGER, INTENT(IN) :: N, FROM, TO, VIA
              INTEGER, INTENT(OUT) :: MOVES
              INTEGER :: A, B
              IF (N .EQ. 0) THEN
                 MOVES = 0
                 RETURN
              END IF
              CALL HANOI(N - 1, FROM, VIA, TO, A)
              CALL HANOI(N - 1, VIA, TO, FROM, B)
              MOVES = A + B + 1
              END
              RECURSIVE SUBROUTINE SUMARR(X, N, S)
              INTEGER, INTENT(IN) :: N
              DOUBLE PRECISION, INTENT(IN) :: X(N)
              DOUBLE PRECISION, INTENT(OUT) :: S
              DOUBLE PRECISION :: REST
              IF (N .EQ. 1) THEN
                 S = X(1)
              ELSE
                 CALL SUMARR(X(2), N - 1, REST)
                 S = X(1) + REST
              END IF
              END
              SUBROUTINE SHOW(V, N)
              INTEGER N
              DOUBLE PRECISION V(N)
              PRINT '(4F6.1)', V
              END
              REAL FUNCTION HALF(X)
              REAL X
              HALF = X / 2.0
              END
        """;

    private static readonly string[] Expected =
    [
        " FACT           6         720           7",
        " CALLS           6",
        " DEPTH        1665",
        " HANOI          15",
        "   1.0   2.0   3.0   4.0",
        "   1.50000000               2 ONETWOHELLO",
        "   10.000000000000000     ",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().REC();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenSubroutinesCallThemselvesAndDeclarationsHaveAttributes_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange: recursion with a local array at every depth and a
        // variable kept across them, with an array passed on from its
        // second element, and through two calls of itself in one body.
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var written = program.Run<string>("Run");

        // Assert
        written.Split('~', StringSplitOptions.RemoveEmptyEntries).ShouldBe(Expected);
    }

    [Theory]
    [InlineData("      SUBROUTINE S ( N )|      INTEGER N|      IF ( N .GT. 0 ) CALL S ( N - 1 )|      END|", "S is an entry of this subroutine and is called inside it; FORTRAN 77 has no recursion, and the subroutine is not declared RECURSIVE.")]
    [InlineData("      RECURSIVE FUNCTION F ( N )|      INTEGER F, N|      F = N|      END|", "A RECURSIVE function is not translated yet; a RECURSIVE subroutine is.")]
    [InlineData("      SUBROUTINE S|      REAL, ALLOCATABLE :: X ( : )|      END|", "The attribute ALLOCATABLE of a declaration is not translated yet.")]
    [InlineData("      SUBROUTINE S|      INTEGER :: N = 3|      END|", "N is given a value where it is declared, which is not translated yet unless it is a PARAMETER.")]
    [InlineData("      SUBROUTINE S|      INTEGER, PARAMETER :: N|      END|", "N is declared a PARAMETER and is given no value.")]
    [InlineData("      SUBROUTINE S ( N )|      INTEGER, INTENT ( BOTH ) :: N|      END|", "IN, OUT or INOUT is expected after INTENT.")]
    public void Emit_WhenWhatIsAskedIsNotTranslated_ShouldSayWhy(string unit, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(unit.Replace('|', (char)10))).Message.ShouldContain(expected);
    }
}
