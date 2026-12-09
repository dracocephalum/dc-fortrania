using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Emit;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Statement labels, <c>GO TO</c> and loops that end at a labelled
/// statement. What the translated program prints is what the reference
/// compiler's program printed for the same source.
/// </summary>
public class CSharpEmitterJumpTests
{
    private const string Source =
        """
              PROGRAM JUMPS
              INTEGER I, J, N, S
              DOUBLE PRECISION X
        C     A loop that ends at a label, and a jump out of it.
              S = 0
              DO 10 I = 1, 10
                 IF (I .GT. 4) GO TO 20
                 S = S + I
           10 CONTINUE
           20 PRINT '(A,I4,I4)', 'left at', I, S
        C     Two loops that end at one statement, which is not CONTINUE.
              S = 0
              DO 30 I = 1, 3
              DO 30 J = 1, 4
           30 S = S + I * J
              PRINT '(A,I4,I4,I4)', 'shared', I, J, S
        C     A jump to the end of the loop it is in.
              S = 0
              DO 40 I = 1, 6
                 IF (MOD(I, 2) .EQ. 0) GO TO 40
                 S = S + I
           40 CONTINUE
              PRINT '(A,I4)', 'odd', S
        C     A loop made of jumps, backward and forward.
              N = 0
              X = 1.0D0
           50 IF (X .GT. 100.0D0) GO TO 60
              X = X * 3.0D0
              N = N + 1
              GO TO 50
           60 PRINT '(A,I4,F8.1)', 'while', N, X
        C     Out of two loops and a block at once.
              DO 80 I = 1, 5
                 DO 70 J = 1, 5
                    IF (I * J .EQ. 12) THEN
                       GO TO 90
                    END IF
           70    CONTINUE
           80 CONTINUE
           90 PRINT '(A,I4,I4)', 'found', I, J
        C     A loop that runs no turn, and one that counts down.
              S = 0
              DO 100 I = 5, 1
                 S = S + 1
          100 CONTINUE
              DO 110 I = 9, 1, -3
                 S = S + I
          110 CONTINUE
              PRINT '(A,I4,I4)', 'turns', S, I
              END
        """;

    private const string Forms =
        """
              PROGRAM FORMS
              INTEGER I, K, N, HITS(4)
              REAL R
              DOUBLE PRECISION D
        C     A computed GO TO, in and out of its list, with and without the comma.
              DO 10 I = 1, 4
                 HITS(I) = 0
           10 CONTINUE
              DO 60 I = 0, 5
                 GO TO (20, 30, 20, 40), I
                 HITS(4) = HITS(4) + 1
                 GO TO 60
           20    HITS(1) = HITS(1) + 1
                 GO TO 60
           30    HITS(2) = HITS(2) + 1
                 GO TO 60
           40    HITS(3) = HITS(3) + 1
           60 CONTINUE
              PRINT '(A,4I3)', 'computed', HITS(1), HITS(2), HITS(3), HITS(4)
              K = 0
              N = 2
              GO TO (70, 80) N * 2 - 2
           70 K = K + 1
           80 K = K + 10
              PRINT '(A,I4)', 'expression', K
        C     An arithmetic IF on each type, each sign, and with labels that repeat.
              K = 0
              DO 130 I = -1, 1
                 IF (I) 90, 100, 110
           90    K = K + 1
                 GO TO 120
          100    K = K + 10
                 GO TO 120
          110    K = K + 100
          120    R = REAL(I) * 0.5
                 IF (R) 121, 122, 121
          121    K = K + 1000
          122    D = DBLE(I) - 0.25D0
                 IF (D) 123, 123, 124
          123    K = K + 10000
          124    IF (I * I - 1) 125, 126, 126
          125    K = K + 100000
          126    CONTINUE
          130 CONTINUE
              PRINT '(A,I8)', 'arithmetic', K
        C     Under a logical IF.
              K = 0
              IF (K .EQ. 0) GO TO (140, 150), 2
          140 K = K + 1
          150 K = K + 2
              IF (K .EQ. 2) IF (K - 2) 160, 170, 160
          160 K = K + 4
          170 PRINT '(A,I4)', 'guarded', K
              END
        """;

