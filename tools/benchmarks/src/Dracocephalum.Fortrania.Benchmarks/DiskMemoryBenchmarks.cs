using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What having a file in memory is worth to a program that reads it:
/// <c>DiskFileProvider</c> with its <c>MemoryMode</c> set to a snapshot of the
/// file or to map it, against the same provider reading every record from the disk
/// with a call to the system. Records of 1024 bytes are read by number.
/// </summary>
/// <remarks>
/// The file is a real one, in a folder of the system's for temporary
/// files, so the baseline is this machine's disk and its scanner as much
/// as the runtime; the two candidates touch neither once the file is
/// open. What opening costs, a whole read for the one and nothing for the
/// other, is not in the figures.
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
    private byte* _record;

    [GlobalSetup]
    public void Open()
    {
        _folder = Path.Combine(Path.GetTempPath(), "fortrania-benchmarks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _record = (byte*)NativeMemory.AlignedAlloc(RecordLength, 64);
        new Span<byte>(_record, RecordLength).Fill((byte)'x');

        var name = Encoding.UTF8.GetBytes(Path.Combine(_folder, "records.bin"));
        using (var writer = new FortranIOContext())
        {
            writer.Require(writer.Open(Caller, Unit, file: name, access: "DIRECT"u8, recl: RecordLength));
            for (var record = 1; record <= RecordCount; record++)
            {
                _record[0] = (byte)record;
                writer.WriteUnformatted(Caller, Unit, record);
                writer.Put(_record, RecordLength, 1);
                writer.Require(writer.EndWrite());
            }
        }

        _onDisk = Open(DiskFileMemoryMode.None, name);
        _snapshot = Open(DiskFileMemoryMode.Snapshot, name);
        _mapped = Open(DiskFileMemoryMode.Mapped, name);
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
        NativeMemory.AlignedFree(_record);
        _record = null;
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsFromDisk() => ReadRecords(_onDisk!);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfASnapshot() => ReadRecords(_snapshot!);

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsOfAFileMapped() => ReadRecords(_mapped!);

    private static FortranIOContext Open(DiskFileMemoryMode mode, byte[] name)
    {
        var io = new FortranIOContext(new FortranIO(new DiskFileProvider { MemoryMode = mode }));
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
}
