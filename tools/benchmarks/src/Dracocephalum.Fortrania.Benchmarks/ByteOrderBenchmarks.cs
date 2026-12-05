using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a file of the other byte order costs: unformatted records in
/// sequence, each an integer and an array of seven double precision
/// values, read and written with every number turned round, against the
/// same records in the machine's order.
/// </summary>
/// <remarks>
/// The files are kept in memory, so the figures are the runtime's and no
/// disk's. A run begins by rewinding its unit, once for every 64 records.
/// The second read in the machine's order is the control: it is the
/// baseline's own code, and what it differs by is what where the compiled
/// code lies is worth here.
/// </remarks>
[SkipLocalsInit]
public unsafe class ByteOrderBenchmarks : IDisposable
{
    private const int Native = 11;
    private const int Other = 12;
    private const int Values = 7;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private FortranIOContext? _io;
    private double* _values;
    private int _number;

    [GlobalSetup]
    public void Open()
    {
        _values = (double*)NativeMemory.AlignedAlloc(Values * sizeof(double), 64);
        new Span<double>(_values, Values).Fill(1.5);
        _io = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [new MemoryFileProvider(FortranHeap.Native)]));
        _io.Require(_io.Open(Caller, Native, file: "native"u8, form: "UNFORMATTED"u8));
        _io.Require(_io.Open(Caller, Other, file: "other"u8, form: "UNFORMATTED"u8, convert: "SWAP"u8));
        WriteRecords();
        WriteRecordsOfTheOtherOrder();
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _io?.Dispose();
        _io = null;
        NativeMemory.AlignedFree(_values);
        _values = null;
        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Read")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecords() => Read(Native);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOnceMore() => Read(Native);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfTheOtherOrder() => Read(Other);

    [BenchmarkCategory("Write")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecords() => Write(Native);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfTheOtherOrder() => Write(Other);

    private int Read(int unit)
    {
        var io = _io!;
        var sum = io.Rewind(Caller, unit);
        int number;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadUnformatted(Caller, unit);
            io.Get(&number, sizeof(int), sizeof(int));
            io.Get(_values, Values * sizeof(double), sizeof(double));
            sum += io.EndRead() + number;
        }

        return sum;
    }

    private int Write(int unit)
    {
        var io = _io!;
        var sum = io.Rewind(Caller, unit);
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _number = repeat & 7;
            fixed (int* number = &_number)
            {
                io.WriteUnformatted(Caller, unit);
                io.Put(number, sizeof(int), sizeof(int));
                io.Put(_values, Values * sizeof(double), sizeof(double));
                sum += io.EndWrite();
            }
        }

        return sum;
    }
}
