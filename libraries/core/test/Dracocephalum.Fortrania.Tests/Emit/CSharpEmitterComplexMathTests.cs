using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The mathematical functions of a complex value, <c>SQRT</c>,
/// <c>EXP</c>, <c>LOG</c>, <c>SIN</c> and <c>COS</c> with the names each
/// has for a precision, and a power whose exponent is no integer. The
/// expected values are the bits the reference compiler's program printed
/// for the same routine on Windows, where its C library works them out.
/// </summary>
public class CSharpEmitterComplexMathTests
{
    private const string Source =
        """
              SUBROUTINE FUNCS ( C, Z, X, D, N, R, Q )
              COMPLEX C, R(14)
              COMPLEX*16 Z, Q(14)
              REAL X
              DOUBLE PRECISION D
              INTEGER N
              R(1) = SQRT ( C )
              R(2) = CSQRT ( -C )
              R(3) = EXP ( C )
              R(4) = CEXP ( C / 3 )
              R(5) = LOG ( C )
              R(6) = CLOG ( C * C )
              R(7) = SIN ( C )
              R(8) = CSIN ( 2 * C )
              R(9) = COS ( C )
              R(10) = CCOS ( C - 1 )
              R(11) = C ** X
              R(12) = C ** C
              R(13) = X ** C
              R(14) = N ** C + C ** 0.5
              Q(1) = SQRT ( Z )
              Q(2) = CDSQRT ( -Z )
              Q(3) = EXP ( Z / 4 )
              Q(4) = CDEXP ( Z / 3 )
              Q(5) = LOG ( Z )
              Q(6) = ZLOG ( Z * Z )
              Q(7) = SIN ( Z )
              Q(8) = ZSIN ( 2 * Z )
              Q(9) = COS ( Z )
              Q(10) = CDCOS ( Z - 1 )
              Q(11) = Z ** D
              Q(12) = Z ** ( Z / 9 )
              Q(13) = D ** Z
              Q(14) = Z ** C + ( Z - Z ) ** 2.5D0
              END
        """;

    private const string ExpectedSingle =
        "3FEAAE9DBF5F674C3F5F674C3FEAAE9DC1570D6D3F4933053F931756C00550153FB5535EBF6373694035535EBFE3736A40CAAE5C4127E4CEC384ED14C30CFC9EC12873DF40CA0239BEB7AFCA4143D9C23FBCDECEBECE46FD3FFB377FBF9D806ABD079F77BCE9AC2A41ED602E426A6396";

    private const string ExpectedDouble =
        "3F9032E1F38AC98D4009492FCE224FD14009492FCE224FD1BF9032E1F38AC98D3FB50F4D898B55CE3F60D9F0EA90B4A03FA250DE23D71B2E3F538B4FE7EAAD2B400269BF72D172C840090D7B605627BE401269BF72D172C8BF947FF3EE0559CD3FE1399E7E808732BFB5A78B8A139287BFED87335FC641453FB5F85F49081619BFEB288399C26BE5BFAB77F760409E64BF76F2488E1F20A9BFB9A46D17908AE9C00752E83B5D02DE40104A42FF7BC7E9BFB24DA6305F8B9E3F975CDA8045E4414041A05D7F018AC0BFF4206ADEA2F7BB41584D298695049D4157E41F3D547183";

    private const string Driver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new System.Text.StringBuilder();
                var (c, z) = (new FortranComplex(2.6f, -3.2f), new FortranDoubleComplex(-9.99, 0.1));
                var (x, d, n) = (0.3f, 0.7, 5);
                var r = stackalloc FortranComplex[14];
                var q = stackalloc FortranDoubleComplex[14];

                library.FUNCS(&c, &z, &x, &d, &n, r, q);

                for (var index = 0; index < 14; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(r[index].Real).ToString("X8")).Append(BitConverter.SingleToUInt32Bits(r[index].Imaginary).ToString("X8"));
                }

                lines.Append('|');
                for (var index = 0; index < 14; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(q[index].Real).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(q[index].Imaginary).ToString("X16"));
                }

                return lines.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramUsesTheFunctionsOfAComplexValue_ShouldGiveTheReferenceCompilersBits()
    {
        // The digits are those of the system's mathematical library, and
        // the expected ones are Windows'.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|');

        // Assert
        lines.ShouldBe([ExpectedSingle, ExpectedDouble]);
    }

    [Fact]
    public void Emit_WhenAProgramUsesTheFunctionsOfAComplexValue_ShouldCallTheRuntimes()
    {
        // Act
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert: a power whose exponent is no integer has both made
        // complex values of one type.
        translated.ShouldContain("r[0] = Sqrt(*c);");
        translated.ShouldContain("q[5] = Log(*z * *z);");
        translated.ShouldContain("r[10] = Pow(*c, (FortranComplex)(*x));");
        translated.ShouldContain("q[12] = Pow((FortranDoubleComplex)(*d), *z);");
    }
}
