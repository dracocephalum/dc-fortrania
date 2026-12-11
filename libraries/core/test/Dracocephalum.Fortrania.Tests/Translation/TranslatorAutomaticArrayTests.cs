using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Local arrays whose size an argument gives, which are Fortran 90's: of
/// one dimension and two, with lower bounds of their own, of no elements,
/// large, of character values, in a routine that calls itself, and
/// beside buffers of a size that is known. The expected lines are what
/// the reference compiler's program printed.
/// </summary>
public sealed class TranslatorAutomaticArrayTests : IDisposable
{
    private const string Source =
        """
              SUBROUTINE AUTO
              DOUBLE PRECISION S
              INTEGER K
              CALL ONE(5, S)
              PRINT *, 'ONE', S
              CALL TWO(3, 4, S)
              PRINT *, 'TWO', S
              CALL BIG(100000, S)
              PRINT *, 'BIG', S
              CALL TXT(6)
              CALL NONE(0, S)
              PRINT *, 'NONE', S
              S = 0.0D0
              CALL RECA(4, S)
              PRINT *, 'RECA', S
              CALL MIX(7, S)
              PRINT *, 'MIX', S
              DO 10 K = 1, 3
                 CALL ONE(K * 1000, S)
           10 CONTINUE
              PRINT *, 'LOOP', S
              END
              SUBROUTINE ONE(N, S)
              INTEGER N, I
              DOUBLE PRECISION S, W(N)
              DO 10 I = 1, N
                 W(I) = I * 1.5D0
           10 CONTINUE
              S = 0.0D0
              DO 20 I = 1, N
                 S = S + W(I)
           20 CONTINUE
              END
              SUBROUTINE TWO(M, N, S)
              INTEGER M, N, I, J
              DOUBLE PRECISION S, G(M, 2 * N), H(0:M, -1:N), T
              DO 20 J = 1, 2 * N
                 DO 10 I = 1, M
                    G(I, J) = I * 10 + J
           10    CONTINUE
           20 CONTINUE
              DO 40 J = -1, N
                 DO 30 I = 0, M
                    H(I, J) = I - J
           30    CONTINUE
           40 CONTINUE
              CALL COLSUM(G, M, 2 * N, T)
              S = T + H(0, -1) + H(M, N) + G(M, 2 * N)
              END
              SUBROUTINE COLSUM(A, LDA, N, T)
              INTEGER LDA, N, I, J
              DOUBLE PRECISION A(LDA, *), T
              T = 0.0D0
              DO 20 J = 1, N
                 DO 10 I = 1, LDA
                    T = T + A(I, J)
           10    CONTINUE
           20 CONTINUE
              END
              SUBROUTINE BIG(N, S)
              INTEGER N, I
              DOUBLE PRECISION S, W(N)
              DO 10 I = 1, N
                 W(I) = I
           10 CONTINUE
              S = W(1) + W(N / 2) + W(N)
              END
              SUBROUTINE TXT(N)
              INTEGER N, I, IDX(MAX(N, 3))
              CHARACTER*4 NAMES(N)
              DO 10 I = 1, N
                 NAMES(I) = 'AB'
                 NAMES(I)(3:3) = CHAR(48 + I)
                 IDX(I) = N + 1 - I
           10 CONTINUE
              PRINT '(6(A4,1X))', (NAMES(IDX(I)), I = 1, N)
              END
              SUBROUTINE NONE(N, S)
              INTEGER N, I
              DOUBLE PRECISION S, W(N)
              S = 7.0D0
              DO 10 I = 1, N
                 W(I) = I
                 S = S + W(I)
           10 CONTINUE
              END
              RECURSIVE SUBROUTINE RECA(N, S)
              INTEGER N, I
              DOUBLE PRECISION S, W(N * 1000)
              DO 10 I = 1, N * 1000
                 W(I) = N
           10 CONTINUE
              IF (N .GT. 1) CALL RECA(N - 1, S)
              S = S + W(1) + W(N * 1000)
              END
              SUBROUTINE MIX(N, S)
              INTEGER N, I
              DOUBLE PRECISION S, FIX(2000), DYN(N * N), SMALL(3)
              DO 10 I = 1, 2000
                 FIX(I) = I
           10 CONTINUE
              DO 20 I = 1, N * N
                 DYN(I) = -I
           20 CONTINUE
              SMALL(1) = 1.0D0
              SMALL(3) = 3.0D0
              CALL ONE(N, S)
              S = S + FIX(2000) + DYN(N * N) + SMALL(1) + SMALL(3)
              END
        """;

