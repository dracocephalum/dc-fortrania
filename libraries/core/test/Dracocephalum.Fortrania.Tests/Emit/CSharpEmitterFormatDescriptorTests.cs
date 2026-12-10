using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The edit descriptors that came last: <c>S</c>, <c>SP</c> and <c>SS</c>,
/// <c>T</c>, <c>TL</c> and <c>TR</c>, and <c>EN</c> of Fortran 90, in
/// <c>FORMAT</c> statements and in character constants, written and
/// read. The expected lines are what the reference compiler's program
/// printed.
/// </summary>
public class CSharpEmitterFormatDescriptorTests
{
    private const string Source =
        """
              PROGRAM FMT
              INTEGER I, J
              DOUBLE PRECISION X, Y
              CHARACTER*20 LINE
              X = 12345.678D0
              Y = -0.00042D0
              WRITE ( *, 10 ) 7, -7, X, Y
           10 FORMAT ( 1X, SP, 2I5, F12.3, SS, E12.4 )
              WRITE ( *, 20 ) X, Y, 1.0D0, 999999.5D0
           20 FORMAT ( 1X, 4EN14.3 )
              WRITE ( *, 30 ) 'right', 'left', 42
           30 FORMAT ( T20, A, T2, A, TR3, I3, TL6, '*' )
              WRITE ( *, '(1X,SP,EN12.2,S,EN12.2E3,T40,I2)' ) X, X, 5
              LINE = '  123  456   78.5 99'
              READ ( LINE, '(T8,I5,T1,I5,TR8,F5.1,TL12,I3)' ) I, J, X, K
              PRINT '(A,2I6,F8.2,I5)', 'read ', I, J, X, K
              END
        """;

    private static readonly string[] Expected =
    [
        "    +7   -7  +12345.678 -0.4200E-03",
        "     12.346E+03  -420.000E-06     1.000E+00     1.000E+06",
        " left*   42        right",
        "   +12.35E+03  12.35E+003               5",
        "read    456   123   78.50   45",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().FMT();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenFormatsSetSignsAndColumnsAndWriteExponentsInThrees_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var lines = program.Run<string>("Run").Split('~', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }
}
