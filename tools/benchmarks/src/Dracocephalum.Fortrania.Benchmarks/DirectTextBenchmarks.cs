using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a record of text costs by number, of a unit opened for formatted
/// direct access, against the same text as a line in sequence: a run of
/// records written by a format of one item, and a run read.
/// </summary>
/// <remarks>
/// The files are kept in memory, so the figures are the runtime's and no
/// disk's. A run in sequence begins by rewinding its unit, once for every
/// 64 lines. The second write in sequence is the control: it is the
/// baseline's own code, and what it differs by is what where the compiled
/// code lies is worth here.
/// </remarks>
[SkipLocalsInit]
public unsafe class DirectTextBenchmarks : IDisposable
{
    private const int InSequence = 11;
    private const int ByNumber = 12;
    private const int Length = 40;

    private static readonly FortranProgramUnit Caller = ProgramUnitBenchmarks.ProgramUnits.READER.Value;

    private FortranIOContext? _io;
    private byte* _text;

    [GlobalSetup]
    public void Open()
    {
        _text = (byte*)NativeMemory.AlignedAlloc(Length, 64);
        new Span<byte>(_text, Length).Fill((byte)'x');
        _io = new FortranIOContext(new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [new MemoryFileProvider(FortranHeap.Native)]));
        _io.Require(_io.Open(Caller, InSequence, file: "lines"u8));
        _io.Require(_io.Open(Caller, ByNumber, file: "records"u8, access: "DIRECT"u8, form: "FORMATTED"u8, recl: Length));
        WriteLinesInSequence();
        WriteRecordsByNumber();
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _io?.Dispose();
        _io = null;
        NativeMemory.AlignedFree(_text);
        _text = null;
        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Write")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteLinesInSequence() => WriteInSequence();

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteLinesInSequenceOnceMore() => WriteInSequence();

    [BenchmarkCategory("Write")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int WriteRecordsByNumber()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _text[0] = (byte)('0' + (repeat & 7));
            io.WriteFormatted(Caller, ByNumber, "(A)"u8, record: repeat + 1);
            io.Write(_text, Length);
            sum += io.EndWrite();
        }

        return sum;
    }

    [BenchmarkCategory("Read")]
    [Benchmark(Baseline = true, OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadLinesInSequence()
    {
        var io = _io!;
        var sum = io.Rewind(Caller, InSequence);
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadFormatted(Caller, InSequence, "(A)"u8);
            io.Read(_text, Length);
            sum += io.EndRead() + _text[0] - '0';
        }

        return sum;
    }

    [BenchmarkCategory("Read")]
    [Benchmark(OperationsPerInvoke = BenchmarkConfig.Repeats)]
    public int ReadRecordsByNumber()
    {
        var io = _io!;
        var sum = 0;
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            io.ReadFormatted(Caller, ByNumber, "(A)"u8, record: repeat + 1);
            io.Read(_text, Length);
            sum += io.EndRead() + _text[0] - '0';
        }

        return sum;
    }

    private int WriteInSequence()
    {
        var io = _io!;
        var sum = io.Rewind(Caller, InSequence);
        for (var repeat = 0; repeat < BenchmarkConfig.Repeats; repeat++)
        {
            _text[0] = (byte)('0' + (repeat & 7));
            io.WriteFormatted(Caller, InSequence, "(A)"u8);
            io.Write(_text, Length);
            sum += io.EndWrite();
        }

        return sum;
    }
}
