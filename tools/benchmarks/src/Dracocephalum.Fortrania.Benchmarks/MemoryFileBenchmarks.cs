using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a file kept in memory in pieces of the heap costs to read, against
/// a file that is one array of bytes: <c>MemoryFileProvider</c>, which
/// finds the piece a record is in and takes its length as another thread
/// may be changing it, against bytes registered with the context, which
/// are read by one copy from an array.
/// </summary>
/// <remarks>
/// Records of 64 bytes are read by number, here and there over a file of
/// 64 KB, which is five pieces. The array is what such a file was before
/// it was pieces, as far as a read goes. The second read of the array is
/// the control: it is the baseline's own code, and what it differs by is
/// what where the compiled code lies is worth here.
/// </remarks>
[SkipLocalsInit]
public unsafe class MemoryFileBenchmarks : IDisposable
{
    private const int Unit = 12;
    private const int RecordLength = 64;
    private const int RecordCount = 1024;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private FortranIOContext? _array;
    private FortranIOContext? _pieces;
    private byte* _record;

    [GlobalSetup]
    public void Open()
    {
        _record = (byte*)NativeMemory.AlignedAlloc(RecordLength, 64);
        var bytes = new byte[RecordLength * RecordCount];
        for (var record = 0; record < RecordCount; record++)
        {
            bytes[record * RecordLength] = (byte)(record & 7);
        }

        _array = new FortranIOContext();
        _array.Register("records", new ReadOnlyMemory<byte>(bytes));
        _array.Require(_array.Open(Caller, Unit, file: "records"u8, access: "DIRECT"u8, recl: RecordLength));

        var provider = new MemoryFileProvider();
        provider.Add("records", bytes);
        _pieces = new FortranIOContext(new FortranIO(provider));
        _pieces.Require(_pieces.Open(Caller, Unit, file: "records"u8, access: "DIRECT"u8, recl: RecordLength));
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _array?.Dispose();
        _array = null;
        _pieces?.Dispose();
        _pieces = null;
        NativeMemory.AlignedFree(_record);
        _record = null;
        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAnArray() => ReadRecords(_array!);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAnArrayOnceMore() => ReadRecords(_array!);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfPieces() => ReadRecords(_pieces!);

    private int ReadRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadUnformatted(Caller, Unit, 1 + ((repeat * 17) & (RecordCount - 1)));
            io.Get(_record, RecordLength, 1);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }
}
