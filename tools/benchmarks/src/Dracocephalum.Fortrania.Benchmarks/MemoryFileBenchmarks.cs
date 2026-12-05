using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a file kept in memory costs to read and to write in each of its
/// two layouts: <c>MemoryFileProvider</c> with its files in pieces of the
/// heap, which finds the piece a record is in, and with each in one
/// block. Reads are set against bytes registered with the context, which
/// are read by one copy from an array; writes, which that cannot take,
/// against each other.
/// </summary>
/// <remarks>
/// Records of 64 bytes are read by number, here and there over a file of
/// 64 KB, which is five pieces, and written in sequence from the start of
/// a file that is already that long. The array is what such a file was
/// before it was pieces, as far as a read goes. The second read of the
/// array is the control: it is the baseline's own code, and what it
/// differs by is what where the compiled code lies is worth here.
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
    private FortranIOContext? _block;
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

        var mounted = new MemoryFileProvider(FortranHeap.Native);
        mounted.Mount("records", new ReadOnlyMemory<byte>(bytes));
        _array = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [mounted]));
        _array.Require(_array.Open(Caller, Unit, file: "records"u8, access: "DIRECT"u8, recl: RecordLength));

        _pieces = Open(MemoryFileLayout.Segmented, bytes);
        _block = Open(MemoryFileLayout.Contiguous, bytes);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _array?.Dispose();
        _array = null;
        _pieces?.Dispose();
        _pieces = null;
        _block?.Dispose();
        _block = null;
        NativeMemory.AlignedFree(_record);
        _record = null;
        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Read")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAnArray() => ReadRecords(_array!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAnArrayOnceMore() => ReadRecords(_array!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfPieces() => ReadRecords(_pieces!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfABlock() => ReadRecords(_block!);

    [BenchmarkCategory("Write")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfPieces() => WriteRecords(_pieces!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfPiecesOnceMore() => WriteRecords(_pieces!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfABlock() => WriteRecords(_block!);

    private static FortranIOContext Open(MemoryFileLayout layout, byte[] bytes)
    {
        var provider = new MemoryFileProvider(FortranHeap.Native) { Layout = layout };
        var io = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [provider]));

        // Made as a program would leave it, so that it lies in the layout
        // and may be written; a file the host mounts would be neither.
        using (var file = provider.Open(new FortranFileRequest { IO = io, ProgramUnit = Caller, Name = "records", Status = FortranFileStatus.Replace }))
        {
            file.Write(0, bytes);
        }

        io.Require(io.Open(Caller, Unit, file: "records"u8, access: "DIRECT"u8, recl: RecordLength));
        return io;
    }

    // Each record is written with the first byte it had, which is what the
    // reads look at.
    private int WriteRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _record[0] = (byte)(repeat & 7);
            io.WriteUnformatted(Caller, Unit, repeat + 1);
            io.Put(_record, RecordLength, 1);
            sum += io.EndWrite();
        }

        return sum;
    }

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
