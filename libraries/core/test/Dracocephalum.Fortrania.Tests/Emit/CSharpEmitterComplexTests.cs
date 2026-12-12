using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>COMPLEX</c> and <c>COMPLEX*16</c> values: declared, written as
/// constants, added, subtracted, multiplied, divided, compared, converted
/// on assignment, passed and returned. The expected values are the bits the
/// reference compiler's program printed for the same routines.
/// </summary>
public class CSharpEmitterComplexTests
{
    private const string Source =
        """
                    SUBROUTINE CARITH ( A, B, R )
                    COMPLEX A, B, R(8)
                    COMPLEX I1
                    PARAMETER ( I1 = (0.0, 1.0) )
                    COMPLEX T
                    R(1) = A + B
                    R(2) = A - B
                    R(3) = A * B
                    R(4) = A / B
                    R(5) = -A
                    R(6) = (A + B) * (A - B) / (B * I1)
                    T = (1.5, -2.5)
                    R(7) = T * A + I1
                    R(8) = 3
                    IF ( A .EQ. B ) R(8) = (1.0, 1.0)
                    IF ( A .NE. B ) R(8) = R(8) + (0.0, 2.0)
                    END

                    SUBROUTINE ZARITH ( A, B, R )
                    COMPLEX*16 A, B, R(8)
                    DOUBLE COMPLEX I1, T
                    PARAMETER ( I1 = (0.0D0, 1.0D0) )
                    R(1) = A + B
                    R(2) = A - B
                    R(3) = A * B
                    R(4) = A / B
                    R(5) = -A
                    R(6) = (A + B) * (A - B) / (B * I1)
                    T = (1.5D0, -2.5D0)
                    R(7) = T * A + I1
                    R(8) = 3
                    IF ( A .EQ. B ) R(8) = (1.0D0, 1.0D0)
                    IF ( A .NE. B ) R(8) = R(8) + (0.0D0, 2.0D0)
                    END

                    DOUBLE COMPLEX FUNCTION ZMUL ( A, B )
                    DOUBLE COMPLEX A, B
                    ZMUL = A * B
                    END

                    COMPLEX FUNCTION CQUOT ( A, B )
                    COMPLEX A, B
                    CQUOT = A / B
                    END

                    SUBROUTINE CONV ( C, Z, X, D, N, R, Q )
                    COMPLEX C, R(4)
                    COMPLEX*16 Z, Q(4)
                    REAL X
                    DOUBLE PRECISION D
                    INTEGER N
                    R(1) = X
                    R(2) = D
                    R(3) = N
                    R(4) = Z
                    Q(1) = X
                    Q(2) = D
                    Q(3) = N
                    Q(4) = C
                    X = C
                    D = Z
                    N = Z
                    END

                    SUBROUTINE CALLS ( A, B, C, D, R, S )
                    COMPLEX*16 A, B, R(3), ZMUL, KEPT
                    COMPLEX C, D, S(2), CQUOT
                    EXTERNAL ZMUL, CQUOT
                    SAVE KEPT
                    R(1) = ZMUL ( A, B )
                    R(2) = ZMUL ( A + B, (2.0D0, 0.5D0) )
                    KEPT = KEPT + R(2)
                    R(3) = ZMUL ( R(1), KEPT )
                    S(1) = CQUOT ( C, D )
                    S(2) = CQUOT ( S(1) - C, (0.25, -4.0) )
                    END
        """;

