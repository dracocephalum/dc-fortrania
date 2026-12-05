using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What an <c>OPEN</c> and a <c>CLOSE</c> of a unit cost, and an
/// <c>INQUIRE</c> by file, against a provider's own file opened and
/// disposed with nothing of a unit around it. A program that opens a
/// file for every piece of work it does pays the first two each time.
/// </summary>
/// <remarks>
/// The file is one in memory, which is the least a provider can do to
/// open one, so what the runtime does around it shows as large as it
/// can.
/// </remarks>
[SkipLocalsInit]
public unsafe class OpenCloseBenchmarks : IDisposable
{
    private const int Unit = 11;
    private const int RecordLength = 64;

    private static readonly FortranProgramUnit Opener = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private MemoryFileProvider? _files;
    private FortranIO? _shared;
    private FortranIOContext? _io;
    private FortranFileRequest _request;

    [GlobalSetup]
    public void Open()
    {
        _files = new MemoryFileProvider(FortranHeap.Native);
        _shared = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [_files]);
        _io = new FortranIOContext(_shared);
        _io.Require(_io.Open(Opener, Unit, file: "kernel"u8, access: "DIRECT"u8, recl: RecordLength));
        _io.Require(_io.Close(Opener, Unit));
        _request = new FortranFileRequest { IO = _io, ProgramUnit = Opener, Name = "kernel", Status = FortranFileStatus.Old };
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _io?.Dispose();
        _io = null;
        _shared?.Dispose();
        _shared = null;
        _files?.Dispose();
        _files = null;
        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public long OpenAFileOfTheProvidersAndDisposeIt()
    {
        var files = _files!;
        long sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            using var file = files.Open(in _request);
            sum += file.Length;
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public long OpenAUnitAndCloseIt()
    {
        var io = _io!;
        long sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            sum += io.Open(Opener, Unit, file: "kernel"u8, status: "OLD"u8, access: "DIRECT"u8, recl: RecordLength);
            sum += io.Close(Opener, Unit);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public long InquireAboutAFile()
    {
        var io = _io!;
        long sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            int exists;
            sum += io.InquireFile(Opener, "kernel"u8, exist: &exists);
            sum += exists;
        }

        return sum;
    }
}
