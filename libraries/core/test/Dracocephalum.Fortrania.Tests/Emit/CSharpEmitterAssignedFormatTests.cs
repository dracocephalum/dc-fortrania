using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// The last statements of FORTRAN 77 the validation suite asked for: a
/// format given by a variable that <c>ASSIGN</c> gave a label, a function
/// of the language passed as an argument, and <c>PAUSE</c>. The expected
/// lines are what the reference compiler's program printed.
/// </summary>
public class CSharpEmitterAssignedFormatTests
{
    private const string Source =
        """
              PROGRAM LST
              INTRINSIC IABS, SIN, DSQRT, MOD, NINT, CABS, ATAN2, DPROD, CONJG
              EXTERNAL OWN
              INTEGER F, I, IAPPLY, IAPPL2, NAPPLY
              REAL APPLY, APPLY2, CAPPLY, OWN
              DOUBLE PRECISION DAPPLY, PAPPLY
              COMPLEX ZAPPLY, Z
              ASSIGN 10 TO F
              WRITE ( *, F ) 1, 2
              ASSIGN 20 TO F
              WRITE ( *, F ) 3, 4
              DO 5 I = 1, 2
                 IF ( I .EQ. 1 ) ASSIGN 30 TO F
                 IF ( I .EQ. 2 ) ASSIGN 10 TO F
                 WRITE ( *, FMT = F ) I, I * I
            5 CONTINUE
           10 FORMAT ( 1X, 'ten', 2I4 )
           20 FORMAT ( 1X, 'twenty', 2I6 )
           30 FORMAT ( 1X, 'thirty', I2, ' and', I2 )
              PRINT '(A,2I5)', 'integer ', IAPPLY ( IABS, -7 ),
             $   IAPPL2 ( MOD, 17, 5 )
              PRINT '(A,3F10.6)', 'real ', APPLY ( SIN, 0.5 ),
             $   APPLY2 ( ATAN2, 1.0, 2.0 ), APPLY ( OWN, 0.5 )
              PRINT '(A,2F20.15)', 'double ', DAPPLY ( DSQRT, 2.0D0 ),
             $   PAPPLY ( DPROD, 1.1, 2.2 )
              Z = ( 3.0, -4.0 )
              PRINT '(A,I5,3F8.3)', 'others ', NAPPLY ( NINT, 2.5 ),
             $   CAPPLY ( CABS, Z ), ZAPPLY ( CONJG, Z )
              PAUSE
              PAUSE 7
              PAUSE 'it''s here'
              PRINT '(A)', 'after the pauses'
              END
              INTEGER FUNCTION IAPPLY ( G, N )
              INTEGER G, N
              EXTERNAL G
              IAPPLY = G ( N ) + 1
              END
              INTEGER FUNCTION IAPPL2 ( G, N, M )
              INTEGER G, N, M
              IAPPL2 = G ( N, M )
              END
              INTEGER FUNCTION NAPPLY ( G, X )
              INTEGER G
              REAL X
              NAPPLY = G ( X )
              END
              REAL FUNCTION APPLY ( G, X )
              REAL G, X
              APPLY = G ( X )
              END
              REAL FUNCTION APPLY2 ( G, X, Y )
              REAL G, X, Y
              APPLY2 = G ( X, Y )
              END
              REAL FUNCTION CAPPLY ( G, Z )
              REAL G
              COMPLEX Z
              CAPPLY = G ( Z )
              END
              COMPLEX FUNCTION ZAPPLY ( G, Z )
              COMPLEX G, Z
              ZAPPLY = G ( Z )
              END
              DOUBLE PRECISION FUNCTION DAPPLY ( G, X )
              DOUBLE PRECISION G, X
              DAPPLY = G ( X )
              END
              DOUBLE PRECISION FUNCTION PAPPLY ( G, X, Y )
              DOUBLE PRECISION G
              REAL X, Y
              PAPPLY = G ( X, Y )
              END
              REAL FUNCTION OWN ( X )
              REAL X
              OWN = X * 100.0
              END
        """;

    private static readonly string[] Expected =
    [
        " ten   1   2",
        " twenty     3     4",
        " thirty 1 and 1",
        " ten   2   4",
        "integer     8    2",
        "real   0.479426  0.463648 50.000000",
        "double    1.414213562373095   2.420000104904176",
        "others     3   5.000   3.000   4.000",
        "after the pauses",
    ];

