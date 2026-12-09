using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A complex value in <c>DATA</c>, in <c>EQUIVALENCE</c>, and written and
/// read as text, list-directed and under a format. The expected lines are
/// what the reference compiler's program printed for the same routine.
/// </summary>
public class CSharpEmitterComplexStorageTests
{
    private const string Source =
        """
              SUBROUTINE LAST ( R, Q, P, E, LINE )
              COMPLEX R(6), C, CA(3), CE
              COMPLEX*16 Q(4), Z, ZA(2), ZE
              REAL P(4), CP(2)
              DOUBLE PRECISION E(2), ZP(2)
              CHARACTER*(*) LINE(8)
              CHARACTER*80 TEXT
              INTEGER I
              EQUIVALENCE ( CE, CP ), ( ZE, ZP )
              DATA C / (1.5, -2.5) /, CA / 2 * (0.25, 4.0), 7 /
              DATA Z / (-9.99D0, 1.0D-20) /, ZA / (1.0D0, 2.0D0), (1, -3) /
              SAVE C, CA, Z, ZA
              R(1) = C
              R(2) = CA(1)
              R(3) = CA(2)
              R(4) = CA(3)
              Q(1) = Z
              Q(2) = ZA(1)
              Q(3) = ZA(2)
        C     A complex variable and the two reals it is.
              CE = (3.0, -4.0)
              P(1) = CP(1)
              P(2) = CP(2)
              CP(2) = 8.0
              R(5) = CE
              ZP(1) = 0.125D0
              ZP(2) = -0.5D0
              Q(4) = ZE
              E(1) = ZP(1) + ZP(2)
        C     Written as text, list-directed and under a format.
              WRITE (LINE(1),*) C
              WRITE (LINE(2),*) Z
              WRITE (LINE(3),*) CA
              WRITE (LINE(4),*) 42, ZA(2), 'text', C * 2
              WRITE (LINE(5),'(2F8.3)') C
              WRITE (LINE(6),'(A,2E12.4,A,2D24.16)') 'c=', C, ' z=', Z
              WRITE (LINE(7),'(6F8.2)') CA
              WRITE (LINE(8),'(2(F6.1,1X),I4)') C, 42
        C     Read back, list-directed and under a format.
              TEXT = ' (1.25 , -3.5)  2*( 2.0,0.5 ), (1D0,-1D-3)'
              READ (TEXT,*) R(6), CA(1), CA(2), ZA(1)
              P(3) = REAL ( CA(1) ) + AIMAG ( CA(2) )
              E(2) = DIMAG ( ZA(1) )
              TEXT = '   1.500  -2.250'
              READ (TEXT,'(2F8.3)') CE
              P(4) = CP(1) + CP(2)
              DATA I / 0 /
              I = I + 1
              END
        """;

    // The bits of the complex results of single and of double precision
    // and of the real ones of each, and then the eight lines written, each
    // between brackets.
    private static readonly string[] Expected =
    [
        "3FC00000C02000003E800000408000003E8000004080000040E000000000000040400000410000003FA00000C0600000",
        "C023FAE147AE147B3BC79CA10C9242233FF000000000000040000000000000003FF0000000000000C0080000000000003FC0000000000000BFE0000000000000",
        "40400000C080000040200000BF400000",
        "BFD8000000000000BF50624DD2F1A9FC",
        "[            (1.50000000,-2.50000000)]",
        "[        (-9.9900000000000002,9.99999999999999945E-021)]",
        "[            (0.250000000,4.00000000)            (0.250000000,4.00000000)             (7.00000000,0.00000000)]",
        "[          42              (1.0000000000000000,-3.0000000000000000) text            (3.00000000,-5.00000000)]",
        "[   1.500  -2.500]",
        "[c=  0.1500E+01 -0.2500E+01 z= -0.9990000000000000D+01  0.9999999999999999D-20]",
        "[    0.25    4.00    0.25    4.00    7.00    0.00]",
        "[   1.5   -2.5   42]",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new System.Text.StringBuilder();
                var r = stackalloc FortranComplex[6];
                var q = stackalloc FortranDoubleComplex[4];
                var p = stackalloc float[4];
                var e = stackalloc double[2];
                var text = stackalloc byte[8 * 200];

                library.LAST(r, q, p, e, text, 200);

                for (var index = 0; index < 6; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(r[index].Real).ToString("X8")).Append(BitConverter.SingleToUInt32Bits(r[index].Imaginary).ToString("X8"));
                }

                lines.Append('|');
                for (var index = 0; index < 4; index++)
                {
                    lines.Append(BitConverter.DoubleToUInt64Bits(q[index].Real).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(q[index].Imaginary).ToString("X16"));
                }

                lines.Append('|');
                for (var index = 0; index < 4; index++)
                {
                    lines.Append(BitConverter.SingleToUInt32Bits(p[index]).ToString("X8"));
                }

