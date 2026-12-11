using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Runs two translated libraries as one program, one made on the other.
/// Every expected value of a whole run is what the reference compiler's
/// program printed for the two linked together.
/// </summary>
public class CSharpEmitterLibrariesTests
{
    private const string Driver =
        """
            private static int[] Run(bool isMadeByHand)
            {
                var name = System.Text.Encoding.UTF8.GetBytes(
                    System.IO.Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin"));
                var results = new int[5];
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var app = isMadeByHand ? new App(new Core(context)) : context.GetOrCreate<App>();

                fixed (byte* file = name)
                fixed (int* first = results)
                {
                    app.ARUN(file, name.Length, first);
                }

                return results;
            }

            public static int[] MadeByHand() => Run(isMadeByHand: true);

            public static int[] NoneMade() => Run(isMadeByHand: false);

            public static bool[] Asked()
            {
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var none = !context.TryGet<Core>(out _);
                var app = context.GetOrCreate<App>();
                return
                [
                    none,
                    ReferenceEquals(context.GetOrCreate<App>(), app),
                    ReferenceEquals(context.GetOrCreate<Core>(), app.Core),
                    ReferenceEquals(app.Context, context),
                    ReferenceEquals(app.Core.Context, context),
                ];
            }

            // A second library of a class in one context, with a library made
            // on it: the two keep what they save apart.
            public static int[] SecondOfAClass()
            {
                var name = System.Text.Encoding.UTF8.GetBytes(
                    System.IO.Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin"));
                var results = new int[5];
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var first = context.GetOrCreate<Core>();
                var second = new App(new Core(context));
                int three = 3, kept = 0;
                first.CPUT(&three);

                fixed (byte* file = name)
                fixed (int* into = results)
                {
                    second.ARUN(file, name.Length, into);
                }

                first.CGET(&kept);
                return [results[0], kept, ReferenceEquals(second.Core, first) ? 1 : 0];
            }

            public static int[] TwoPrograms()
            {
                using var one = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                using var other = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var first = new Core(one);
                var second = new Core(other);
                int five = 5, seven = 7, a = 0, b = 0;
                first.CPUT(&five);
                second.CPUT(&seven);
                first.CGET(&a);
                second.CGET(&b);
                return [a, b];
            }
        """;

    private const string TwoContextsDriver =
        """
            public static string OfTwoContexts()
            {
                using var one = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions(), FortranHeap.Native, []));
                using var other = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions(), FortranHeap.Native, []));
                try
                {
                    _ = new Both(new Left(one), new Right(other));
                    return "made";
                }
                catch (ArgumentException exception)
                {
                    return exception.Message;
                }
            }

            public static int OfOneContext()
            {
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions(), FortranHeap.Native, []));
                var both = new Both(new Left(context), new Right(context));
                int n = 0;
                both.BSUM(&n);
                return n;
            }
        """;

    private const string Left = "      SUBROUTINE LONE ( N )\n      INTEGER N\n      N = 1\n      END\n";

    private const string Right = "      SUBROUTINE RTWO ( N )\n      INTEGER N\n      N = 2\n      END\n";

    private const string Both =
        "      SUBROUTINE BSUM ( N )\n      INTEGER N, A, B\n      CALL LONE ( A )\n      CALL RTWO ( B )\n      N = A + B\n      END\n";

    private static readonly Lazy<TranslatedProgram> Program = new(() =>
        TranslatedProgram.CompileLibraries(Driver, ("Core", LibrariesSample.Core), ("App", LibrariesSample.App)));

    private static readonly Lazy<TranslatedProgram> Three = new(() =>
        TranslatedProgram.CompileLibraries(TwoContextsDriver, ("Left", Left), ("Right", Right), ("Both", Both)));

    [Fact]
    public void Run_WhenOneLibraryCallsAnother_ShouldShareItsStateItsUnitsAndPassProceduresOfEither() =>
        Program.Value.Run<int[]>("MadeByHand").ShouldBe([12, 1234, 13, 9, 7]);

    [Fact]
    public void Run_WhenNoLibraryWasMadeByHand_ShouldHaveTheContextMakeEachWithThoseItCallsInto() =>
        Program.Value.Run<int[]>("NoneMade").ShouldBe([12, 1234, 13, 9, 7]);

    [Fact]
    public void Run_WhenALibraryIsAskedOfItsContext_ShouldMakeItOnTheContextsOwnAndEachShouldKnowItsContext() =>
        Program.Value.Run<bool[]>("Asked").ShouldBe([true, true, true, true, true]);

    // The second library adds 5 and 7 to what it saves and the first 3 to
    // its own, and neither is the other.
    [Fact]
    public void Run_WhenASecondLibraryOfAClassIsMadeInAContext_ShouldKeepWhatEachSavesApart() =>
        Program.Value.Run<int[]>("SecondOfAClass").ShouldBe([12, 3, 0]);

