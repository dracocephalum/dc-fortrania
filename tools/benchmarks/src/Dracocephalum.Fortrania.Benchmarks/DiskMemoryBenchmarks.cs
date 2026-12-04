using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What having a file in memory is worth to a program that reads it and
/// writes it: a disk's file with <c>MemoryMode</c> set to a
/// snapshot of the file or to map it, against the same file reading
/// and writing every record on the disk with a call to the system; and
/// what a file in memory that may be written costs to read against one
/// that may only be read. Records of 1024 bytes go by number.
/// </summary>
/// <remarks>
/// The files are real ones, in a folder of the system's for temporary
/// files, one for each way of holding it, so the figures of the disk are
/// this machine's disk and its scanner as much as the runtime. A file in
/// memory touches neither once it is open: what is written to it reaches
/// the disk when it is flushed or closed, which is not in the figures,
/// and neither is what opening costs. The second read of a snapshot that
/// is only read is the control: it is the baseline's own code, and what
/// it differs by is what where the compiled code lies is worth here.
/// </remarks>
[SkipLocalsInit]
public unsafe class DiskMemoryBenchmarks : IDisposable
{
    private const int Unit = 12;
    private const int RecordLength = 1024;
    private const int RecordCount = 8;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private string? _folder;
    private FortranIOContext? _onDisk;
    private FortranIOContext? _snapshot;
    private FortranIOContext? _mapped;
    private FortranIOContext? _snapshotOnlyRead;
    private FortranIOContext? _mappedOnlyRead;
    private FortranIOContext? _onDiskUntilWritten;
    private FortranIOContext? _copiedWhenWritten;
    private byte* _record;

    [GlobalSetup]
    public void Open()
    {
        _folder = Path.Combine(Path.GetTempPath(), "fortrania-benchmarks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _record = (byte*)NativeMemory.AlignedAlloc(RecordLength, 64);
        new Span<byte>(_record, RecordLength).Fill((byte)'x');

        _onDisk = Open(FortranFileMemoryMode.None, FortranFileAccess.ReadWrite, "disk");
        _snapshot = Open(FortranFileMemoryMode.Snapshot, FortranFileAccess.ReadWrite, "snapshot");
        _mapped = Open(FortranFileMemoryMode.Mapped, FortranFileAccess.ReadWrite, "mapped");
        _snapshotOnlyRead = Open(FortranFileMemoryMode.Snapshot, FortranFileAccess.Read, "snapshot-read");
        _mappedOnlyRead = Open(FortranFileMemoryMode.Mapped, FortranFileAccess.Read, "mapped-read");

        _onDiskUntilWritten = Open(FortranFileMemoryMode.None, FortranFileAccess.CopyOnWrite, "until-written");
        _copiedWhenWritten = Open(FortranFileMemoryMode.None, FortranFileAccess.CopyOnWrite, "copied");

        // Written once, so that what is read is a file that has been.
        WriteRecords(_snapshot);
        WriteRecords(_mapped);
        WriteRecords(_copiedWhenWritten);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _onDisk?.Dispose();
        _onDisk = null;
        _snapshot?.Dispose();
        _snapshot = null;
        _mapped?.Dispose();
        _mapped = null;
        _snapshotOnlyRead?.Dispose();
        _snapshotOnlyRead = null;
        _mappedOnlyRead?.Dispose();
        _mappedOnlyRead = null;
        _onDiskUntilWritten?.Dispose();
        _onDiskUntilWritten = null;
        _copiedWhenWritten?.Dispose();
        _copiedWhenWritten = null;
        NativeMemory.AlignedFree(_record);
        _record = null;
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Read")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsFromDisk() => ReadRecords(_onDisk!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfASnapshot() => ReadRecords(_snapshot!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileMapped() => ReadRecords(_mapped!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsFromDiskOfAFileCopiedWhenWritten() => ReadRecords(_onDiskUntilWritten!);

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileCopiedSinceItWasWritten() => ReadRecords(_copiedWhenWritten!);

    [BenchmarkCategory("Access")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfASnapshotOnlyRead() => ReadRecords(_snapshotOnlyRead!);

    [BenchmarkCategory("Access")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfASnapshotOnlyReadOnceMore() => ReadRecords(_snapshotOnlyRead!);

    [BenchmarkCategory("Access")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfASnapshotThatMayBeWritten() => ReadRecords(_snapshot!);

    [BenchmarkCategory("Access")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileMappedOnlyRead() => ReadRecords(_mappedOnlyRead!);

    [BenchmarkCategory("Access")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileMappedThatMayBeWritten() => ReadRecords(_mapped!);

    [BenchmarkCategory("Write")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsToDisk() => WriteRecords(_onDisk!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsToASnapshot() => WriteRecords(_snapshot!);

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsToAFileMapped() => WriteRecords(_mapped!);

    // A file of its own for each way of holding it, written on the disk
    // and then opened as told.
    private FortranIOContext Open(FortranFileMemoryMode mode, FortranFileAccess access, string kind)
    {
        var name = Encoding.UTF8.GetBytes(Path.Combine(_folder!, kind + ".bin"));
        using (var writer = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()])))
        {
            writer.Require(writer.Open(Caller, Unit, file: name, access: "DIRECT"u8, recl: RecordLength));
            WriteRecords(writer);
        }

        var io = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = access }, FortranHeap.Native, [new DiskFileProvider()]));
        io.Require(io.Open(Caller, Unit, file: name, status: "OLD"u8, access: "DIRECT"u8, recl: RecordLength));
        return io;
    }

    private int ReadRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadUnformatted(Caller, Unit, 1 + (repeat & (RecordCount - 1)));
            io.Get(_record, RecordLength, 1);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }

    // Each record written with its number as its first byte, which is
    // what the reads look at.
    private int WriteRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            var record = 1 + (repeat & (RecordCount - 1));
            _record[0] = (byte)record;
            io.WriteUnformatted(Caller, Unit, record);
            io.Put(_record, RecordLength, 1);
            sum += io.EndWrite();
        }

        return sum;
    }
}