    private const string Assigns =
        """
              PROGRAM ASSIGNS
              INTEGER K, M, N, STEP
        C     A variable given a label, and the jump with and without its list.
              N = 0
              ASSIGN 20 TO K
           10 N = N + 1
              GO TO K, (20, 30)
           20 N = N + 10
              ASSIGN 30 TO K
              GO TO 10
           30 PRINT '(A,I4)', 'listed', N
        C     The same routine reached from two places, and going back to each.
              N = 0
              ASSIGN 50 TO M
              GO TO 70
           50 N = N + 100
              ASSIGN 60 TO M
              GO TO 70
           60 PRINT '(A,I4)', 'returned', N
              GO TO 80
           70 N = N + 1
              GO TO M
        C     In a loop, and under a logical IF, the TO against the variable.
           80 N = 0
              DO 110 STEP = 1, 4
                 ASSIGN 90 TOK
                 IF (MOD(STEP, 2) .EQ. 0) ASSIGN 100 TO K
                 GO TO K
           90    N = N + 1
                 GO TO 110
          100    N = N + 10
          110 CONTINUE
              PRINT '(A,I4)', 'in a loop', N
              END
        """;

    private const string InputOutput =
        """
              PROGRAM IOJUMP
              INTEGER N, V, W, IOS
              CHARACTER*4 LINE(2)
        C     END= at the end of a file, read by a loop made of jumps.
              OPEN ( UNIT = 11, FILE = 'iojump.txt', STATUS = 'UNKNOWN' )
              WRITE ( 11, '(I4)' ) 10
              WRITE ( 11, '(I4)', ERR = 90 ) 20
              REWIND ( 11, ERR = 90 )
              N = 0
           10 READ ( 11, '(I4)', END = 20, ERR = 90 ) V
              N = N + V
              GO TO 10
           20 PRINT '(A,I4)', 'end of file', N
        C     The end again, with IOSTAT beside END=.
              READ ( 11, '(I4)', IOSTAT = IOS, END = 30 ) V
              PRINT '(A)', 'read on'
           30 IF ( IOS .LT. 0 ) PRINT '(A)', 'status below zero'
              CLOSE ( 11, STATUS = 'DELETE', ERR = 90 )
        C     ERR= on a file that is not there, alone and with IOSTAT.
              OPEN ( UNIT = 12, FILE = 'no-such-folder/none.txt',
             .       STATUS = 'OLD', ERR = 40 )
              PRINT '(A)', 'opened'
              GO TO 50
           40 PRINT '(A)', 'not opened'
           50 IOS = 0
              OPEN ( UNIT = 12, FILE = 'no-such-folder/none.txt',
             .       STATUS = 'OLD', IOSTAT = IOS, ERR = 60 )
              PRINT '(A)', 'opened'
           60 IF ( IOS .GT. 0 ) PRINT '(A)', 'status above zero'
        C     END= on an internal file of two records.
              LINE(1) = '   7'
              LINE(2) = '   8'
              READ ( LINE, '(I4)', END = 70 ) V, W, N
              PRINT '(A)', 'three read'
           70 PRINT '(A,I4,I4)', 'two read', V, W
              GO TO 100
           90 PRINT '(A)', 'failed'
          100 CONTINUE
              END
        """;

