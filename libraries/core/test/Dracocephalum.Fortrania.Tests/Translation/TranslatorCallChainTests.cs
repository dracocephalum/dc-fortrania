using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Chains of calls that take their buffers from every place there is, one
/// inside another: procedures with a place in the arena, procedures that
/// call themselves or each other and take a frame at each call, one
/// called from such a chain, calls through a procedure argument that come
/// back into a procedure while it runs, and a unit with two entry points.
/// Each call writes a number of its own over its buffers as it begins and
/// finds it there as it ends, so two calls given the same bytes would
/// show. The expected lines are what the reference compiler's program
/// printed.
/// </summary>
public sealed class TranslatorCallChainTests : IDisposable
{
    private const string Source =
        """
              SUBROUTINE CHAINS
              INTEGER ID, BAD
              EXTERNAL REC, PLAIN, PING
              ID = 0
              BAD = 0
              CALL PLAIN(3, ID, BAD)
              PRINT *, 'PLAIN', ID, BAD
              CALL REC(4, ID, BAD)
              PRINT *, 'REC', ID, BAD
              CALL PING(5, ID, BAD)
              PRINT *, 'PING', ID, BAD
              CALL VIA(REC, 3, ID, BAD)
              PRINT *, 'VIA REC', ID, BAD
              CALL VIA(PLAIN, 2, ID, BAD)
              PRINT *, 'VIA PLAIN', ID, BAD
              CALL VIA(PING, 4, ID, BAD)
              PRINT *, 'VIA PING', ID, BAD
              CALL TWICE(2, ID, BAD)
              CALL AGAIN(3, ID, BAD)
              PRINT *, 'ENTRY', ID, BAD
              END
        C     A routine with a place: a large buffer and a small one. It calls
        C     into the chains that come back to themselves, and a routine
        C     through an argument that comes back into this one while it runs.
              SUBROUTINE PLAIN(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(2000)
              INTEGER SMALL(12)
              EXTERNAL REC, LEAF
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 2000
                 BIG(I) = MINE * 10000 + I
           10 CONTINUE
              DO 20 I = 1, 12
                 SMALL(I) = MINE + I
           20 CONTINUE
              IF (DEPTH .GT. 0) THEN
                 CALL REC(DEPTH - 1, ID, BAD)
                 CALL VIA(LEAF, DEPTH, ID, BAD)
                 CALL VIA(REC, DEPTH - 1, ID, BAD)
              END IF
              DO 30 I = 1, 2000
                 IF (BIG(I) .NE. MINE * 10000 + I) BAD = BAD + 1
           30 CONTINUE
              DO 40 I = 1, 12
                 IF (SMALL(I) .NE. MINE + I) BAD = BAD + 1
           40 CONTINUE
              END
        C     A routine with a place that calls nothing.
              SUBROUTINE LEAF(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(1500)
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 1500
                 BIG(I) = MINE * 10000 + I + DEPTH
           10 CONTINUE
              DO 20 I = 1, 1500
                 IF (BIG(I) .NE. MINE * 10000 + I + DEPTH) BAD = BAD + 1
           20 CONTINUE
              END
        C     A routine that calls itself, twice in one body, with a large
        C     buffer and a small one at every depth, and that passes itself to
        C     a routine that calls it back.
              RECURSIVE SUBROUTINE REC(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(3000)
              INTEGER SMALL(10)
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 3000
                 BIG(I) = MINE * 10000 + I
           10 CONTINUE
              DO 20 I = 1, 10
                 SMALL(I) = MINE - I
           20 CONTINUE
              IF (DEPTH .GT. 0) THEN
                 CALL REC(DEPTH - 1, ID, BAD)
                 CALL BENEATH(MINE, ID, BAD)
                 IF (MOD(DEPTH, 2) .EQ. 0) CALL PING(DEPTH - 1, ID, BAD)
                 IF (DEPTH .EQ. 3) CALL VIA(REC, 1, ID, BAD)
                 CALL REC(DEPTH - 2, ID, BAD)
              END IF
              DO 30 I = 1, 3000
                 IF (BIG(I) .NE. MINE * 10000 + I) BAD = BAD + 1
           30 CONTINUE
              DO 40 I = 1, 10
                 IF (SMALL(I) .NE. MINE - I) BAD = BAD + 1
           40 CONTINUE
              END
        C     A routine that never comes back to itself, and is called from a
        C     chain that does.
              SUBROUTINE BENEATH(FROM, ID, BAD)
              INTEGER FROM, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(2500)
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 2500
                 BIG(I) = MINE * 10000 + I + FROM
           10 CONTINUE
              DO 20 I = 1, 2500
                 IF (BIG(I) .NE. MINE * 10000 + I + FROM) BAD = BAD + 1
           20 CONTINUE
              END
        C     Two routines that call each other, with buffers of other sizes.
              RECURSIVE SUBROUTINE PING(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(9000)
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 9000
                 BIG(I) = MINE * 10000 + I
           10 CONTINUE
              IF (DEPTH .GT. 0) CALL PONG(DEPTH - 1, ID, BAD)
              DO 20 I = 1, 9000
                 IF (BIG(I) .NE. MINE * 10000 + I) BAD = BAD + 1
           20 CONTINUE
              END
              RECURSIVE SUBROUTINE PONG(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              REAL BIG(1100)
              CHARACTER*5000 TEXT
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 1100
                 BIG(I) = MINE + I
           10 CONTINUE
              TEXT = ' '
              TEXT(1:1) = CHAR(65 + MOD(MINE, 26))
              TEXT(5000:5000) = CHAR(97 + MOD(MINE, 26))
              IF (DEPTH .GT. 0) CALL PING(DEPTH - 1, ID, BAD)
              DO 20 I = 1, 1100
                 IF (BIG(I) .NE. MINE + I) BAD = BAD + 1
           20 CONTINUE
              IF (TEXT(1:1) .NE. CHAR(65 + MOD(MINE, 26))) BAD = BAD + 1
              IF (TEXT(5000:5000) .NE. CHAR(97 + MOD(MINE, 26))) BAD = BAD + 1
              IF (TEXT(2:4999) .NE. ' ') BAD = BAD + 1
              END
        C     A routine that calls what it is passed, with a buffer of its own
        C     around the call.
              SUBROUTINE VIA(F, DEPTH, ID, BAD)
              EXTERNAL F
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(1200)
              ID = ID + 1
              MINE = ID
              DO 10 I = 1, 1200
                 BIG(I) = MINE * 10000 - I
           10 CONTINUE
              CALL F(DEPTH, ID, BAD)
              DO 20 I = 1, 1200
                 IF (BIG(I) .NE. MINE * 10000 - I) BAD = BAD + 1
           20 CONTINUE
              END
        C     A unit with two entry points, which share its buffers.
              SUBROUTINE TWICE(DEPTH, ID, BAD)
              INTEGER DEPTH, ID, BAD, MINE, I
              DOUBLE PRECISION BIG(1700)
              EXTERNAL REC
              ID = ID + 1
              MINE = ID
              GO TO 5
              ENTRY AGAIN(DEPTH, ID, BAD)
              ID = ID + 2
              MINE = ID
            5 CONTINUE
              DO 10 I = 1, 1700
                 BIG(I) = MINE * 10000 + I
           10 CONTINUE
              CALL REC(DEPTH, ID, BAD)
              CALL VIA(REC, DEPTH, ID, BAD)
              DO 20 I = 1, 1700
                 IF (BIG(I) .NE. MINE * 10000 + I) BAD = BAD + 1
           20 CONTINUE
              END
        C     A routine that calls itself and stops at the bottom.
              RECURSIVE SUBROUTINE FALL(DEPTH)
              INTEGER DEPTH, I
              DOUBLE PRECISION BIG(4000)
              DO 10 I = 1, 4000
                 BIG(I) = DEPTH
           10 CONTINUE
              IF (DEPTH .EQ. 0) STOP
              CALL VIA2(DEPTH - 1)
              BIG(1) = BIG(2)
              END
              SUBROUTINE VIA2(DEPTH)
              INTEGER DEPTH
              DOUBLE PRECISION BIG(6000)
              BIG(1) = DEPTH
              CALL FALL(DEPTH)
              BIG(2) = BIG(1)
              END
        """;

