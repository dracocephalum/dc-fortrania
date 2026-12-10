using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>IMPLICIT</c> with types: the letters a unit gives a type, which a
/// name takes that begins with one and is declared by no statement, a
/// function and a constant among them. The expected lines are what the
/// reference compiler's program printed.
/// </summary>
public class CSharpEmitterImplicitTests
{
    private const string Source =
        """
              PROGRAM IMP
              IMPLICIT DOUBLE PRECISION (A-H,O-R,T-X,Z), LOGICAL (L)
              IMPLICIT CHARACTER*6 (S), COMPLEX (Y)
              INTEGER ALPHA
              EXTERNAL DFUN
              X = 1.0D0 / 3.0D0
              ALPHA = 7
              BETA = ALPHA / 2
              K = 7 / 2
              LFLAG = X .GT. 0.3D0
              SNAME = 'abcdefgh'
              Y = (1.5, 2.5)
              Y = Y * Y
              PRINT '(A,F20.17,I3,F5.1,I3,L2)', 'types ', X, ALPHA, BETA, K,
             $   LFLAG
              PRINT '(3A,2F7.2)', '[', SNAME, ']', Y
              Z = DFUN ( X ) + FTWO ( 2.0D0 ) + ISQ ( 3 )
              PRINT '(A,F20.16)', 'functions ', Z
              CALL SUB ( X, K )
              PRINT '(A,F20.16,I4)', 'sub ', X, K
              END
              FUNCTION DFUN ( A )
              IMPLICIT REAL*8 (A-H,O-Z)
              DFUN = A * 3.0D0
              END
              FUNCTION FTWO ( A )
              IMPLICIT DOUBLE PRECISION (A-Z)
              STF ( Q ) = Q * Q + HALF
              HALF = 0.5D0
              FTWO = STF ( A )
              END
              FUNCTION ISQ ( N )
              IMPLICIT INTEGER (A-Z)
              PARAMETER ( TWO = 2 )
              DIMENSION W(3)
              W(3) = N ** TWO
              ISQ = W(3) / 2
              END
              SUBROUTINE SUB ( V, N )
              IMPLICIT INTEGER*4 (V), REAL (N)
              DOUBLE PRECISION V
              INTEGER N
              V = V + 1 / 3
              N = N + NINT ( 0.6 )
              VCOUNT = 7 / 2
              NFRAC = 0.5
              PRINT '(A,I3,F5.2)', 'inner ', VCOUNT, NFRAC
              END
        """;

    private static readonly string[] Expected =
    [
        "types  0.33333333333333331  7  3.0  3 T",
        "[abcdef]  -4.00   7.50",
        "functions   9.5000000000000000",
        "inner   3 0.50",
        "sub   0.3333333333333333   4",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().IMP();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenUnitsGiveLettersATypeByImplicit_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenALetterIsGivenAType_ShouldGiveItToTheNamesNoStatementDeclares()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      IMPLICIT DOUBLE PRECISION (A-H,O-W), INTEGER*4 (X)|      REAL B|      A = 1|      B = 2|      XN = 3|      N = 4"))[0];

        // Assert
        translated.ShouldContain("double a");
        translated.ShouldContain("float b");
        translated.ShouldContain("int xn");
        translated.ShouldContain("int n");
    }

    [Fact]
    public void Emit_WhenTheStatementStandsAfterOtherDeclarations_ShouldStillCountForTheWholeUnit()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      DIMENSION W(3)|      IMPLICIT DOUBLE PRECISION (W)|      W(1) = 1"))[0];

        // Assert
        translated.ShouldContain("double* w");
    }

    [Theory]
    [InlineData("      IMPLICIT REAL (A-C), INTEGER (C)", "The letter C is given a type by IMPLICIT twice.")]
    [InlineData("      IMPLICIT NONE|      IMPLICIT REAL (A)", "The program unit says IMPLICIT NONE and gives letters a type by IMPLICIT, and it is one or the other.")]
    [InlineData("      IMPLICIT REAL (A)|      IMPLICIT NONE", "The program unit says IMPLICIT NONE and gives letters a type by IMPLICIT, and it is one or the other.")]
    [InlineData("      IMPLICIT REAL (Z-A)", "The letters Z-A of an IMPLICIT statement are not in order.")]
    [InlineData("      IMPLICIT REAL (AB)", "'AB' stands where an IMPLICIT statement has one letter.")]
    [InlineData("      IMPLICIT WHOLE (A)", "'WHOLE' is not a type an IMPLICIT statement can give.")]
    [InlineData("      IMPLICIT REAL A", "'REALA' is not a type an IMPLICIT statement can give.")]
    [InlineData("      IMPLICIT REAL*4 A", "An opening parenthesis is expected before the letters of an IMPLICIT statement.")]
    [InlineData("      IMPLICIT REAL*16 (A-C)", "the letters A-C is declared REAL*16, which is not supported")]
    public void Emit_WhenAnImplicitStatementIsWrong_ShouldSayHow(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body + "|      X = 1"))).Message.ShouldContain(expected);
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
