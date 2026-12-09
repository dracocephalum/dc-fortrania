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
    public void Emit_WhenALabelIsMissingTwiceThereOrNoPlaceToJumpTo_ShouldSayWhere(string source, int line)
    {
        // Act & Assert
        var exception = Should.Throw<FortranAnalysisException>(
            () => TranslatedProgram.Translate(source.Replace('|', '\n') + "\n"));
        exception.Line.ShouldBe(line);
    }
}
