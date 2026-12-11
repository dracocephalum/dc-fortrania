using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What the copy of the arena a forwarder opens around a call through a
/// procedure argument costs in a context that keeps local buffers on
/// the stack: where no project has part in the arena, which was every
/// such context before buffers too large for the stack lay there, against
/// where one project has, and three. <c>DESIGN.md</c>, <em>Where a method
/// keeps its local buffers is the context's to say</em>, has what was
/// found.
/// </summary>
/// <remarks>
/// The forwarder is written as the translator writes it, and the procedure
/// it calls is never compiled into it, a procedure passed being reached by
/// its address.
/// </remarks>
[SkipLocalsInit]
public unsafe class ArenaCopyBenchmarks : IDisposable
{
    // A benchmark is an instance method, which is what the library that
    // runs it looks for, whether or not it reads anything of its instance.
#pragma warning disable CA1822
    private FortranIO? _io;
    private FortranContext _none = null!;
    private FortranContext _one = null!;
    private FortranContext _three = null!;

    [GlobalSetup]
    public void Make()
    {
        _io = new FortranIO(new FortranIOOptions(), FortranHeap.Native, []);
        _none = new FortranContext(new FortranContextOptions(), FortranHeap.Native, _io);
        _none.StaticLayoutArena.Register("Library", 73128, 73128, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        _one = new FortranContext(new FortranContextOptions(), FortranHeap.Native, _io);
        _one.StaticLayoutArena.Register("Library", 380184, 380184, [], LocalBufferPlacement.Balanced, hasLargeBuffers: true);

        // As a program made of three projects has them, each calling into
        // the next.
        _three = new FortranContext(new FortranContextOptions(), FortranHeap.Native, _io);
        _three.StaticLayoutArena.Register("Library", 380184, 380184, [], LocalBufferPlacement.Balanced, hasLargeBuffers: true);
        _three.StaticLayoutArena.Register("Utilities", 1547344, 1927528, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: true);
        _three.StaticLayoutArena.Register("Program", 8192, 1935720, ["Utilities"], LocalBufferPlacement.Balanced, hasLargeBuffers: true);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        if (_io is not null)
        {
            _none.Dispose();
            _one.Dispose();
            _three.Dispose();
            _io.Dispose();
            _io = null;
        }

        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public double NoProjectInTheArena() => Run(_none);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public double OneProjectInTheArena() => Run(_one);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public double ThreeProjectsInTheArena() => Run(_three);

    private static double Run(FortranContext context)
    {
        var sum = 0.0;
        var x = 1.5;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += Forward(context, &x);
        }

        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Forward(FortranContext context, double* a1)
    {
        context.StaticLayoutArena.Push();
        try
        {
            return Half(a1);
        }
        finally
        {
            context.StaticLayoutArena.Pop();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Half(double* x) => *x / 2;
}
