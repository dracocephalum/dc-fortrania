using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Hollerith constants outside a format: what the standard before
/// FORTRAN 77 had for text, which the libraries of that time still pass
/// to a routine and give as a value. The expected lines are what the
/// reference compiler's program printed.
/// </summary>
public class CSharpEmitterHollerithTests
{
    private const string Source =
        """
              SUBROUTINE HOL
              INTEGER I, J(3), K
              REAL R
              DOUBLE PRECISION D
              COMPLEX Z
              CHARACTER*8 C, E
              DATA I /4HABCD/, R /2HXY/, D /8H12345678/, J /3*2HZZ/
              DATA C /5HHELLO/, Z /8HREALIMAG/
              CALL SC(6HIT'S !, 6)
              CALL SI(8HABCDEFGH, 2)
              CALL SI(8Hab  cd  , 2)
              CALL SD(8HLONGWORD)
              PRINT '(A4,1X,A4,1X,A8,1X,3A4,1X,A8)', I, R, D, J, C
              PRINT '(2A4)', Z
              K = 4HWXYZ
              PRINT '(A4)', K
              K = 2HWX
              PRINT '(A4,I12)', K, K
              K = 7HTOOLONG
              R = 4HREAL
              D = 3HDBL
              PRINT '(A4,1X,A4,1X,A8)', K, R, D
              E = 3HABC
              PRINT *, '[', E, ']'
              CALL SC(26HABNORMAL RETURN FROM  QAG ,
             *  26)
              CALL SC(                                                   9HABCDE
             *FGHI, 9)
              END
              SUBROUTINE SC(M, N)
              CHARACTER*(*) M
              PRINT *, '[', M(1:N), ']'
              END
              SUBROUTINE SI(M, N)
              INTEGER M(N)
              PRINT '(2A4)', M
              END
              SUBROUTINE SD(X)
              DOUBLE PRECISION X
              PRINT '(A8)', X
              END
        """;

    private static readonly string[] Expected =
    [
        " [IT'S !]",
        "ABCDEFGH",
        "ab  cd  ",
        "LONGWORD",
        "ABCD XY   12345678 ZZ  ZZ  ZZ   HELLO   ",
        "REALIMAG",
        "WXYZ",
        "WX     538990679",
        "TOOL REAL DBL     ",
        " [ABC     ]",
        " [ABNORMAL RETURN FROM  QAG ]",
        " [ABCDEFGHI]",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().HOL();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramGivesHollerithConstantsToNumbersTextAndProcedures_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var written = program.Run<string>("Run");

        // Assert
        written.Split('~', StringSplitOptions.RemoveEmptyEntries).ShouldBe(Expected);
    }

    [Theory]
    [InlineData("      INTEGER I|      I = 4HABCD", "i = Hollerith<int>(\"ABCD\"u8);")]
    [InlineData("      INTEGER I|      I = 1HA", "i = Hollerith<int>(\"A   \"u8 /* 1HA */);")]
    [InlineData("      INTEGER I|      I = 6HABCDEF", "i = Hollerith<int>(\"ABCD\"u8 /* 6HABCDEF */);")]
    [InlineData("      DOUBLE PRECISION D|      D = 2HAB", "d = Hollerith<double>(\"AB      \"u8 /* 2HAB */);")]
    [InlineData("      COMPLEX Z|      DATA Z / 5HABCDE /", "z[0] = Hollerith<FortranComplex>(\"ABCDE   \"u8 /* 5HABCDE */);")]
    [InlineData("      LOGICAL L|      DATA L / 1HT /", "l[0] = Hollerith<int>(\"T   \"u8 /* 1HT */);")]
    public void Emit_WhenAHollerithConstantIsGiven_ShouldWriteItsCharactersAsWhatTakesThemKeepsThem(string body, string expected)
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit(body))[0];

        // Assert
        translated.ShouldContain(expected);
    }

    [Theory]
    [InlineData("      INTEGER I|      I = 'ABCD'", "The target is of type Integer, and what is assigned to it is of type Character.")]
    [InlineData("      INTEGER I|      IF ( I .EQ. 4HABCD ) I = 1", "Character")]
    [InlineData("      INTEGER I|      DATA I / 'ABCD' /", "a DATA value of another type than its variable")]
    [InlineData("      INTEGER I|      I = 9HABC", "A Hollerith constant of 9 characters has fewer after its H.")]
    public void Emit_WhenTextIsGivenToANumberOtherwise_ShouldRefuseItAsTheReferenceCompilerDoes(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
