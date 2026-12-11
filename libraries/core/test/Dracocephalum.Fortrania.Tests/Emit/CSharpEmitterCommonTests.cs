using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>COMMON</c>: storage the units of a program share by a block's name,
/// each laying it out with its own variables. The expected lines are what
/// the reference compiler's program printed.
/// </summary>
public class CSharpEmitterCommonTests
{
    private const string Source =
        """
              PROGRAM COM
              DOUBLE PRECISION A(4), TOTAL
              INTEGER N, K
              CHARACTER*8 TAG
              REAL W(3)
              COMMON /NUMS/ A, N
              COMMON /TEXT/ TAG
              COMMON W
              COMMON /NUMS/ K
              SAVE /NUMS/
              PRINT '(A,4F6.1,2I4)', 'zero ', A, N, K
              CALL FILL
              PRINT '(A,4F6.1,2I4)', 'filled ', A, N, K
              PRINT '(3A,3F6.2)', '[', TAG, ']', W
              CALL VIEW ( TOTAL )
              PRINT '(A,F8.2,4F6.1)', 'viewed ', TOTAL, A
              PRINT '(A,I12)', 'words ', IWORD ( 9 )
              CALL BUMP ( A(2), N )
              PRINT '(A,F6.1,I4)', 'passed ', A(2), N
              END
              SUBROUTINE FILL
              DOUBLE PRECISION A(4)
              INTEGER N, K, I
              CHARACTER*8 TAG
              REAL W(3)
              COMMON /NUMS/ A, N, K
              COMMON /TEXT/ TAG //W
              DO 10 I = 1, 4
                 A(I) = 1.5D0 * I
           10 CONTINUE
              N = 4
              K = -7
              TAG = 'common'
              W(1) = 0.25
              W(2) = 0.5
              W(3) = 0.75
              END
              SUBROUTINE VIEW ( TOTAL )
              DOUBLE PRECISION TOTAL, X(2), Y, Z
              INTEGER COUNT, LAST
              COMMON /NUMS/ X, Y, Z, COUNT, LAST
              TOTAL = X(1) + X(2) + Y + Z + COUNT + LAST
              Y = -Y
              END
              INTEGER FUNCTION IWORD ( I )
              INTEGER I, WORDS(10), TWO(2)
              DOUBLE PRECISION FIRST
              COMMON /NUMS/ FIRST
              EQUIVALENCE ( FIRST, WORDS(1) ), ( TWO(1), WORDS(9) )
              IWORD = WORDS(I) + TWO(2)
              END
              SUBROUTINE BUMP ( X, M )
              DOUBLE PRECISION X
              INTEGER M
              X = X + 100.0D0
              M = M + 1
              END
        """;

    private static readonly string[] Expected =
    [
        "zero    0.0   0.0   0.0   0.0   0   0",
        "filled    1.5   3.0   4.5   6.0   4  -7",
        "[common  ]  0.25  0.50  0.75",
        "viewed    12.00   1.5   3.0  -4.5   6.0",
        "words           -3",
        "passed  103.0   5",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().COM();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenUnitsShareCommonBlocks_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenAMethodNamesVariablesOfABlock_ShouldTakeTheBlocksAddressAndPointIntoIt()
    {
        // Act: a number of eight bytes straight after one of four, as the
        // language places them.
        var translated = TranslatedProgram.Translate(Unit("      INTEGER N|      DOUBLE PRECISION X, UNUSED|      COMMON /BLK/ N, X, UNUSED|      COMMON // N2|      X = N + N2"))[0];

        // Assert
        translated.ShouldContain("byte* _c_blk = _common_BLK.Address;");
        translated.ShouldContain("_c_blk = _common_BLK.Allocate();");
        translated.ShouldContain("int* n = (int*)(_c_blk + 0);");
        translated.ShouldContain("double* x = (double*)(_c_blk + 4);");
        translated.ShouldContain("byte* _cBlank = _commonBlank.Address;");
        translated.ShouldNotContain("unused");
    }

    [Fact]
    public void Emit_WhenAUnitSavesEverything_ShouldStillKeepABlocksVariablesInTheBlock()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTEGER N, M|      COMMON /BLK/ N|      SAVE|      N = 1|      M = 2"))[0];

        // Assert
        translated.ShouldContain("int* n = (int*)(_c_blk + 0);");
        translated.ShouldContain("int* m = (int*)(_state + 0);");
    }

    [Theory]
    [InlineData("      COMMON /B/ X|      COMMON /C/ X", "X is put in a common block twice.")]
    [InlineData("      COMMON /B/ X|      SAVE X", "X cannot be both in a common block and saved by its own name.")]
    [InlineData("      COMMON /B/ X|      PARAMETER ( X = 1.0 )", "X cannot be both in a common block and anything but a variable.")]
    [InlineData("      COMMON /B/ X|      SAVE /C/", "SAVE names the common block C, and the program unit has no such block.")]
    [InlineData("      COMMON /B/ X, Y|      EQUIVALENCE ( X, Y )", "EQUIVALENCE joins X and Y, and both are in common blocks.")]
    [InlineData("      REAL W(2)|      COMMON /B/ X|      EQUIVALENCE ( X, W(2) )", "EQUIVALENCE puts a variable before the first of the common block B, and a block grows at its end alone.")]
    [InlineData("      COMMON /B/ X|      DATA X / 1.0 /", "a DATA statement for a variable of a common block, outside a block data subprogram")]
    [InlineData("      COMMON /B X", "A slash is expected after the name of a common block.")]
    public void Emit_WhenACommonStatementIsWrong_ShouldSayHow(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body + "|      X = 1"))).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenAnArrayOfACommonBlockHasNoSize_ShouldSaySo()
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit("      COMMON /B/ X(*)|      X(1) = 1")))
            .Message.ShouldContain("an array whose size is not constant that is kept between calls");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
