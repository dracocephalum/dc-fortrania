using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What it costs a <c>READ</c> of a record that the statement says which
/// program unit it is in, and that the runtime notes it with the
/// statement's unit and record. The runtime does both for every such
/// statement, so there is no read without them to measure against; what
/// is measured is the same work done once more: the program unit as a
/// store and then as a call that stores, and the unit and the record as
/// two stores. A read that is no slower for doing it twice is no slower
/// for doing it once.
/// </summary>
/// <remarks>
/// The record is one of a binary kernel's, 1024 bytes read whole from a
/// file in memory, which is the shortest path a read has: nothing is
/// copied twice and no system call is made, so what is added shows as
/// large as it can.
/// </remarks>
[SkipLocalsInit]
public unsafe class ProgramUnitBenchmarks : IDisposable
{
    private const int Unit = 11;
    private const int RecordLength = 1024;
    private const int Records = 8;

    private static readonly FortranProgramUnit Reader = ProgramUnits.READER.Value;

    private readonly Note _note = new();
    private FortranIOContext? _io;
    private byte* _record;

    /// <summary>Gets the program unit the last read of a candidate noted once more.</summary>
    public FortranProgramUnit? Noted => _note.ProgramUnit;

    /// <summary>Gets the record the last read of a candidate noted once more.</summary>
    public int NotedRecord => _note.Record;

    [GlobalSetup]
    public void Open()
    {
        _record = (byte*)NativeMemory.AlignedAlloc(RecordLength, 64);
        _io = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [new MemoryFileProvider(FortranHeap.Native)]));
        _io.Require(_io.Open(Reader, Unit, file: "kernel"u8, access: "DIRECT"u8, recl: RecordLength));
        for (var record = 1; record <= Records; record++)
        {
            new Span<byte>(_record, RecordLength).Fill((byte)record);
            _io.WriteUnformatted(Reader, Unit, record);
            _io.Put(_record, RecordLength, 8);
            _io.Require(_io.EndWrite());
        }
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _io?.Dispose();
        _io = null;
        NativeMemory.AlignedFree(_record);
        _record = null;
        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecord()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadUnformatted(Reader, Unit, 1 + (repeat & (Records - 1)));
            io.Get(_record, RecordLength, 8);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordAndStoreOnceMore()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _note.ProgramUnit = Reader;
            io.ReadUnformatted(Reader, Unit, 1 + (repeat & (Records - 1)));
            io.Get(_record, RecordLength, 8);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordAndPassOnceMore()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _note.Take(Reader, repeat);
            io.ReadUnformatted(Reader, Unit, 1 + (repeat & (Records - 1)));
            io.Get(_record, RecordLength, 8);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordAndStoreUnitAndRecordOnceMore()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            var record = 1 + (repeat & (Records - 1));
            _note.Unit = Unit;
            _note.Record = record;
            io.ReadUnformatted(Reader, Unit, record);
            io.Get(_record, RecordLength, 8);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }

    /// <summary>Holds the classes of program units, as a translated library's does.</summary>
    public static class ProgramUnits
    {
        /// <summary>The program unit the reads say they are in.</summary>
        public sealed class READER : FortranProgramUnit
        {
            /// <summary>The one instance.</summary>
            public static readonly READER Value = new();

            private READER()
            {
            }
        }
    }

    // Stands for the runtime's own object, which a statement's call stores
    // the program unit, the unit and the record in.
    private sealed class Note
    {
        public FortranProgramUnit? ProgramUnit { get; set; }

        public int Last { get; private set; }

        public int Unit { get; set; }

        public int Record { get; set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Take(FortranProgramUnit programUnit, int value)
        {
            ProgramUnit = programUnit;
            Last = value;
        }
    }
}
