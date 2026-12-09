using Dracocephalum.Fortrania.Analysis;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A type with a number of bytes after it, <c>REAL*8</c>, which is not
/// FORTRAN 77's and which the libraries of its time are full of: it names
/// one of the language's types, or it is refused.
/// </summary>
public class CSharpEmitterTypeSizeTests
{
    [Fact]
    public void Emit_WhenATypeSaysHowManyBytesItsValuesTake_ShouldDeclareTheTypeOfThatSize()
    {
        // Arrange
        const string Source =
            """
                  REAL*8 FUNCTION F ( X, Y, Z, N, L )
                  REAL*8 X
                  REAL Y*8, Z*4
                  INTEGER*4 N
                  LOGICAL*4 L
                  REAL*4 W
                  W = Z
                  F = X + Y + W
                  END
            """;

        // Act
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert
        translated.ShouldContain("public double F(double* x, double* y, float* z, int* n, int* l)");
        translated.ShouldContain("float w");
    }

    [Fact]
    public void Run_WhenAVariableIsDeclaredRealOfEightBytes_ShouldKeepDoublePrecision()
    {
        // Arrange
        var program = TranslatedProgram.Compile(
            """
                  SUBROUTINE THIRD ( X )
                  REAL*8 X
                  X = 1.0D0 / 3.0D0
                  END
            """,
            """
                public static double Run()
                {
                    using var library = new Standalone();
                    double x = 0;
                    library.THIRD(&x);
                    return x;
                }
            """);

        // Act
        var result = program.Run<double>("Run");

        // Assert
        result.ShouldBe(1.0 / 3.0);
    }

    [Theory]
    [InlineData("      SUBROUTINE S|      INTEGER*8 N|      END", 2, "INTEGER*8")]
    [InlineData("      SUBROUTINE S|      INTEGER*2 N|      END", 2, "INTEGER*2")]
    [InlineData("      SUBROUTINE S|      LOGICAL*1 L|      END", 2, "LOGICAL*1")]
    [InlineData("      SUBROUTINE S|      REAL*16 X|      END", 2, "REAL*16")]
    [InlineData("      SUBROUTINE S|      REAL X*16|      END", 2, "REAL*16")]
    [InlineData("      SUBROUTINE S|      DOUBLE PRECISION X*8|      END", 2, "DOUBLE PRECISION*8")]
    [InlineData("      REAL*16 FUNCTION F ( )|      F = 1.0|      END", 1, "REAL*16")]
    public void Emit_WhenATypeIsOfASizeThatIsNotSupported_ShouldSayWhichAndWhere(string source, int line, string declared)
    {
        // Act & Assert
        var exception = Should.Throw<FortranAnalysisException>(
            () => TranslatedProgram.Translate(source.Replace('|', '\n') + "\n"));
        exception.Line.ShouldBe(line);
        exception.Message.ShouldContain($"is declared {declared}, which is not supported");
    }

    [Fact]
    public void Emit_WhenATypeThatIsNotCharacterIsGivenALengthThatIsNoNumber_ShouldRefuseIt()
    {
        // Act & Assert
        Should.Throw<FortranAnalysisException>(
            () => TranslatedProgram.Translate("      SUBROUTINE S ( X )\n      REAL X*(*)\n      END\n"))
            .Line.ShouldBe(2);
    }
}
