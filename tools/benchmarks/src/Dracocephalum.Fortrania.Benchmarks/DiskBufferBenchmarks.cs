using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a buffer is worth to a file on disk: a <c>FortranIO</c> with
/// <c>BufferSize</c> set in its options, against the same with none, which
/// reads and writes every record with a call to the system. Two uses are
/// measured, the one a buffer is for and the one it is not: short lines
/// written in sequence, and records read by number.
/// </summary>
/// <remarks>
/// The files are real ones, in a folder of the system's for temporary
/// files, so the figures are this machine's disk and its scanner as much as
/// the runtime. A run of lines begins by rewinding the unit, which cuts the
/// file off and hands a buffer on, so a buffer is emptied once for every
/// 64 lines here and would be less often in a program.
/// </remarks>
[SkipLocalsInit]
public unsafe class DiskBufferBenchmarks : IDisposable
{
    private const int Lines = 11;
    private const int Records = 12;
    private const int LineLength = 40;
    private const int RecordLength = 1024;
    private const int RecordCount = 8;
    private const int Buffer = 64 * 1024;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private string? _folder;
    private FortranIOContext? _plain;
    private FortranIOContext? _buffered;
    private byte* _record;

    [GlobalSetup]
    public void Open()
    {
        _folder = Path.Combine(Path.GetTempPath(), "fortrania-benchmarks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _record = (byte*)NativeMemory.AlignedAlloc(RecordLength, 64);
        new Span<byte>(_record, RecordLength).Fill((byte)'x');
        _plain = Open(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, "plain");
        _buffered = Open(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), BufferSize = Buffer }, "buffered");
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _plain?.Dispose();
        _plain = null;
        _buffered?.Dispose();
        _buffered = null;
        NativeMemory.AlignedFree(_record);
        _record = null;
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Lines")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteLines() => WriteLines(_plain!);

    [BenchmarkCategory("Lines")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteLinesWithBuffer() => WriteLines(_buffered!);

    [BenchmarkCategory("Records")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecords() => ReadRecords(_plain!);

    [BenchmarkCategory("Records")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsWithBuffer() => ReadRecords(_buffered!);

    private FortranIOContext Open(FortranIOOptions options, string name)
    {
        var io = new FortranIOContext(new FortranIO(options, FortranHeap.Native, [new DiskFileProvider()]));
        io.Require(io.Open(Caller, Lines, file: Encoding.UTF8.GetBytes(Path.Combine(_folder!, name + ".txt"))));
        io.Require(io.Open(Caller, Records, file: Encoding.UTF8.GetBytes(Path.Combine(_folder!, name + ".bin")), access: "DIRECT"u8, recl: RecordLength));
        for (var record = 1; record <= RecordCount; record++)
        {
            _record[0] = (byte)record;
            io.WriteUnformatted(Caller, Records, record);
            io.Put(_record, RecordLength, 1);
            io.Require(io.EndWrite());
        }

        io.Flush();
        return io;
    }

    private int WriteLines(FortranIOContext io)
    {
        var sum = io.Rewind(Caller, Lines);
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.WriteFormatted(Caller, Lines, "(A)"u8);
            io.Write(_record, LineLength);
            sum += io.EndWrite();
        }

        return sum;
    }

    private int ReadRecords(FortranIOContext io)
    {
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadUnformatted(Caller, Records, 1 + (repeat & (RecordCount - 1)));
            io.Get(_record, RecordLength, 1);
            sum += io.EndRead() + _record[0];
        }

        return sum;
    }
}
