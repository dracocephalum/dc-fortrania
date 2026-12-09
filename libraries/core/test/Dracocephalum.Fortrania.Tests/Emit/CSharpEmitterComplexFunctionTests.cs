using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The functions that make a complex value and take one apart,
/// <c>CMPLX</c>, <c>REAL</c>, <c>AIMAG</c>, <c>CONJG</c> and <c>ABS</c>
/// with the names each has for double precision. The expected values are
/// the bits the reference compiler's program printed for the same routine.
/// </summary>
public class CSharpEmitterComplexFunctionTests
{
    private const string Source =
        """
                    SUBROUTINE PARTS ( C, Z, X, D, N, R, Q, P, E )
                    COMPLEX C, R(6)
                    COMPLEX*16 Z, Q(6)
                    REAL X, P(6)
                    DOUBLE PRECISION D, E(8)
                    INTEGER N
                    R(1) = CMPLX ( X, 2.5 )
                    R(2) = CMPLX ( D, D )
                    R(3) = CMPLX ( N, 3 )
                    R(4) = CMPLX ( X )
                    R(5) = CMPLX ( Z )
                    R(6) = CONJG ( C )
                    Q(1) = DCMPLX ( D, 2.5D0 )
                    Q(2) = DCMPLX ( X, X )
                    Q(3) = DCMPLX ( N )
                    Q(4) = DCMPLX ( C )
                    Q(5) = DCONJG ( Z )
                    Q(6) = CONJG ( Z ) * Z
                    P(1) = REAL ( C )
                    P(2) = AIMAG ( C )
                    P(3) = ABS ( C )
                    P(4) = CABS ( C * C )
                    P(5) = REAL ( Z )
                    P(6) = INT ( C ) + INT ( Z )
                    E(1) = DBLE ( Z )
                    E(2) = DIMAG ( Z )
                    E(3) = AIMAG ( Z )
                    E(4) = ABS ( Z )
                    E(5) = CDABS ( Z * Z ) + ZABS ( Z )
                    E(6) = DBLE ( C )
                    E(7) = REAL ( Z )
                    E(8) = REAL ( Z ) / 3
                    END
        """;

    // What the reference compiler's program printed: the complex results
    // of single and of double precision, then the real ones of each.
    private static readonly string[] Expected =
    [
        "3E99999A402000003F3333333F333333C0E00000404000003E99999A00000000C11FD70A3DCCCCCD40266666404CCCCD",
        "3FE666666666666640040000000000003FD33333400000003FD3333340000000C01C00000000000000000000000000004004CCCCC0000000C0099999A0000000C023FAE147AE147BBFB999999999999A4058F3D8ADAB9F560000000000000000",
        "40266666C04CCCCD4083F07B41880000C11FD70AC0E00000",
        "C023FAE147AE147B3FB999999999999A3FB999999999999A4023FB22E144F375405B733D09D43DC44004CCCCC0000000C023FAE147AE147BC00AA3D70A3D70A4",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new System.Text.StringBuilder();
                var (c, z) = (new FortranComplex(2.6f, -3.2f), new FortranDoubleComplex(-9.99, 0.1));
                var (x, d, n) = (0.3f, 0.7, -7);
                var r = stackalloc FortranComplex[6];
                var q = stackalloc FortranDoubleComplex[6];
                var p = stackalloc float[6];
                var e = stackalloc double[8];

                library.PARTS(&c, &z, &x, &d, &n, r, q, p, e);

                for (var index = 0; index < 6; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(r[index].Real).ToString("X8")).Append(BitConverter.SingleToUInt32Bits(r[index].Imaginary).ToString("X8"));
                }

                lines.Append('|');
                for (var index = 0; index < 6; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(q[index].Real).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(q[index].Imaginary).ToString("X16"));
                }

                lines.Append('|');
                for (var index = 0; index < 6; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(p[index]).ToString("X8"));
                }

                lines.Append('|');
                for (var index = 0; index < 8; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(e[index]).ToString("X16"));
                }

                return lines.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramMakesComplexValuesAndTakesThemApart_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|');

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenAPartOfAComplexValueOfDoublePrecisionIsTaken_ShouldKeepDoublePrecision()
    {
        // Act: REAL of such a value is of its precision, so a third of it
        // is worked out in double precision and nothing is narrowed.
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert
        translated.ShouldContain("e[6] = (double)*z;");
        translated.ShouldContain("e[7] = (double)*z / 3;");
        translated.ShouldContain("p[4] = (float)(double)*z;");
    }
}
