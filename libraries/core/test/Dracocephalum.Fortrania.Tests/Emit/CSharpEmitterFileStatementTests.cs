using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// <c>ENDFILE</c>, what <c>INQUIRE</c> answers of a connection, and
/// <c>BLANK</c> in <c>OPEN</c> with <c>BN</c> and <c>BZ</c> in a format,
/// on scratch files. The expected lines are what the reference compiler's
/// program printed.
/// </summary>
public class CSharpEmitterFileStatementTests
{
    private const string Source =
        """
              PROGRAM FIO
              INTEGER I, J, N, IOS, RL, NR
              DOUBLE PRECISION X
              CHARACTER*8 LINE
              CHARACTER*12 AC, SQ, DR, FM, FD, UF, BL
              OPEN ( 21, STATUS = 'SCRATCH' )
              DO 10 I = 1, 5
                 WRITE ( 21, '(I4)' ) I * 11
           10 CONTINUE
              ENDFILE ( 21 )
              BACKSPACE ( 21 )
              BACKSPACE ( 21 )
              READ ( 21, '(I4)' ) N
              PRINT '(A,I4)', 'backspaced ', N
              REWIND ( 21 )
              READ ( 21, '(I4)' ) N
              READ ( 21, '(I4)' ) N
              ENDFILE ( UNIT = 21, IOSTAT = IOS )
              REWIND ( 21 )
              N = 0
           20 READ ( 21, '(A)', END = 30 ) LINE
              N = N + 1
              GO TO 20
           30 PRINT '(A,2I4)', 'records ', N, IOS
              CLOSE ( 21 )
              OPEN ( 22, STATUS = 'SCRATCH', FORM = 'UNFORMATTED' )
              WRITE ( 22 ) 1.5D0
              WRITE ( 22 ) 2.5D0
              WRITE ( 22 ) 3.5D0
              REWIND 22
              READ ( 22 )
              ENDFILE 22
              REWIND 22
              N = 0
           40 READ ( 22, END = 50 )
              N = N + 1
              GO TO 40
           50 PRINT '(A,I4)', 'unformatted ', N
              OPEN ( 23, STATUS = 'SCRATCH', BLANK = 'ZERO' )
              WRITE ( 23, '(A)' ) ' 1 2  3 . 5 '
              WRITE ( 23, '(A)' ) ' 1 2  3 . 5 '
              WRITE ( 23, '(A)' ) ' 1 2  3 . 5 '
              REWIND 23
              READ ( 23, '(I5,F7.2)' ) I, X
              PRINT '(A,I8,F12.4)', 'zero ', I, X
              READ ( 23, '(BN,I5,F7.2)' ) I, X
              PRINT '(A,I8,F12.4)', 'bn ', I, X
              READ ( 23, '(BN,I5,BZ,F7.2)' ) I, X
              PRINT '(A,I8,F12.4)', 'mixed ', I, X
              OPEN ( 24, STATUS = 'SCRATCH', ACCESS = 'DIRECT', RECL = 20,
             $   FORM = 'FORMATTED' )
              WRITE ( 24, '(A)', REC = 3 ) ' 1 2'
              READ ( 24, '(BZ,2I2)', REC = 3 ) I, J
              PRINT '(A,2I4)', 'direct ', I, J
              OPEN ( 25, STATUS = 'SCRATCH', ACCESS = 'DIRECT', RECL = 16 )
              WRITE ( 25, REC = 7 ) 1.0D0
              DO 60 I = 22, 26
                 INQUIRE ( UNIT = I, ACCESS = AC, SEQUENTIAL = SQ, DIRECT = DR,
             $      FORM = FM, FORMATTED = FD, UNFORMATTED = UF, BLANK = BL,
             $      RECL = RL, NEXTREC = NR )
                 PRINT '(I3,7(1X,A),2I12)', I, AC, SQ, DR, FM, FD, UF, BL, RL,
             $      NR
           60 CONTINUE
              END
        """;

    private static readonly string[] Expected =
    [
        "backspaced   55",
        "records    2   0",
        "unformatted    1",
        "zero     1020     30.0500",
        "bn       12      3.5000",
        "mixed       12     30.0500",
        "direct    1   2",
        " 22 SEQUENTIAL   YES          NO           UNFORMATTED  NO           YES          UNDEFINED     2147483647           0",
        " 23 SEQUENTIAL   YES          NO           FORMATTED    YES          NO           ZERO          2147483647           0",
        " 24 DIRECT       NO           YES          FORMATTED    YES          NO           NULL                  20           4",
        " 25 DIRECT       NO           YES          UNFORMATTED  NO           YES          UNDEFINED             16           8",
        " 26 UNDEFINED    UNKNOWN      UNKNOWN      UNDEFINED    UNKNOWN      UNKNOWN      UNDEFINED             -1           0",
    ];

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.GetOrCreate<Library>().FIO();
                return output.ToString();
            }
        """;

    [Fact]
    public void Run_WhenAProgramEndsFilesAndAsksAboutUnitsAndReadsBlanksAsZeros_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act: the line ending is left as it is, since the program reads
        // back what it writes to its files.
        var lines = program.Run<string>("Run").Split([(char)13, (char)10], StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }
}
