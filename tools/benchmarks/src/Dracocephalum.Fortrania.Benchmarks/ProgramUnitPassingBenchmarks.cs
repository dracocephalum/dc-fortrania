using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// Four ways a statement can say which program unit it is in, by what
/// each costs the call that takes it: an object the class holds in a
/// static field; the type of a class that stands for the unit; that type
/// as the call's type argument; and the same through a method small
/// enough to be written into its caller, which knows the type. The call
/// stands for one of the runtime's, which notes what it is given and does
/// a statement's first work; eight units call it in turn, as a program's
/// units do.
/// </summary>
[SkipLocalsInit]
public class ProgramUnitPassingBenchmarks
{
    private static readonly object Unit1 = new();
    private static readonly object Unit2 = new();
    private static readonly object Unit3 = new();
    private static readonly object Unit4 = new();
    private static readonly object Unit5 = new();
    private static readonly object Unit6 = new();
    private static readonly object Unit7 = new();
    private static readonly object Unit8 = new();

    private readonly Statements _statements = new();

    private interface IMarker;

    /// <summary>Gets what the statements counted, which every way gives the same.</summary>
    public int Count => _statements.Count;

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int PassAnObject()
    {
        var statements = _statements;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats / 8; repeat++)
        {
            statements.Begin(Unit1, 11, repeat);
            statements.Begin(Unit2, 11, repeat);
            statements.Begin(Unit3, 11, repeat);
            statements.Begin(Unit4, 11, repeat);
            statements.Begin(Unit5, 11, repeat);
            statements.Begin(Unit6, 11, repeat);
            statements.Begin(Unit7, 11, repeat);
            statements.Begin(Unit8, 11, repeat);
        }

        return statements.Count;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int PassAType()
    {
        var statements = _statements;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats / 8; repeat++)
        {
            statements.BeginFor(typeof(Marker1), 11, repeat);
            statements.BeginFor(typeof(Marker2), 11, repeat);
            statements.BeginFor(typeof(Marker3), 11, repeat);
            statements.BeginFor(typeof(Marker4), 11, repeat);
            statements.BeginFor(typeof(Marker5), 11, repeat);
            statements.BeginFor(typeof(Marker6), 11, repeat);
            statements.BeginFor(typeof(Marker7), 11, repeat);
            statements.BeginFor(typeof(Marker8), 11, repeat);
        }

        return statements.Count;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int PassATypeArgument()
    {
        var statements = _statements;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats / 8; repeat++)
        {
            statements.Begin<Marker1>(11, repeat);
            statements.Begin<Marker2>(11, repeat);
            statements.Begin<Marker3>(11, repeat);
            statements.Begin<Marker4>(11, repeat);
            statements.Begin<Marker5>(11, repeat);
            statements.Begin<Marker6>(11, repeat);
            statements.Begin<Marker7>(11, repeat);
            statements.Begin<Marker8>(11, repeat);
        }

        return statements.Count;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int PassATypeArgumentWrittenInLine()
    {
        var statements = _statements;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats / 8; repeat++)
        {
            statements.BeginInLine<Marker1>(11, repeat);
            statements.BeginInLine<Marker2>(11, repeat);
            statements.BeginInLine<Marker3>(11, repeat);
            statements.BeginInLine<Marker4>(11, repeat);
            statements.BeginInLine<Marker5>(11, repeat);
            statements.BeginInLine<Marker6>(11, repeat);
            statements.BeginInLine<Marker7>(11, repeat);
            statements.BeginInLine<Marker8>(11, repeat);
        }

        return statements.Count;
    }

    // Stands for the runtime's object of a context's input and output: it
    // is sealed, its calls are not written in line, and each notes who
    // called and what the statement named.
    private sealed class Statements
    {
        private object? _programUnit;
        private int _unit;
        private int _record;

        public int Count { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Begin(object programUnit, int unit, int record)
        {
            _programUnit = programUnit;
            Note(unit, record);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void BeginFor(Type programUnitType, int unit, int record)
        {
            _programUnit = programUnitType;
            Note(unit, record);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Begin<TProgramUnit>(int unit, int record)
            where TProgramUnit : IMarker
        {
            _programUnit = typeof(TProgramUnit);
            Note(unit, record);
        }

        // Written into its caller, which knows the type, so that the type
        // is a constant there and nothing is looked up.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void BeginInLine<TProgramUnit>(int unit, int record)
            where TProgramUnit : IMarker => BeginFor(typeof(TProgramUnit), unit, record);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Note(int unit, int record)
        {
            _unit = unit;
            _record = record;
            Count += (_unit ^ _record) & 1;
        }
    }

    private sealed class Marker1 : IMarker;

    private sealed class Marker2 : IMarker;

    private sealed class Marker3 : IMarker;

    private sealed class Marker4 : IMarker;

    private sealed class Marker5 : IMarker;

    private sealed class Marker6 : IMarker;

    private sealed class Marker7 : IMarker;

    private sealed class Marker8 : IMarker;
}
