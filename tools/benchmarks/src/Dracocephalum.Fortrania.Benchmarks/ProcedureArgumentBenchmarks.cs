using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a call through a procedure passed as an argument costs, as
/// translated code is written: the forwarder given the context, which asks
/// it for the procedure's library, against the forwarder given the library
/// itself, as the object passed with the procedure's address. Measured with
/// the copy of the arena a forwarder opens around the call, as it is
/// written, and without it, where the two ways differ by nothing else.
/// <c>DESIGN.md</c>, <em>A procedure is passed as its address and what it
/// belongs to</em>, has what was found.
/// </summary>
/// <remarks>
/// The methods are written as the translator writes them: the forwarders
/// static, the procedure and what calls through the pointer never compiled
/// into their callers, since a procedure passed is reached by its address.
/// </remarks>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[SkipLocalsInit]
public unsafe class ProcedureArgumentBenchmarks : IDisposable
{
    // A benchmark is an instance method, which is what the library that
    // runs it looks for, whether or not it reads anything of its instance.
#pragma warning disable CA1822
    private const string WithArenaCategory = "with a copy of the arena";
    private const string AloneCategory = "the call alone";

    private FortranIO? _io;
    private FortranContext _context = null!;
    private Library _library = null!;

    [GlobalSetup]
    public void Make()
    {
        _io = new FortranIO(new FortranIOOptions(), FortranHeap.Native, []);
        _context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, _io);
        _library = _context.GetOrCreate<Library>();
    }

    [GlobalCleanup]
    public void Dispose()
    {
        if (_io is not null)
        {
            _context.Dispose();
            _io.Dispose();
            _io = null;
        }

        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    [BenchmarkCategory(WithArenaCategory)]
    public double AskTheContext()
    {
        var sum = 0.0;
        var x = 1.5;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += CallWithContext(&ForwardByContext, _context, &x);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    [BenchmarkCategory(WithArenaCategory)]
    public double GivenTheLibrary()
    {
        var sum = 0.0;
        var x = 1.5;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += CallWithTarget(&ForwardByTarget, _library, &x);
        }

        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    [BenchmarkCategory(AloneCategory)]
    public double AskTheContextAlone()
    {
        var sum = 0.0;
        var x = 1.5;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += CallWithContext(&ForwardByContextAlone, _context, &x);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    [BenchmarkCategory(AloneCategory)]
    public double GivenTheLibraryAlone()
    {
        var sum = 0.0;
        var x = 1.5;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += CallWithTarget(&ForwardByTargetAlone, _library, &x);
        }

        return sum;
    }

    // What a procedure that takes another does with it: calls it by its
    // address, with what the way of passing has it give first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double CallWithContext(delegate*<FortranContext, double*, double> f, FortranContext context, double* x) => f(context, x);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double CallWithTarget(delegate*<object, double*, double> f, object f_target, double* x) => f(f_target, x);

    private static double ForwardByContext(FortranContext context, double* a1)
    {
        context.StaticLayoutArena.Push();
        try
        {
            return context.GetOrCreate<Library>().Half(a1);
        }
        finally
        {
            context.StaticLayoutArena.Pop();
        }
    }

    private static double ForwardByTarget(object target, double* a1)
    {
        Library library = Unsafe.As<Library>(target);
        library.Context.StaticLayoutArena.Push();
        try
        {
            return library.Half(a1);
        }
        finally
        {
            library.Context.StaticLayoutArena.Pop();
        }
    }

    private static double ForwardByContextAlone(FortranContext context, double* a1) => context.GetOrCreate<Library>().Half(a1);

    private static double ForwardByTargetAlone(object target, double* a1) => Unsafe.As<Library>(target).Half(a1);

    // A library as the translator writes its class, with one procedure.
    private sealed class Library(FortranContext context) : IFortranLibrary<Library>
    {
        public FortranContext Context { get; } = context;

        public static Library Create(FortranContext context) => new(context);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public double Half(double* x) => *x / 2;
    }
}