    private static readonly string[] Expected =
    [
        " ONE   22.500000000000000     ",
        " TWO   626.00000000000000     ",
        " BIG   150001.00000000000     ",
        "AB6  AB5  AB4  AB3  AB2  AB1 ",
        " NONE   7.0000000000000000     ",
        " RECA   20.000000000000000     ",
        " MIX   1997.0000000000000     ",
        " LOOP   6752250.0000000000     ",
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
                foreach (var placement in new[] { BufferPlacement.Balanced, BufferPlacement.Stack, BufferPlacement.Arena })
                {
                    using var output = new System.IO.StringWriter();
                    using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = placement, AutomaticBufferPlacement = placement }, FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                    context.IO.Output = output;
                    context.IO.NewLine = "~";
                    var library = context.GetOrCreate<Example.Toolkit.Core>();
                    library.AUTO();
                    results.Add($"{placement}|{output}|{context.DynamicLayoutArena.IsEmpty}|{context.DynamicLayoutArena.HeldBytes}");
                }

                return [.. results];
            }
        }
        """;

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "automatic-" + Guid.NewGuid().ToString("N"));

    public TranslatorAutomaticArrayTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenLocalArraysAreSizedByArguments_ShouldTakeEachAsAFrameAndPrintWhatTheReferenceCompilersProgramPrints()
    {
        // Arrange
        var result = Translate(Source);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(Driver));

        // Act
        var runs = program.Run<string[]>("Run").Select(run => run.Split('|')).ToArray();

        // Assert: the same wherever the context keeps the buffers whose
        // size is known, and nothing left taken; an array of 800 KB is
        // not kept once its call has returned.
        foreach (var run in runs)
        {
            run[1].Split('~', StringSplitOptions.RemoveEmptyEntries).ShouldBe(Expected, run[0]);
            run[2].ShouldBe("True", run[0]);
            long.Parse(run[3], System.Globalization.CultureInfo.InvariantCulture).ShouldBeLessThanOrEqualTo(Dracocephalum.Fortrania.Runtime.DynamicLayoutArena.LargestBlockBytes, run[0]);
        }
    }

    [Fact]
    public void Run_WhenARoutineHasBuffersOfAKnownSizeAndOneSizedByAnArgument_ShouldKeepThePlaceOfTheFirstAndTakeAFrameForTheSecond()
    {
        // Act
        Translate(Source).Succeeded.ShouldBeTrue();
        var mix = File.ReadAllText(Path.Combine(_root, "out/Example.Toolkit/Generated/Core/MIX.g.cs"));
        var one = File.ReadAllText(Path.Combine(_root, "out/Example.Toolkit/Generated/Core/ONE.g.cs"));

        // Assert: its core lets go of the frames its body takes.
        mix.ShouldContain("byte* _large = _region.Start + 24;");
        mix.ShouldContain("long dyn_bytes = Math.Max(0L, (*n * *n)) * 8;");
        mix.ShouldContain("if (_context.DynamicLayoutArena.TryTakeFromStack(dyn_bytes, ref _stackLeft))");
        mix.ShouldContain("dyn = (double*)_context.DynamicLayoutArena.Take(dyn_bytes);");

        // The stack it may still take is the whole page: its buffer of a
        // known size that keeps the stack is too small to count.
        mix.ShouldContain("long _stackLeft = 4096;");
        mix.ShouldContain("internal void _MIX_core(int* n, double* s)");
        mix.ShouldContain("_MIX_body(n, s);");
        mix.ShouldContain("_context.StaticLayoutArena.Push();");
        one.ShouldContain("long _stackLeft = 4096;");
        one.ShouldContain("byte* w_onStack = stackalloc byte[(int)w_bytes];");
        one.ShouldContain("_context.DynamicLayoutArena.Clear();");

        // It has no place and no other buffer, and asks only whether the
        // context keeps such arrays on the stack, to go straight on then.
        one.ShouldContain("if (_context.DynamicLayoutArena.IsStackOnly)");
        one.ShouldNotContain("_region");
    }

    [Theory]
    [InlineData("DOUBLE PRECISION A{0:0000} ( 375 )", "A{0:0000} ( 375 )")]
    [InlineData("DOUBLE PRECISION A{0:0000} ( N )", "A{0:0000} ( N )")]
    public void Run_WhenARoutineHasHundredsOfArraysThatEachFitTheStack_ShouldTakeNoMoreOfTheStackThanOneCallMay(string declaration, string element)
    {
        // Arrange: six hundred arrays of 3 KB, of a size that is known or
        // that an argument gives, which are 1.8 MB together and more than
        // a thread's stack has. The reference compiler's build of the
        // first runs its stack out.
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var lines = new List<string> { "      SUBROUTINE LOTS ( N, S )", "      INTEGER N", "      DOUBLE PRECISION S" };
        lines.AddRange(Enumerable.Range(1, 600).Select(array => "      " + string.Format(invariant, declaration, array)));
        lines.Add("      S = 0.0D0");
        foreach (var array in Enumerable.Range(1, 600))
        {
            var name = string.Format(invariant, element, array);
            lines.Add(string.Create(invariant, $"      {name} = {array}"));
            lines.Add($"      S = S + {name}");
        }

        lines.Add("      END");
        const string LotsDriver =
            """
            using Dracocephalum.Fortrania.Runtime;

            namespace Translated;

            public static unsafe class Driver
            {
                public static double[] Run()
                {
                    var results = new System.Collections.Generic.List<double>();
                    foreach (var placement in new[] { BufferPlacement.Balanced, BufferPlacement.Arena })
                    {
                        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = placement, AutomaticBufferPlacement = placement }, FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                        var number = 375;
                        double sum = 0;
                        context.GetOrCreate<Example.Toolkit.Core>().LOTS(&number, &sum);
                        results.Add(sum);
                        results.Add(context.DynamicLayoutArena.IsEmpty ? 1 : 0);
                    }

                    return [.. results];
                }
            }
            """;

        // Act
        var result = Translate(string.Join((char)10, lines) + (char)10);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(LotsDriver));

        // Assert: the sum of 1 to 600, in a context that keeps what is
        // small on the stack and in one that keeps nothing there.
        program.Run<double[]>("Run").ShouldBe([180300.0, 1.0, 180300.0, 1.0]);
        result.StackUse.Single(use => use.Procedure == "LOTS").OwnBytes.ShouldBeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void Run_WhenBuffersOfAKnownSizeAreMoreThanACallMayTakeOfTheStack_ShouldKeepTheSmallestThereAndNotCountTheSmallestOfAll()
    {
        // Arrange: the largest is declared first, and is the one to go. One
        // of 16 bytes is not counted, so what is left for the array sized
        // by the argument is the page less the 2,000.
        const string Sized =
            """
                  SUBROUTINE SIZED ( N, S )
                  INTEGER N
                  CHARACTER*(*) S
                  CHARACTER*3000 BIG
                  CHARACTER*2000 MID
                  CHARACTER*16 TINY
                  DOUBLE PRECISION W ( N )
                  BIG = S
                  MID = BIG
                  TINY = MID
                  W ( N ) = 1.0D0
                  S = TINY
                  END

            """;

        // Act
        Translate(Sized).Succeeded.ShouldBeTrue();
        var sized = File.ReadAllText(Path.Combine(_root, "out/Example.Toolkit/Generated/Core/SIZED.g.cs"));

        // Assert
        sized.ShouldContain("byte* _onStack = stackalloc byte[2016];");
        sized.ShouldContain("byte* _largeOnStack = stackalloc byte[3000];");
        sized.ShouldContain("long _stackLeft = 2096;");
        sized.ShouldContain("if (_context.DynamicLayoutArena.TryTakeFromStack(w_bytes, ref _stackLeft))");
    }

    [Fact]
    public void Run_WhenARoutineHasThousandsOfBuffersTooSmallToCount_ShouldKeepNoMoreOfThemOnTheStackThanTheCeiling()
    {
        // Arrange: 2,000 of 40 bytes are 80,000, none of them counted. The
        // ceiling is a page and a half, 6,144 bytes, which 153 of them
        // fit, and the 24 bytes under it are what is left for the array
        // sized by the argument.
        var lines = new List<string>
        {
            "      SUBROUTINE TINIES ( N, S )",
            "      INTEGER N",
            "      CHARACTER*(*) S",
            "      DOUBLE PRECISION W ( N )",
        };
        lines.AddRange(Enumerable.Range(1, 2000).Select(index => $"      CHARACTER*40 T{index:0000}"));
        lines.AddRange(Enumerable.Range(1, 2000).Select(index => $"      T{index:0000} = S"));
        lines.Add("      W ( N ) = 1.0D0");
        lines.Add("      S = T2000");
        lines.Add("      END");

        // Act
        var result = Translate(string.Join((char)10, lines) + (char)10);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var tinies = File.ReadAllText(Path.Combine(_root, "out/Example.Toolkit/Generated/Core/TINIES.g.cs"));

        // Assert
        tinies.ShouldContain("byte* _onStack = stackalloc byte[6120];");
        tinies.ShouldContain("long _stackLeft = 24;");
        result.StackUse.Single(use => use.Procedure == "TINIES").OwnBytes.ShouldBeLessThanOrEqualTo(6144);
    }

    [Fact]
    public void Run_WhenARoutineThatCallsItselfHasBuffersThatFitTheStack_ShouldKeepThemInAFrameWhereTheContextKeepsNothingOnTheStack()
    {
        // Arrange
        const string Down =
            """
                  RECURSIVE SUBROUTINE DOWN ( N, S )
                  INTEGER N
                  DOUBLE PRECISION S
                  DOUBLE PRECISION W ( 10 )
                  W ( 3 ) = N
                  IF ( N .GT. 0 ) CALL DOWN ( N - 1, S )
                  S = S + W ( 3 )
                  END

            """;
        const string DownDriver =
            """
            using Dracocephalum.Fortrania.Runtime;

            namespace Translated;

            public static unsafe class Driver
            {
                public static double[] Run()
                {
                    var results = new System.Collections.Generic.List<double>();
                    foreach (var placement in new[] { BufferPlacement.Balanced, BufferPlacement.Arena, BufferPlacement.Stack })
                    {
                        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = placement }, FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                        var number = 100;
                        double sum = 0;
                        context.GetOrCreate<Example.Toolkit.Core>().DOWN(&number, &sum);
                        results.Add(sum);
                        results.Add(context.DynamicLayoutArena.IsEmpty ? 1 : 0);
                        results.Add(context.DynamicLayoutArena.HeldBytes > 0 ? 1 : 0);
                    }

                    return [.. results];
                }
            }
            """;

        // Act
        var result = Translate(Down);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var down = File.ReadAllText(Path.Combine(_root, "out/Example.Toolkit/Generated/Core/DOWN.g.cs"));
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(DownDriver));

        // Assert: frames are taken, which the blocks the arena holds
        // afterwards show, only where the context chose the arenas.
        down.ShouldContain("if (_region.SmallSource == BufferSource.Stack)");
        down.ShouldContain("_locals = _context.DynamicLayoutArena.Take(80);");
        program.Run<double[]>("Run").ShouldBe([5050.0, 1.0, 0.0, 5050.0, 1.0, 1.0, 5050.0, 1.0, 0.0]);
    }

    [Fact]
    public void Run_WhenAContextChoosesApartForBuffersSizedAsACallBegins_ShouldKeepThoseWhereItSaysWhateverItChoseForTheRest()
    {
        // Arrange: an array of 16 KB, more than a call may take of the
        // stack where what is small is kept there.
        const string Apart =
            """
                  SUBROUTINE APART ( N, S )
                  INTEGER N
                  DOUBLE PRECISION S
                  DOUBLE PRECISION W ( N )
                  CHARACTER*6000 TEXT
                  TEXT = 'A'
                  W ( 1 ) = ICHAR ( TEXT ( 1:1 ) )
                  W ( N ) = N
                  S = W ( 1 ) + W ( N )
                  END

            """;
        const string ApartDriver =
            """
            using Dracocephalum.Fortrania.Runtime;

            namespace Translated;

            public static unsafe class Driver
            {
                public static double[] Run() =>
                [
                    .. Run(BufferPlacement.Stack, BufferPlacement.Arena),
                    .. Run(BufferPlacement.Arena, BufferPlacement.Stack),
                    .. Run(BufferPlacement.Balanced, BufferPlacement.Balanced),
                    .. Run(BufferPlacement.Balanced, BufferPlacement.Stack),
                    .. Run(BufferPlacement.Stack, BufferPlacement.Stack),
                ];

                private static double[] Run(BufferPlacement local, BufferPlacement automatic)
                {
                    using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = local, AutomaticBufferPlacement = automatic }, FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                    var number = 2000;
                    double sum = 0;
                    context.GetOrCreate<Example.Toolkit.Core>().APART(&number, &sum);
                    return [sum, context.DynamicLayoutArena.IsEmpty ? 1 : 0, context.DynamicLayoutArena.HeldBytes > 0 ? 1 : 0];
                }
            }
            """;

        // Act
        var result = Translate(Apart);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(ApartDriver));

        // Assert: a frame was taken, which a block the arena holds
        // afterwards shows, where the context chose the arenas for such
        // buffers or what is small for the stack, and none where it
        // chose the stack for them.
        program.Run<double[]>("Run").ShouldBe(
        [
            2065.0, 1.0, 1.0,
            2065.0, 1.0, 0.0,
            2065.0, 1.0, 1.0,
            2065.0, 1.0, 0.0,
            2065.0, 1.0, 0.0,
        ]);
    }

    private TranslationResult Translate(string source)
    {
        Directory.CreateDirectory(Path.Combine(_root, "core"));
        File.WriteAllText(Path.Combine(_root, "core", "auto.f"), source);
        return Translator.Run(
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
    }
}