    [Fact]
    public void Run_WhenThereAreTwoPrograms_ShouldKeepTheLibrariesOfEachApart() =>
        Program.Value.Run<int[]>("TwoPrograms").ShouldBe([5, 7]);

    [Fact]
    public void Run_WhenALibraryIsGivenLibrariesOfTwoContexts_ShouldRefuseAndNameBoth() =>
        Three.Value.Run<string>("OfTwoContexts").ShouldStartWith("The library Right is of another context than Left, and the libraries of a program are of one.");

    [Fact]
    public void Run_WhenALibraryIsGivenTwoLibrariesOfOneContext_ShouldCallIntoEach() =>
        Three.Value.Run<int>("OfOneContext").ShouldBe(3);

    [Fact]
    public void Emit_WhenAProcedureBelongsToAnotherLibrary_ShouldCallItOnTheLibraryItWasGiven()
    {
        // Act
        var files = TranslatedProgram.TranslateLibraries(("Core", LibrariesSample.Core), ("App", LibrariesSample.App));
        var caller = files.Single(file => file.Contains("public void ARUN("));
        var appClass = files.Single(file => file.Contains("public App("));

        // Assert
        caller.ShouldContain("_Core.CPUT(Arg(&_i1, 5));");
        caller.ShouldContain("_Core.COPEN(name, name_len, Arg(&_i1, 31));");
        appClass.ShouldContain("private readonly global::Translated.Core _Core;");
        appClass.ShouldContain("public App(global::Translated.Core libraryCore)");
        appClass.ShouldContain("public unsafe partial class App : FortranLibrary, IFortranLibrary<App>");
        appClass.ShouldContain("    : base(libraryCore)");
        appClass.ShouldNotContain("public FortranContext Context");
        appClass.ShouldContain("_Core = libraryCore;");
        appClass.ShouldContain("public global::Translated.Core Core => _Core;");
        appClass.ShouldContain("static App IFortranLibrary<App>.Create(FortranContext context) => new(context.GetOrCreate<global::Translated.Core>());");
        appClass.ShouldNotContain("context.Add(");
    }

    [Fact]
    public void Emit_WhenAProcedureIsPassed_ShouldPassTheLibraryThatHasItAndForwardToThatOne()
    {
        // Act
        var caller = TranslatedProgram.TranslateLibraries(("Core", LibrariesSample.Core), ("App", LibrariesSample.App))
            .Single(file => file.Contains("public void ARUN("));

        // Assert: its own procedure goes with itself, the other library's with that library.
        caller.ShouldContain("@out[2] = _Core.CAPPLY(&_ARUN_passes_ATRIPL, this, Arg(&_i1, 4));");
        caller.ShouldContain("@out[3] = _Core.CAPPLY(&_ARUN_passes_CTWICE, _Core, Arg(&_i1, 4));");
        caller.ShouldContain("private static int _ARUN_passes_ATRIPL(object target, int* a1)");
        caller.ShouldContain("App library = Unsafe.As<App>(target);");
        caller.ShouldContain("return library.ATRIPL(a1);");
        caller.ShouldContain("private static int _ARUN_passes_CTWICE(object target, int* a1)");
        caller.ShouldContain("global::Translated.Core library = Unsafe.As<global::Translated.Core>(target);");
        caller.ShouldContain("return library.CTWICE(a1);");
        caller.ShouldContain("library.Context.StaticLayoutArena.Push();");
        caller.ShouldContain("library.Context.StaticLayoutArena.Pop();");
    }

    [Fact]
    public void Emit_WhenALibraryCallsIntoTwoThatNeitherReaches_ShouldTakeBothAndHoldThemToOneContext()
    {
        // Act
        var both = TranslatedProgram.TranslateLibraries(("Left", Left), ("Right", Right), ("Both", Both))
            .Single(file => file.Contains("public Both("));

        // Assert
        both.ShouldContain("public Both(global::Translated.Left libraryLeft, global::Translated.Right libraryRight)");
        both.ShouldContain("    : base(libraryLeft, libraryRight)");
        both.ShouldContain("=> new(context.GetOrCreate<global::Translated.Left>(), context.GetOrCreate<global::Translated.Right>());");
    }

    [Fact]
    public void Emit_WhenALibraryRefersToNoOther_ShouldBeMadeOverItsContextAlone()
    {
        // Act
        var core = TranslatedProgram.TranslateLibraries(("Core", "      SUBROUTINE ALONE ( N )\n      INTEGER N\n      N = 1\n      END\n"))
            .Single(file => file.Contains("public Core("));

        // Assert
        core.ShouldContain("public Core(FortranContext context)");
        core.ShouldContain("    : base(context)");
        core.ShouldContain("static Core IFortranLibrary<Core>.Create(FortranContext context) => new(context);");
        core.ShouldNotContain("ReferenceEquals");
    }
}
