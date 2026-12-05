using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a <see cref="FortranIO"/> that is synchronized costs a record read
/// and written, with nobody else on the file: a file kept in memory by its
/// provider, and one the <see cref="FortranIO"/> holds, each set against
/// the same file through one that is not.
/// </summary>
/// <remarks>
/// Records of 64 bytes are read by number, here and there over a file of
/// 64 KB, and written in sequence from its start. The second run of the
/// file that is not synchronized is the control: it is the baseline's own
/// code, and what it differs by is what where the compiled code lies is
/// worth here.
/// </remarks>
[SkipLocalsInit]
public unsafe class SynchronizedFileBenchmarks : IDisposable
{
    private const int Unit = 12;
    private const int RecordLength = 64;
    private const int RecordCount = 1024;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private FortranIO? _plainIO;
    private FortranIO? _synchronizedIO;
    private FortranIO? _plainHeldIO;
    private FortranIO? _synchronizedHeldIO;
    private FortranIOContext? _plain;
    private FortranIOContext? _synchronized;
    private FortranIOContext? _plainHeld;
    private FortranIOContext? _synchronizedHeld;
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

        (_plainIO, _plain) = Open(bytes, isHeld: false, isSynchronized: false);
        (_synchronizedIO, _synchronized) = Open(bytes, isHeld: false, isSynchronized: true);
        (_plainHeldIO, _plainHeld) = Open(bytes, isHeld: true, isSynchronized: false);
        (_synchronizedHeldIO, _synchronizedHeld) = Open(bytes, isHeld: true, isSynchronized: true);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        foreach (var io in new[] { _plain, _synchronized, _plainHeld, _synchronizedHeld })
        {
            io?.Dispose();
        }

        foreach (var io in new[] { _plainIO, _synchronizedIO, _plainHeldIO, _synchronizedHeldIO })
        {
            io?.Dispose();
        }

        (_plain, _synchronized, _plainHeld, _synchronizedHeld) = (null, null, null, null);
        (_plainIO, _synchronizedIO, _plainHeldIO, _synchronizedHeldIO) = (null, null, null, null);
        NativeMemory.AlignedFree(_record);
        _record = null;
        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Read")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileInMemory() => ReadRecords(_plain!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileInMemoryOnceMore() => ReadRecords(_plain!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileInMemorySynchronized() => ReadRecords(_synchronized!);

    [BenchmarkCategory("Write")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileInMemory() => WriteRecords(_plain!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileInMemoryOnceMore() => WriteRecords(_plain!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileInMemorySynchronized() => WriteRecords(_synchronized!);

    [BenchmarkCategory("ReadHeld")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileHeld() => ReadRecords(_plainHeld!);

    [BenchmarkCategory("ReadHeld")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileHeldOnceMore() => ReadRecords(_plainHeld!);

    [BenchmarkCategory("ReadHeld")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileHeldSynchronized() => ReadRecords(_synchronizedHeld!);

    [BenchmarkCategory("WriteHeld")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileHeld() => WriteRecords(_plainHeld!);

    [BenchmarkCategory("WriteHeld")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileHeldOnceMore() => WriteRecords(_plainHeld!);

    [BenchmarkCategory("WriteHeld")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsOfAFileHeldSynchronized() => WriteRecords(_synchronizedHeld!);

    // A file made in memory as a program would leave it; held, it is a
    // snapshot that may be written, which the FortranIO keeps one copy of.
    private static (FortranIO IO, FortranIOContext Context) Open(byte[] bytes, bool isHeld, bool isSynchronized)
    {
        var provider = new MemoryFileProvider(FortranHeap.Native);
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            MemoryMode = isHeld ? FortranFileMemoryMode.Snapshot : FortranFileMemoryMode.None,
            IsSynchronized = isSynchronized,
        };
        var shared = new FortranIO(options, FortranHeap.Native, [provider]);
        var io = new FortranIOContext(shared);
        using (var file = provider.Open(new FortranFileRequest { IO = io, ProgramUnit = Caller, Name = "records", Status = FortranFileStatus.Replace }))
        {
            file.Write(0, bytes);
        }

        io.Require(io.Open(Caller, Unit, file: "records"u8, access: "DIRECT"u8, recl: RecordLength));
        return (shared, io);
    }

    // Each record is written with the first byte it had, which is what the
    // reads look at.
    private int WriteRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _record[0] = (byte)(repeat & 7);
            io.WriteUnformatted(Caller, Unit, (repeat & (RecordCount - 1)) + 1);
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
