using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The functions of Fortran 90 that libraries otherwise written in
/// FORTRAN 77 call: <c>LEN_TRIM</c>, <c>CEILING</c>, <c>FLOOR</c>,
/// <c>EXPONENT</c> and those that ask about a numeric type. The expected
/// lines are what the reference compiler's program printed.
/// </summary>
public class CSharpEmitterLaterIntrinsicTests
{
    private const string Source =
        """
              PROGRAM INQ
              INTRINSIC HUGE, CEILING, EXPONENT, LEN_TRIM
              INTEGER I, K(3)
              REAL R, RA(2)
              DOUBLE PRECISION D, ZERO, HUGENUM, DA(4)
              PARAMETER ( ZERO = 0.0D0 )
              PARAMETER ( HUGENUM = HUGE(ZERO) )
              INTEGER NBIG
              PARAMETER ( NBIG = HUGE(0) / 2 + DIGITS(1.0) )
              REAL WORK(DIGITS(1.0))
              CHARACTER*12 NAME
              CHARACTER*4 PARTS(2)
              PRINT '(A,I12,2E26.17E3)', 'huge', HUGE(I), HUGE(R), HUGE(D)
              PRINT '(A,2E26.17E3)', 'tiny', TINY(R), TINY(D)
              PRINT '(A,2E26.17E3)', 'epsilon', EPSILON(R), EPSILON(D)
              PRINT '(A,3I6)', 'radix', RADIX(I), RADIX(R), RADIX(D)
              PRINT '(A,3I6)', 'digits', DIGITS(I), DIGITS(R), DIGITS(D)
              PRINT '(A,4I6)', 'exponents', MINEXPONENT(R), MAXEXPONENT(R),
             $   MINEXPONENT(D), MAXEXPONENT(D)
              PRINT '(A,E26.17E3,I12,I4)', 'constants', HUGENUM, NBIG,
             $   LEN_TRIM('ab  ')
              PRINT '(A,3I6,E16.8)', 'arrays', DIGITS(K), DIGITS(RA),
             $   DIGITS(DA), HUGE(RA)
              WORK(24) = 2.0
              PRINT '(A,F5.1)', 'sized', WORK(24)
              PRINT '(A,6I4)', 'ceiling', CEILING(2.5), CEILING(-2.5),
             $   CEILING(3.0D0), CEILING(-0.1D0), CEILING(7.01), CEILING(-7.99)
              PRINT '(A,6I4)', 'floor', FLOOR(2.5), FLOOR(-2.5),
             $   FLOOR(3.0D0), FLOOR(-0.1D0), FLOOR(7.01), FLOOR(-7.99)
              R = 1.0
              D = 1.0D0
              PRINT '(A,6I6)', 'exponent', EXPONENT(R), EXPONENT(0.75),
             $   EXPONENT(-8.0D0), EXPONENT(0.0), EXPONENT(0.1D0),
             $   EXPONENT(1.0E10)
              PRINT '(A,6I6)', 'extremes', EXPONENT(HUGE(R)), EXPONENT(TINY(R)),
             $   EXPONENT(TINY(R)/4.0), EXPONENT(HUGE(D)), EXPONENT(TINY(D)),
             $   EXPONENT(TINY(D)/1024.0D0)
              D = HUGE(D)
              D = D * 2.0D0
              R = HUGE(R)
              R = R * 2.0
              PRINT '(A,4I12)', 'infinite', EXPONENT(D), EXPONENT(-D),
             $   EXPONENT(R), EXPONENT(D - D)
              NAME = 'abc def'
              PARTS(1) = 'x'
              PARTS(2) = ' '
              PRINT '(A,5I4)', 'len_trim', LEN_TRIM(NAME), LEN_TRIM(PARTS(1)),
             $   LEN_TRIM(PARTS(2)), LEN_TRIM(NAME(1:4)), LEN_TRIM(NAME // 'q')
              PRINT '(3A)', '[', NAME(1:LEN_TRIM(NAME)), ']'
              I = 2.0E0**EXPONENT( 12.5 ) + CEILING( REAL( 7 ) / REAL( 2 ) )
              PRINT '(A,I6)', 'mixed', I
              END
        """;

    private static readonly string[] Expected =
    [
        "huge  2147483647  0.34028234663852886E+039  0.17976931348623157E+309",
        "tiny  0.11754943508222875E-037  0.22250738585072014E-307",
        "epsilon  0.11920928955078125E-006  0.22204460492503131E-015",
        "radix     2     2     2",
        "digits    31    24    53",
        "exponents  -125   128 -1021  1024",
        "constants  0.17976931348623157E+309  1073741847   2",
        "arrays    31    24    53  0.34028235E+39",
        "sized  2.0",
        "ceiling   3  -2   3   0   8  -7",
        "floor   2  -3   3  -1   7  -8",
        "exponent     1     0     4     0    -3    34",
        "extremes   128  -125  -127  1024 -1021 -1031",
        "infinite  2147483647  2147483647  2147483647  2147483647",
        "len_trim   7   1   0   3  13",
        "[abc def]",
        "mixed    20",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().INQ();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramCallsTheFunctionsOfFortran90_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenAFunctionAsksAboutAType_ShouldWriteItsAnswerAndNotEvaluateTheArgument()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      DOUBLE PRECISION X, WORK(8)|      INTEGER N|      X = EPSILON ( WORK )|      N = DIGITS ( WORK(N) )"))[0];

        // Assert
        translated.ShouldContain("x = 2.220446049250313E-16;");
        translated.ShouldContain("n = 53;");
    }

    [Theory]
    [InlineData("      REAL X|      X = EPSILON ( 1 )", "EPSILON is given an integer, which it cannot take.")]
    [InlineData("      INTEGER N|      N = LEN_TRIM ( 1.0 )", "LEN_TRIM is given a real, which it cannot take.")]
    [InlineData("      INTEGER N|      N = CEILING ( 1.0, 2.0 )", "CEILING is given 2 arguments, which it cannot take.")]
    public void Emit_WhenAFunctionIsGivenWhatItCannotTake_ShouldSaySo(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenAUnitDeclaresTheNameExternal_ShouldCallTheProgramsProcedure()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      REAL FLOOR, X|      EXTERNAL FLOOR|      X = FLOOR ( 2.5 )"))[0];

        // Assert
        translated.ShouldNotContain("MathF.Floor");
        translated.ShouldContain("FLOOR(");
    }

    [Fact]
    public void Emit_WhenAnArrayHasTheNameOfAFunction_ShouldTakeItForTheArray()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      CHARACTER*1 DIGITS(0:9), C|      INTEGER I|      I = 3|      C = DIGITS(I)"))[0];

        // Assert
        translated.ShouldContain("digits + i");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