    // What the reference compiler's program printed, a line for each call
    // the driver below makes: each part of each value as its bits.
    private static readonly string[] Expected =
    [
        "BE4CCCCE3FCCCCCC3ECCCCCDBE4CCCCCBF28F5C2BDF5C2913F2AAAAABEAAAAABBDCCCCCDBF333333BEEEEEEEBF19999A3FF333333FE666664040000040000000",
        "3F8000003F800000",
        "BFC99999999999993FF999999999999A3FD999999999999ABFC999999999999CBFE51EB851EB851FBFBEB851EB851EB73FE5555555555555BFD5555555555555BFB999999999999ABFE6666666666666BFDDDDDDDDDDDDE0BFE33333333333343FFE6666666666663FFCCCCCCCCCCCCC40080000000000004000000000000000",
        "3FF00000000000003FF0000000000000",
        "3E99999A000000003F33333300000000C0E0000000000000C11FD70A3DCCCCCD",
        "3FD333334000000000000000000000003FE66666666666660000000000000000C01C00000000000000000000000000004004CCCCC000000040099999A0000000",
        "40266666C023FAE147AE147B -9",
        "BFE51EB851EB851FBFBEB851EB851EB7BFF33333333333334008CCCCCCCCCCCD3FF29FBE76C8B439BFFE6E978D4FDF3D",
        "3F2AAAAABEAAAAAB3E8844873E000880",
        "BFE51EB851EB851FBFBEB851EB851EB7BFF33333333333334008CCCCCCCCCCCD40029FBE76C8B439C00E6E978D4FDF3D",
        "3F2AAAAABEAAAAAB3E8844873E000880",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new System.Text.StringBuilder();
                var (ca, cb) = (new FortranComplex(0.1f, 0.7f), new FortranComplex(-0.3f, 0.9f));
                var (za, zb) = (new FortranDoubleComplex(0.1, 0.7), new FortranDoubleComplex(-0.3, 0.9));
                var cr = stackalloc FortranComplex[8];
                var zr = stackalloc FortranDoubleComplex[8];

                library.CARITH(&ca, &cb, cr);
                Add(lines, cr, 8);
                library.CARITH(&ca, &ca, cr);
                Add(lines, cr + 7, 1);
                library.ZARITH(&za, &zb, zr);
                Add(lines, zr, 8);
                library.ZARITH(&za, &za, zr);
                Add(lines, zr + 7, 1);

                var (c, z) = (new FortranComplex(2.6f, 3.2f), new FortranDoubleComplex(-9.99, 0.1));
                var (x, d, n) = (0.3f, 0.7, -7);
                library.CONV(&c, &z, &x, &d, &n, cr, zr);
                Add(lines, cr, 4);
                Add(lines, zr, 4);
                lines.Append(BitConverter.SingleToUInt32Bits(x).ToString("X8")).Append(BitConverter.DoubleToUInt64Bits(d).ToString("X16")).Append(' ').Append(n).Append('|');

                for (var call = 0; call < 2; call++)
                {
                    library.CALLS(&za, &zb, &ca, &cb, zr, cr);
                    Add(lines, zr, 3);
                    Add(lines, cr, 2);
                }

                return lines.ToString();
            }

            private static void Add(System.Text.StringBuilder lines, FortranComplex* values, int count)
            {
                for (var index = 0; index < count; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(values[index].Real).ToString("X8")).Append(BitConverter.SingleToUInt32Bits(values[index].Imaginary).ToString("X8"));
                }

                lines.Append('|');
            }

            private static void Add(System.Text.StringBuilder lines, FortranDoubleComplex* values, int count)
            {
                for (var index = 0; index < count; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(values[index].Real).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(values[index].Imaginary).ToString("X16"));
                }

                lines.Append('|');
            }
        """;

    [Fact]
    public void Run_WhenAProgramWorksWithComplexValues_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenAProgramWorksWithComplexValues_ShouldDeclareTheRuntimesTypesAndUseTheirOperators()
    {
        // Act
        var translated = string.Join('|', TranslatedProgram.Translate(Source));

        // Assert
        translated.ShouldContain("public void CARITH(FortranComplex* a, FortranComplex* b, FortranComplex* r)");
        translated.ShouldContain("public FortranDoubleComplex ZMUL(FortranDoubleComplex* a, FortranDoubleComplex* b)");
        translated.ShouldContain("new FortranComplex(1.5F, -2.5F)");
        translated.ShouldContain("new FortranDoubleComplex(0.0, 1.0)");
    }

    [Theory]
    [InlineData("      COMPLEX Z|      Z = CMPLX ( Z, Z )", "one of the two parts of a complex value")]
    public void Emit_WhenAComplexValueIsUsedInAWayNotBuiltYet_ShouldSayWhich(string body, string expected)
    {
        // Arrange
        var source = "      SUBROUTINE S ( X )\n" + body.Replace('|', '\n') + "\n      END\n";

        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(source)).Message.ShouldContain(expected);
    }

    [Theory]
    [InlineData("( 1.0, X )", "X is a part of a complex constant, and is not a named constant that is a number.")]
    [InlineData("( 1.0, 2.0 + 3.0 )", "Each part of a complex constant is a number")]
    [InlineData("( 'A', 2.0 )", "Each part of a complex constant is a number")]
    public void Emit_WhenAPartOfAComplexConstantIsNotANumber_ShouldRefuseIt(string constant, string expected)
    {
        // Arrange
        var source = $"      SUBROUTINE S ( X )\n      COMPLEX Z\n      Z = {constant}\n      END\n";

        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(source)).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenAPartOfAComplexConstantIsANamedConstant_ShouldTakeItsValueAndItsPrecision()
    {
        // Arrange: a form of Fortran 2003, which libraries of FORTRAN 77
        // touched since have.
        const string Source = "      SUBROUTINE S\n      DOUBLE PRECISION ZERO, ONE\n      PARAMETER ( ZERO = 0.0D0, ONE = 1.0D0 )\n      COMPLEX*16 Z\n      Z = ( ONE, -ZERO )\n      END\n";

        // Act
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert
        translated.ShouldContain("z = new FortranDoubleComplex(1");
    }

    [Fact]
    public void Emit_WhenAComplexTypeIsOfASizeThePlatformHasNoTypeFor_ShouldRefuseIt()
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate("      SUBROUTINE S\n      COMPLEX*32 Z\n      END\n"))
            .Message.ShouldContain("is declared COMPLEX*32, which is not supported");
    }
}
