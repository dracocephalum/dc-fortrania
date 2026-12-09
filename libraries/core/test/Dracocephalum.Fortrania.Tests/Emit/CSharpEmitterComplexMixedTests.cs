using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A complex value with a number, or with a complex value of the other
/// precision, in one expression, and a complex value raised to an integer
/// power. The expected values are the bits the reference compiler's
/// program printed for the same routine.
/// </summary>
public class CSharpEmitterComplexMixedTests
{
    private const string Source =
        """
              SUBROUTINE MIXED ( C, Z, X, D, N, R, Q, L )
              COMPLEX C, R(12)
              COMPLEX*16 Z, Q(14)
              REAL X
              DOUBLE PRECISION D
              INTEGER N, L(6)
              R(1) = C * X
              R(2) = X * C
              R(3) = C / X
              R(4) = X / C
              R(5) = C + N
              R(6) = N - C
              R(7) = C * 2
              R(8) = 1 / C
              R(9) = -C * 0.0
              R(10) = (C - C) * (-X)
              R(11) = C ** 2
              R(12) = C ** N + C ** (-3) + C ** 0
              Q(1) = Z * D
              Q(2) = D / Z
              Q(3) = Z + X
              Q(4) = Z * N
              Q(5) = Z * C
              Q(6) = C / Z
              Q(7) = C * D
              Q(8) = D - C
              Q(9) = Z ** 2
              Q(10) = Z ** N
              Q(11) = Z ** (-N) * 2.5
              Q(12) = (Z - Z) * (-D)
              Q(13) = Z ** 7 / Z ** 5
              Q(14) = 3 * Z ** 3 - (1.0D0, 0.5D0) * Z + N
              DO 10 I = 1, 6
           10 L(I) = 0
              IF ( C .EQ. X ) L(1) = 1
              IF ( C - (0.0, -3.2) .EQ. 2.6 ) L(2) = 1
              IF ( Z .NE. D ) L(3) = 1
              IF ( CMPLX ( N ) .EQ. N ) L(4) = 1
              IF ( C .EQ. Z ) L(5) = 1
              IF ( DCMPLX ( C ) .EQ. C ) L(6) = 1
              END
        """;

    // What the reference compiler's program printed: the results of single
    // and of double precision, and how the six comparisons came out.
    private const string ExpectedSingle =
        "3F47AE15BF75C2903F47AE15BF75C290410AAAAAC12AAAAA3D3BEF223D674DB540F33333C04CCCCD4019999A404CCCCD40A66666C0CCCCCD3E1C9C9C3E40C0C180000000800000008000000000000000C05EB858C1851EB8C39E6A88448F8D5C";

    private const string ExpectedDouble =
        "C01BF8D4FDF3B6453FB1EB851EB851EBBFB1EFA6EB412A9CBF46FB32A2894F72C0236147ADAE147B3FB999999999999AC048F9999999999A3FE0000000000000C039A76C7B33333440401D2F1E8A3D70BFD0DC348D21ED013FD454EC4656C99B3FFD1EB83FFFFFFFC001EB8523333333BFFE66664CCCCCCD40099999A00000004058F290FF972474BFFFF7CED916872CC0F84494DBEFEAD840B37308306E724FBEFA4E68CDF62117BEB5153F5B62F5E0800000000000000000000000000000004058F290FF972473BFFFF7CED916872FC0A73E23C98A222E4057AD92E1EF73C1";

    private const string ExpectedComparisons = "011101";

    private const string Driver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new System.Text.StringBuilder();
                var (c, z) = (new FortranComplex(2.6f, -3.2f), new FortranDoubleComplex(-9.99, 0.1));
                var (x, d, n) = (0.3f, 0.7, 5);
                var r = stackalloc FortranComplex[12];
                var q = stackalloc FortranDoubleComplex[14];
                var l = stackalloc int[6];

                library.MIXED(&c, &z, &x, &d, &n, r, q, l);

                for (var index = 0; index < 12; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(r[index].Real).ToString("X8")).Append(BitConverter.SingleToUInt32Bits(r[index].Imaginary).ToString("X8"));
                }

                lines.Append('|');
                for (var index = 0; index < 14; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(q[index].Real).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(q[index].Imaginary).ToString("X16"));
                }

                lines.Append('|');
                for (var index = 0; index < 6; index++)
                {
                    lines.Append(l[index]);
                }

                return lines.ToString();
            }
        """;

    [Fact]
    public void Run_WhenComplexValuesMeetNumbersAndAreRaisedToIntegerPowers_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|');

        // Assert
        lines.ShouldBe([ExpectedSingle, ExpectedDouble, ExpectedComparisons]);
    }

    [Fact]
    public void Emit_WhenAComplexValueMeetsANumber_ShouldWriteTheConversionOfEach()
    {
        // Act
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert: a number becomes a complex value before the operator, a
        // complex value and one of double precision both become complex
        // values of double precision, and a power is the runtime's.
        translated.ShouldContain("r[0] = *c * (FortranComplex)(*x);");
        translated.ShouldContain("q[6] = (FortranDoubleComplex)(*c) * (FortranDoubleComplex)(*d);");
        translated.ShouldContain("r[10] = Pow(*c, 2);");
    }
}