    // Files in memory, so that the test leaves nothing behind it.
    private const string InputOutputDriver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var files = new MemoryFileProvider(FortranHeap.Native);
                using var io = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [files]);
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);
                context.IO.Output = output;
                context.IO.NewLine = "\n";
                context.GetOrCreate<Library>().IOJUMP();
                return output.ToString();
            }
        """;

    private const string AlternateReturns =
        """
              PROGRAM ALTRET
              INTEGER I, N
        C     Each way back out of a subroutine with two alternate returns.
              N = 0
              DO 40 I = 1, 4
                 CALL CHECK ( I, *10, *20 )
                 N = N + 1
                 GO TO 40
           10    N = N + 10
                 GO TO 40
           20    N = N + 100
           40 CONTINUE
              PRINT '(A,I6)', 'checked', N
        C     A number that counts to no label comes back the plain way.
              N = 0
              CALL PICK ( 0, *50, *50 )
              N = N + 1
              CALL PICK ( 3, *50, *50 )
              N = N + 1
              CALL PICK ( 2, *50, *60 )
           50 N = N + 10
           60 PRINT '(A,I6)', 'picked', N
        C     An entry with one label, into the same subroutine.
              N = 0
              CALL ONLY ( 5, *70 )
              N = N + 1
           70 CALL ONLY ( -5, *80 )
              N = N + 10
           80 PRINT '(A,I6)', 'entered', N
        C     Under a logical IF, and the labels between ordinary arguments.
              N = 0
              IF ( N .EQ. 0 ) CALL MIXED ( *90, N, *100, 7 )
              N = N + 1
           90 N = N + 10
          100 PRINT '(A,I6)', 'mixed', N
              END
              SUBROUTINE CHECK ( I, *, * )
              INTEGER I
              IF ( I .EQ. 2 ) RETURN 1
              IF ( I .EQ. 3 ) RETURN 2
              RETURN
              ENTRY ONLY ( I, * )
              IF ( I .LT. 0 ) RETURN 1
              END
              SUBROUTINE PICK ( K, *, * )
              INTEGER K
              RETURN K
              END
              SUBROUTINE MIXED ( *, N, *, K )
              INTEGER N, K
              N = N + K * 100
              RETURN 2
              END
        """;

    private const string Driver =
        """
            public static string Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                context.IO.NewLine = "\n";
                context.GetOrCreate<Library>().JUMPS();
                return output.ToString();
            }
        """;

    private static readonly string FormsDriver = Driver.Replace("JUMPS", "FORMS", StringComparison.Ordinal);

    [Fact]
    public void Run_WhenAProgramJumpsAndItsLoopsEndAtLabels_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var result = program.Run<string>("Run");

        // Assert
        result.ShouldBe(
            """
            left at   5  10
            shared   4   5  60
            odd   9
            while   5   243.0
            found   3   4
            turns  18   0

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Run_WhenAProgramHasComputedJumpsAndArithmeticIfs_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Forms, FormsDriver);

        // Act
        var result = program.Run<string>("Run");

        // Assert
        result.ShouldBe(
            """
            computed  2  1  1  2
            expression  10
            arithmetic  122111
            guarded   2

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Run_WhenAProgramAssignsLabelsAndJumpsByThem_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Assigns, Driver.Replace("JUMPS", "ASSIGNS", StringComparison.Ordinal));

        // Act
        var result = program.Run<string>("Run");

        // Assert
        result.ShouldBe(
            """
            listed  12
            returned 102
            in a loop  22

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Run_WhenInputAndOutputNameLabelsForAFailureAndForTheEndOfAFile_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(InputOutput, InputOutputDriver);

        // Act
        var result = program.Run<string>("Run");

        // Assert
        result.ShouldBe(
            """
            end of file  30
            read on
            not opened
            status above zero
            two read   7   8

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Emit_WhenAStatementHasNoIostatBesideItsLabels_ShouldEndTheProgramForWhatNeitherAnswersFor()
    {
        // Act
        var translated = TranslatedProgram.Translate(InputOutput)[0];

        // Assert
        translated.ShouldContain("_io.Require(_status");
        translated.ShouldContain("if (_status");
    }

    [Fact]
    public void Run_WhenSubroutinesComeBackByAlternateReturns_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(AlternateReturns, Driver.Replace("JUMPS", "ALTRET", StringComparison.Ordinal));

        // Act
        var result = program.Run<string>("Run");

        // Assert
        result.ShouldBe(
            """
            checked   112
            picked     2
            entered     1
            mixed   700

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Emit_WhenASubroutineHasAlternateReturns_ShouldGiveBackANumberAndLeaveTheAsterisksOutOfItsParameters()
    {
        // Act
        var translated = string.Join("\n", TranslatedProgram.Translate(AlternateReturns));

        // Assert
        translated.ShouldContain("public int CHECK(int* i)");
        translated.ShouldContain("public int ONLY(int* i)");
        translated.ShouldContain("public int MIXED(int* n, int* k)");
        translated.ShouldContain("return 2;");
        translated.ShouldContain("return 0;");
    }

    [Theory]
    [InlineData("      SUBROUTINE S|      CALL T ( *10 )|   10 CONTINUE|      END|      SUBROUTINE T|      END", 2)]
    [InlineData("      SUBROUTINE S|      CALL T|      END|      SUBROUTINE T ( * )|      RETURN 1|      END", 2)]
    [InlineData("      SUBROUTINE S|      CALL T ( *10, *10 )|   10 CONTINUE|      END|      SUBROUTINE T ( * )|      RETURN 1|      END", 2)]
    [InlineData("      SUBROUTINE S|      CALL T ( *10 )|      END|      SUBROUTINE T ( * )|      RETURN 1|      END", 2)]
    public void Emit_WhenACallAndItsSubroutineDisagreeOnAlternateReturns_ShouldSayWhere(string source, int line)
    {
        // Act & Assert
        var exception = Should.Throw<FortranAnalysisException>(
            () => TranslatedProgram.Translate(source.Replace('|', '\n') + "\n"));
        exception.Line.ShouldBe(line);
    }

    [Fact]
    public void Emit_WhenAnAssignedJumpGivesNoList_ShouldTestForEveryLabelItsVariableIsGiven()
    {
        // Act
        var translated = TranslatedProgram.Translate(Assigns)[0];

        // Assert: M is given 50 and 60, and K, in the loop, 90 and 100.
        translated.ShouldContain("m = 50;");
        translated.ShouldContain("if (m == 50)");
        translated.ShouldContain("else if (m == 60)");
        translated.ShouldContain("if (k == 20)");
        translated.ShouldContain("else if (k == 30)");
    }

    [Fact]
    public void Emit_WhenAnArithmeticIfNamesALabelTwice_ShouldTestOnce()
    {
        // Act
        var translated = TranslatedProgram.Translate(Forms)[0];

        // Assert
        translated.ShouldContain("else if (_sign3 == 0)");
        translated.ShouldContain("if (_sign4 == 0)");
        translated.ShouldContain("if (_sign5 <= 0)");
        translated.ShouldContain("if (_sign6 < 0)");
    }

    [Fact]
    public void Emit_WhenALabelIsJumpedTo_ShouldWriteItAndTheJump_AndNoLabelNothingJumpsTo()
    {
        // Act
        var translated = TranslatedProgram.Translate(Source)[0];

        // Assert
        translated.ShouldContain("goto L20;");
        translated.ShouldContain("L20: ;");
        translated.ShouldContain("L40: ;");

        // The labels 10, 30 and 100 only end loops.
        translated.ShouldNotContain("L10:");
        translated.ShouldNotContain("L30:");
        translated.ShouldNotContain("L100:");
    }

    [Theory]
    [InlineData("      SUBROUTINE S|      GO TO 10|      DO 20 I = 1, 3|   10 CONTINUE|   20 CONTINUE|      END", "Line 2: a GO TO into a block or a loop from outside it, to the label 10 on line 4, cannot be translated yet.")]
    [InlineData("      SUBROUTINE S ( A )|      LOGICAL A|      IF ( A ) THEN|   10 CONTINUE|      END IF|      GO TO 10|      END", "Line 6: a GO TO into a block or a loop from outside it, to the label 10 on line 4, cannot be translated yet.")]
    [InlineData("      SUBROUTINE S|      DO 10 I = 1, 3|      DO 10 J = 1, 3|   10 CONTINUE|      GO TO 10|      END", "Line 5: a GO TO into a block or a loop from outside it, to the label 10 on line 4, cannot be translated yet.")]
    public void Emit_WhenAJumpGoesIntoABlockFromOutsideIt_ShouldSayWhereAndRefuse(string source, string message)
    {
        // Act & Assert
        var exception = Should.Throw<FortranUnsupportedConstructException>(
            () => TranslatedProgram.Translate(source.Replace('|', '\n') + "\n"));
        exception.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("      SUBROUTINE S|      GO TO 10|      END", 2)]
    [InlineData("      SUBROUTINE S|   10 CONTINUE|   10 CONTINUE|      END", 3)]
    [InlineData("      SUBROUTINE S ( A )|      LOGICAL A|      IF ( A ) THEN|      GO TO 10|   10 ELSE|      END IF|      END", 4)]
    [InlineData("      SUBROUTINE S|   10 INTEGER N|      GO TO 10|      END", 3)]
    [InlineData("      SUBROUTINE S ( I )|      INTEGER I|      GO TO ( 10, 20 ), I|   10 CONTINUE|      END", 3)]
    [InlineData("      SUBROUTINE S ( I )|      INTEGER I|      IF ( I ) 10, 20, 10|   10 CONTINUE|      END", 3)]
    [InlineData("      SUBROUTINE S|      INTEGER K|      ASSIGN 10 TO K|      END", 3)]
    [InlineData("      SUBROUTINE S|      INTEGER K|      GO TO K|      END", 3)]
    [InlineData("      SUBROUTINE S|      INTEGER K|      ASSIGN 10 TO K|      GO TO K, ( 10, 20 )|   10 CONTINUE|      END", 4)]
    [InlineData("      SUBROUTINE S|      REWIND ( 9, ERR = 10 )|      END", 2)]
    [InlineData("      SUBROUTINE S|      INTEGER K|      K = 10|      REWIND ( 9, ERR = K )|   10 CONTINUE|      END", 4)]
    public void Emit_WhenALabelIsMissingTwiceThereOrNoPlaceToJumpTo_ShouldSayWhere(string source, int line)
    {
        // Act & Assert
        var exception = Should.Throw<FortranAnalysisException>(
            () => TranslatedProgram.Translate(source.Replace('|', '\n') + "\n"));
        exception.Line.ShouldBe(line);
    }
}
