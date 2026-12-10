using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>BLOCK DATA</c>: the first values of named common blocks, which a
/// block has when its storage is taken. The expected lines are what the
/// reference compiler's program printed.
/// </summary>
public class CSharpEmitterBlockDataTests
{
    private const string Source =
        """
              PROGRAM BDT
              DOUBLE PRECISION A(4), SCALE
              INTEGER N, IDS(6), I
              CHARACTER*6 NAMES(3)
              CHARACTER*3 TAG
              LOGICAL READY
              REAL ZEROS(3)
              COMPLEX Z
              COMMON /NUMS/ A, SCALE, N
              COMMON /LIST/ IDS, READY
              COMMON /TEXT/ NAMES, TAG
              COMMON /NONE/ ZEROS
              COMMON /CPLX/ Z
              PRINT '(A,4F6.2,F8.3,I4)', 'nums ', A, SCALE, N
              PRINT '(A,6I4,L2)', 'list ', IDS, READY
              PRINT '(8A)', 'text [', NAMES(1), '|', NAMES(2), '|', NAMES(3),
             $   '] ', TAG
              PRINT '(A,3F5.1,2F6.2)', 'none ', ZEROS, Z
              CALL TWICE
              PRINT '(A,4F6.2,I4)', 'after ', A, N
              END
              SUBROUTINE TWICE
              DOUBLE PRECISION A(4), SCALE
              INTEGER N, I
              COMMON /NUMS/ A, SCALE, N
              DO 10 I = 1, 4
                 A(I) = A(I) * SCALE
           10 CONTINUE
              N = N + 1
              END
              BLOCK DATA FIRST
              DOUBLE PRECISION A(4), SCALE
              INTEGER N, IDS(6), I
              LOGICAL READY
              COMPLEX Z
              COMMON /NUMS/ A, SCALE, N
              COMMON /LIST/ IDS, READY
              COMMON /CPLX/ Z
              DATA A / 1.5D0, 2*2.5D0, -4.0D0 /, SCALE, N / 2.0D0, 41 /
              DATA ( IDS(I), I = 1, 5, 2 ) / 3*7 /, IDS(2), READY / -1, .TRUE. /
              DATA Z / (1.0, -2.0) /
              END
              BLOCK DATA
              CHARACTER*6 NAMES(3)
              CHARACTER*3 TAG
              REAL ZEROS(3)
              COMMON /TEXT/ NAMES, TAG
              COMMON /NONE/ ZEROS
              DATA NAMES / 'alpha', 'beta', 'gamma!' /, TAG(2:3) / 'xy' /
              DATA ZEROS / 3*0.0 /
              END
        """;

    private static readonly string[] Expected =
    [
        "nums   1.50  2.50  2.50 -4.00   2.000  41",
        "list    7  -1   7   0   7   0 T",
        "text [alpha |beta  |gamma!]  xy",
        "none   0.0  0.0  0.0  1.00 -2.00",
        "after   3.00  5.00  5.00 -8.00  42",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().BDT();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenBlockDataSubprogramsGiveBlocksTheirFirstValues_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Emit_WhenABlockDataSubprogramHasValuesForTwoBlocks_ShouldWriteAMethodForEachAndNoneForABlockOfZeros()
    {
        // Act
        var translated = TranslatedProgram.Translate(BlockData("      INTEGER N, M, K|      COMMON /ONE/ N|      COMMON /TWO/ M|      COMMON /NIL/ K|      DATA N, M, K / 1, 2, 0 /"))[0];

        // Assert
        translated.ShouldContain("private void _blockData_FIRST_ONE()");
        translated.ShouldContain("private void _blockData_FIRST_TWO()");
        translated.ShouldNotContain("_blockData_FIRST_NIL");
        translated.ShouldContain("byte* _c_one = _common_ONE.Address;");
        translated.ShouldContain("n[0] = 1;");
    }

    [Theory]
    [InlineData("      INTEGER N, LOOSE|      COMMON /ONE/ N|      DATA LOOSE / 1 /", "LOOSE is given a value in a block data subprogram, and is in no common block.")]
    [InlineData("      INTEGER N|      COMMON N|      DATA N / 1 /", "A block data subprogram gives blank common its first values, and the language gives them to named blocks alone.")]
    public void Emit_WhenABlockDataSubprogramGivesAValueWhereItMayNot_ShouldSaySo(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(BlockData(body))).Message.ShouldContain(expected);
    }

    private static string BlockData(string body) =>
        ("      BLOCK DATA FIRST|" + body + "|      END|").Replace('|', (char)10);
}
