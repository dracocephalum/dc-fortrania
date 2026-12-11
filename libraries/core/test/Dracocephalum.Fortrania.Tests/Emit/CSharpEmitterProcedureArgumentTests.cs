using Dracocephalum.Fortrania.Emit;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Runs the translated sample of procedures passed as arguments. Every
/// expected value is what the reference compiler's program printed for the
/// same source, but where a test passes a method of its own.
/// </summary>
public class CSharpEmitterProcedureArgumentTests
{
    private const string Driver =
        """
            public static double[] Reals()
            {
                using var library = new Standalone();
                double* reals = stackalloc double[4];
                int* integers = stackalloc int[3];
                library.DRIVER(reals, integers);
                return [reals[0], reals[1], reals[2], reals[3]];
            }

            public static int[] Integers()
            {
                using var library = new Standalone();
                double* reals = stackalloc double[4];
                int* integers = stackalloc int[3];
                library.DRIVER(reals, integers);
                return [integers[0], integers[1], integers[2]];
            }

            // What is passed with the method is given to it first: here what it divides by.
            private static double Divide(object by, double* x) => *x / (double)by;

            public static double[] FromCSharp()
            {
                using var library = new Standalone();
                double two = 2.0;
                object by = 2.0;
                return [library.APPLY(&Divide, by, &two), library.RELAY((delegate*<object, double*, double>)&Divide, by, &two)];
            }
        """;

    private static readonly Lazy<TranslatedProgram> Program = new(() => TranslatedProgram.Compile(ProcedureArgumentSample.Source, Driver));

    [Fact]
    public void Run_WhenFunctionsArePassed_ShouldCallTheOnePassedWhetherAtOnceOrHandedOnFirst() =>
        Program.Value.Run<double[]>("Reals").ShouldBe([13.0, 35.0, 25.0, 8.0]);

    [Fact]
    public void Run_WhenASubroutineALogicalFunctionAndACharacterFunctionArePassed_ShouldCallEachAsItsKindIsCalled() =>
        Program.Value.Run<int[]>("Integers").ShouldBe([8, 11, 0]);

    // The reference compiler has no part in this one: the function passed
    // is a static method of the test's own, of the shape the parameter asks,
    // and the object passed with it is one of the test's too.
    [Fact]
    public void Run_WhenAMethodOfTheCallersOwnIsPassed_ShouldCallItWithTheObjectPassedWithIt() =>
        Program.Value.Run<double[]>("FromCSharp").ShouldBe([2.5, 2.5]);

    [Fact]
    public void Emit_WhenAUnitCallsAProcedureItIsPassed_ShouldTypeThePointerAndPassWhatCameWithItFirst()
    {
        // Act
        var files = TranslatedProgram.Translate(ProcedureArgumentSample.Source);

        // Assert
        files[5].ShouldContain(
            """
                public double APPLY(delegate*<object, double*, double> f, object f_target, double* x)
                {
                    double apply = 0;
                    double _d1 = 0;
                    apply = f(f_target, x) + f(f_target, Arg(&_d1, *x + 1.0));
                    return apply;
                }
            """.ReplaceLineEndings("\n"),
            Case.Sensitive);
        files[8].ShouldContain("public int COUNTS(delegate*<object, int*, bool> p, object p_target, delegate*<object, byte*, int, int*, byte*> t, object t_target, int* n)");
    }

    [Fact]
    public void Emit_WhenAUnitOnlyPassesAProcedureOn_ShouldLeaveThePointerUntypedAndCastItWhereItGoes()
    {
        // Act
        var file = TranslatedProgram.Translate(ProcedureArgumentSample.Source)[6];

        // Assert
        file.ShouldContain(
            """
                public double RELAY(void* f, object f_target, double* x)
                {
                    double relay = 0;
                    relay = APPLY((delegate*<object, double*, double>)f, f_target, x);
                    return relay;
                }
            """.ReplaceLineEndings("\n"),
            Case.Sensitive);
    }

    [Fact]
    public void Emit_WhenTwoCallsTakeAProcedureDifferently_ShouldLeaveThePointerUntypedAndCastItAtEachCall()
    {
        // Act
        var file = TranslatedProgram.Translate(ProcedureArgumentSample.Source)[9];

        // Assert
        file.ShouldContain("public double TWOWAY(void* f, object f_target, double* x, int* n)");
        file.ShouldContain("twoway = ((delegate*<object, double*, double>)f)(f_target, x);");
        file.ShouldContain("twoway = ((delegate*<object, int*, double>)f)(f_target, n);");
    }

    [Fact]
    public void Emit_WhenAUnitPassesAProcedureOfTheProgram_ShouldWriteOneForwarderForItAndPassItsAddress()
    {
        // Act
        var file = TranslatedProgram.Translate(ProcedureArgumentSample.Source)[10];

        // Assert
        file.ShouldContain(
            """
                private static double _DRIVER_passes_SQUARE(object target, double* a1)
                {
                    Library library = Unsafe.As<Library>(target);
                    library.Context.StaticLayoutArena.Push();
                    try
                    {
                        return library.SQUARE(a1);
                    }
                    finally
                    {
                        library.Context.StaticLayoutArena.Pop();
                    }
                }

            """.ReplaceLineEndings("\n"));
        file.ShouldContain("    private static byte* _DRIVER_passes_TAG(object target, byte* result, int result_len, int* a1)\n");
        file.ShouldContain("            return library.TAG(result, result_len, a1);\n");
        file.Split("private static double _DRIVER_passes_SQUARE").Length.ShouldBe(2);
        file.ShouldContain("@out[0] = APPLY(&_DRIVER_passes_SQUARE, this, Arg(&_d1, 2.0));");
        file.ShouldContain("@out[2] = RELAY((void*)(delegate*<object, double*, double>)&_DRIVER_passes_SQUARE, this, Arg(&_d1, 3.0));");
    }

    [Fact]
    public void Emit_WhenTextLengthsComeLast_ShouldPlaceThemSoInPointersAndForwarders()
    {
        // Arrange
        const string Source =
            """
                  SUBROUTINE SHOW ( NAME, N )
                  CHARACTER*(*) NAME
                  INTEGER N
                  N = LEN ( NAME )
                  END

                  SUBROUTINE EACH ( S, N )
                  EXTERNAL S
                  INTEGER N
                  CALL S ( 'ABC', N )
                  END

                  SUBROUTINE BOTH ( N )
                  EXTERNAL SHOW
                  INTEGER N
                  CALL EACH ( SHOW, N )
                  END
            """;

        // Act
        var files = TranslatedProgram.Translate(Source, new EmitOptions("N", "C") { Convention = EmitConvention.F2c });

        // Assert
        files[1].ShouldContain("(delegate*<object, byte*, int*, int, void> s, object s_target, int* n)");
        files[2].ShouldContain("private static void _BOTH_passes_SHOW(object target, byte* a1, int* a2, int a1_len)");
        files[2].ShouldContain("library.Context.StaticLayoutArena.Push();");
        files[2].ShouldContain("library.show_(a1, a2, a1_len);");
        files[2].ShouldContain("library.Context.StaticLayoutArena.Pop();");
    }
}