    private const string Driver =
        """
            public static string[] Run()
            {
                using var output = new System.IO.StringWriter();
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                context.IO.Output = output;
                var told = new System.Collections.Generic.List<string>();
                context.Pausing += (_, pausing) =>
                {
                    told.Add(pausing.ProgramUnit.Name + ":" + pausing.Text);
                    pausing.Response = FortranPauseResponse.Resume;
                };
                context.IO.NewLine = "~";
                context.GetOrCreate<Library>().LST();
                return [output.ToString(), string.Join('|', told)];
            }
        """;

    [Fact]
    public void Run_WhenAProgramAssignsFormatsPassesFunctionsOfTheLanguageAndPauses_ShouldPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var program = TranslatedProgram.Compile(Source, Driver);

        // Act
        var written = program.Run<string[]>("Run");

        // Assert: whoever is told of each PAUSE has the program go on.
        written[0].Split('~', StringSplitOptions.RemoveEmptyEntries).ShouldBe(Expected);
        written[1].ShouldBe("LST:|LST:7|LST:it's here");
    }

    [Fact]
    public void Emit_WhenAFormatIsAVariable_ShouldTestItAgainstTheFormatLabelsItIsAssigned()
    {
        // Act: the label of a statement that is no FORMAT is left out.
        var translated = TranslatedProgram.Translate(Unit(
            "      INTEGER F|      ASSIGN 10 TO F|      ASSIGN 20 TO F|      ASSIGN 30 TO F|      WRITE ( 6, F ) 1|   10 FORMAT ( I1 )|   20 FORMAT ( I2 )|   30 CONTINUE"))[0];

        // Assert
        translated.ShouldContain("(f == 10 ? \"( I1 )\"u8 : \"( I2 )\"u8)");
    }

    [Theory]
    [InlineData("      INTEGER F|      ASSIGN 30 TO F|      WRITE ( 6, F ) 1|   30 CONTINUE", "The format is the variable F, and no ASSIGN of the program unit gives it the label of a FORMAT statement.")]
    [InlineData("      INTRINSIC MAX|      CALL T ( MAX )", "MAX as an argument: a function of the language is passed under a specific name")]
    [InlineData("      INTRINSIC LEN|      CALL T ( LEN )", "LEN as an argument: a function of the language is passed under a specific name")]
    public void Emit_WhenWhatIsAskedCannotBeDone_ShouldSayWhy(string body, string expected)
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(Unit(body))).Message.ShouldContain(expected);
    }

    [Fact]
    public void Emit_WhenAFunctionOfTheLanguageIsPassed_ShouldPassTheRuntimesMethodOfItsName()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTRINSIC DSQRT|      CALL T ( DSQRT )"))[0];

        // Assert
        translated.ShouldContain("&global::Dracocephalum.Fortrania.Runtime.FortranSpecificFunctions.DSQRT, this");
    }

    [Fact]
    public void Emit_WhenStopHasACharacterConstant_ShouldSayItOnTheErrorUnitAndStop()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      STOP 'DONE'"))[0];

        // Assert
        translated.ShouldContain("STOP DONE");
        translated.ShouldContain("throw new FortranStopException(this, ProgramUnits.S.Value, 0, \"DONE\"u8);");
    }

    [Fact]
    public void Emit_WhenStopHasDigits_ShouldSayTheNumberOnTheErrorUnitAndStopWithIt()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      INTEGER N|      IF ( N .EQ. 1 ) STOP 00042|      STOP"))[0];

        // Assert: a STOP by itself says nothing.
        translated.ShouldContain("STOP 42");
        translated.ShouldContain("throw new FortranStopException(this, ProgramUnits.S.Value, 42);");
        translated.Split("_io.WriteFormatted").Length.ShouldBe(2);
    }

    [Fact]
    public void Emit_WhenAProgramPauses_ShouldTellTheContextWhatTheStatementHasAfterTheWord()
    {
        // Act
        var translated = TranslatedProgram.Translate(Unit("      PAUSE|      PAUSE 00007|      PAUSE 'mount it'"))[0];

        // Assert
        translated.ShouldContain("_context.Pause(this, ProgramUnits.S.Value);");
        translated.ShouldContain("_context.Pause(this, ProgramUnits.S.Value, \"7\"u8);");
        translated.ShouldContain("_context.Pause(this, ProgramUnits.S.Value, \"mount it\"u8);");
    }

    private static string Unit(string body) =>
        ("      SUBROUTINE S|" + body + "|      END|").Replace('|', (char)10);
}