    private static readonly string[] Expected =
    [
        " PLAIN          22           0",
        " REC          57           0",
        " PING          63           0",
        " VIA REC          84           0",
        " VIA PLAIN          97           0",
        " VIA PING         103           0",
        " ENTRY         166           0",
    ];

    private const string Driver =
        """
        using Dracocephalum.Fortrania.Runtime;

        namespace Translated;

        public static unsafe class Driver
        {
            public static string[] Run()
            {
                var results = new System.Collections.Generic.List<string>();
                foreach (var placement in new[] { LocalBufferPlacement.Balanced, LocalBufferPlacement.Stack, LocalBufferPlacement.Arena })
                {
                    using var output = new System.IO.StringWriter();
                    using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = placement }, FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                    context.IO.Output = output;
                    context.IO.NewLine = "~";
                    var library = context.GetOrCreate<Example.Toolkit.Core>();
                    library.CHAINS();

                    // A STOP nine calls down, through procedures that take
                    // frames and one that has a place.
                    var depth = 4;
                    var stopped = false;
                    try
                    {
                        library.FALL(&depth);
                    }
                    catch (FortranStopException)
                    {
                        stopped = true;
                    }

                    var isClean = context.DynamicLayoutArena.IsEmpty && context.StaticLayoutArena.Depth == 0;
                    library.CHAINS();
                    results.Add($"{placement}|{output}|{stopped}|{isClean}|{context.DynamicLayoutArena.IsEmpty}|{context.DynamicLayoutArena.HeldBytes}");
                }

                return [.. results];
            }
        }
        """;

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "chains-" + Guid.NewGuid().ToString("N"));

    public TranslatorCallChainTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenCallsOfEveryKindRunInsideOneAnother_ShouldGiveEachItsOwnBuffersWhereverTheContextKeepsThem()
    {
        // Arrange: translated as a library is, so that each procedure is
        // given its place or none.
        Directory.CreateDirectory(Path.Combine(_root, "core"));
        File.WriteAllText(Path.Combine(_root, "core", "chains.f"), Source);
        var result = Translator.Run(
            [
                new TranslationProject
                {
                    Name = "Example.Toolkit",
                    Settings =
                    [
                        new TranslationOptions
                        {
                            Folder = _root,
                            Output = "out/Example.Toolkit",
                            Sources = [new TranslationOptions.SourceOptions { Name = "Core", Files = [new TranslationOptions.FileOptions { Paths = ["core/*.f"] }] }],
                        },
                    ],
                    Summary = Path.Combine(_root, "out", "Example.Toolkit", ProjectSummary.GetFileName("Example.Toolkit")),
                },
            ],
            new TranslationRunOptions());
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(Driver));

        // Act
        var runs = program.Run<string[]>("Run").Select(run => run.Split('|')).ToArray();

        // Assert: the same lines twice, the second time after a call
        // that a STOP ended, which left nothing behind.
        runs.Select(run => run[0]).ShouldBe(["Balanced", "Stack", "Arena"]);
        foreach (var run in runs)
        {
            run[1].Split('~', StringSplitOptions.RemoveEmptyEntries).ShouldBe([.. Expected, .. Expected], run[0]);
            run[2..5].ShouldBe(["True", "True", "True"], run[0]);
        }

        // Frames are taken in a context that does not keep everything on
        // the stack, and the arena keeps a block for the next call; one
        // that chose the stack never takes any.
        long.Parse(runs[0][5], System.Globalization.CultureInfo.InvariantCulture).ShouldBeGreaterThan(0);
        runs[1][5].ShouldBe("0");
        long.Parse(runs[2][5], System.Globalization.CultureInfo.InvariantCulture).ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Emit_WhenASubroutineThatCallsItselfPassesItself_ShouldPassItAsAnyProcedure()
    {
        // Act
        var translated = TranslatedProgram.Translate(
            "      RECURSIVE SUBROUTINE R ( N )|      INTEGER N|      IF ( N .GT. 0 ) CALL V ( R, N - 1 )|      END|      SUBROUTINE V ( F, N )|      EXTERNAL F|      INTEGER N|      CALL F ( N )|      END|"
                .Replace('|', (char)10));

        // Assert
        translated.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void Emit_WhenASubroutineThatIsNotRecursivePassesItself_ShouldRefuseIt()
    {
        // Act & Assert
        Should.Throw<Exception>(() => TranslatedProgram.Translate(
            "      SUBROUTINE R ( N )|      INTEGER N|      CALL V ( R, N )|      END|".Replace('|', (char)10)))
            .Message.ShouldContain("R is used as a value, and it is a subroutine.");
    }
}