                lines.Append('|').Append(BitConverter.DoubleToUInt64Bits(e[0]).ToString("X16")).Append(BitConverter.DoubleToUInt64Bits(e[1]).ToString("X16"));
                for (var index = 0; index < 8; index++)
                {
                    lines.Append("|[").Append(System.Text.Encoding.ASCII.GetString(text + (index * 200), 200).TrimEnd()).Append(']');
                }

                return lines.ToString();
            }
        """;

    [Fact]
    public void Run_WhenComplexValuesAreInDataInEquivalenceAndInText_ShouldGiveWhatTheReferenceCompilerGives()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('|');

        // Assert
        lines.ShouldBe(Expected);
    }

    private const string PartsSource =
        """
              SUBROUTINE PARTS ( LINE )
              CHARACTER*(*) LINE(16)
              REAL V(8)
              DOUBLE PRECISION W(8)
              INTEGER I
              DATA V / 1.0E8, 1.0E9, 5.0E9, 1.0E10, 0.2, 0.05, 1.0E-20,
             .   123456789.0 /
              DATA W / 1.0D15, 1.0D16, 1.0D17, 1.0D18, 0.2D0, 0.05D0, 1.0D-20,
             .   12345678901234567.0D0 /
              DO 10 I = 1, 8
                 WRITE (LINE(I),*) V(I), CMPLX ( V(I), -V(I) )
                 WRITE (LINE(I + 8),*) W(I), DCMPLX ( W(I), -W(I) )
           10 CONTINUE
              END
        """;

    // A number by itself and then the same as the two parts of a complex
    // value, as the reference compiler's program wrote them: a part that
    // has an exponent has one digit more than the number by itself.
    private static readonly string[] ExpectedParts =
    [
        "[   100000000.                (100000000.,-100000000.)]",
        "[   1.00000000E+09  (1.000000000E+09,-1.000000000E+09)]",
        "[   5.00000000E+09  (5.000000000E+09,-5.000000000E+09)]",
        "[   1.00000000E+10  (1.000000000E+10,-1.000000000E+10)]",
        "[  0.200000003              (0.200000003,-0.200000003)]",
        "[   5.00000007E-02  (5.000000075E-02,-5.000000075E-02)]",
        "[   9.99999968E-21  (9.999999683E-21,-9.999999683E-21)]",
        "[   123456792.                (123456792.,-123456792.)]",
        "[   1000000000000000.0                   (1000000000000000.0,-1000000000000000.0)]",
        "[   10000000000000000.                   (10000000000000000.,-10000000000000000.)]",
        "[   1.0000000000000000E+017  (1.00000000000000000E+017,-1.00000000000000000E+017)]",
        "[   1.0000000000000000E+018  (1.00000000000000000E+018,-1.00000000000000000E+018)]",
        "[  0.20000000000000001                 (0.20000000000000001,-0.20000000000000001)]",
        "[   5.0000000000000003E-002  (5.00000000000000028E-002,-5.00000000000000028E-002)]",
        "[   9.9999999999999995E-021  (9.99999999999999945E-021,-9.99999999999999945E-021)]",
        "[   12345678901234568.                   (12345678901234568.,-12345678901234568.)]",
    ];

    private const string PartsDriver =
        """
            public static string Run()
            {
                using var library = new Standalone();
                var lines = new string[16];
                var text = stackalloc byte[16 * 120];

                library.PARTS(text, 120);

                for (var index = 0; index < 16; index++)
                {
                    lines[index] = "[" + System.Text.Encoding.ASCII.GetString(text + (index * 120), 120).TrimEnd() + "]";
                }

                return string.Join('|', lines);
            }
        """;

    [Fact]
    public void Run_WhenAComplexValueIsWrittenListDirected_ShouldGiveAPartWithAnExponentOneDigitMore()
    {
        // Arrange
        var program = TranslatedProgram.Compile(PartsSource, PartsDriver);

        // Act
        var lines = program.Run<string>("Run").Split('|');

        // Assert
        lines.ShouldBe(ExpectedParts);
    }

    [Theory]
    [InlineData("( 1.0 2.0 )", "A comma is expected between the two parts of a complex constant.")]
    [InlineData("( 1.0, 2.0", "A closing parenthesis is expected after a complex constant.")]
    [InlineData("( 1.0, 'A' )", "Each part of a complex constant is a number")]
    [InlineData("( 1.0, ( 2.0, 3.0 ) )", "Each part of a complex constant is a number")]
    public void Emit_WhenAComplexConstantOfDataIsMalformed_ShouldSayHow(string value, string expected)
    {
        // Arrange
        var source = $"      SUBROUTINE S\n      COMPLEX Z\n      DATA Z / {value} /\n      END\n";

        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(source)).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenAComplexValueIsGivenToARealVariableInData_ShouldRefuseIt()
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate("      SUBROUTINE S\n      REAL X\n      DATA X / (1.0, 2.0) /\n      X = X + 1\n      END\n"))
            .Message.ShouldContain("a DATA value of another type than its variable");
    }
}
