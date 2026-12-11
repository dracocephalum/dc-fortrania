using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What it costs a context to take and give back the memory its program
/// units keep between calls: a block of the system's for each unit, which
/// is how it was done, against pieces carved from blocks of a context's
/// heap, which is how it is done.
/// </summary>
/// <remarks>
/// One operation is a context's whole life: 256 units of 16 to 2048 bytes
/// taken, a byte of each written, and all of it given back. It is not a
/// computation path; a context does it once.
/// </remarks>
public unsafe class HeapBenchmarks
{
    private const int Units = 256;

    private readonly nint[] _blocks = new nint[Units];

    [Benchmark(Baseline = true)]
    public long TakeABlockOfTheSystemsForEachUnit()
    {
        long sum = 0;
        for (var unit = 0; unit < Units; unit++)
        {
            var block = (byte*)NativeMemory.AllocZeroed((nuint)GetSize(unit));
            block[0] = 1;
            sum += (nint)block & 15;
            _blocks[unit] = (nint)block;
        }

        for (var unit = 0; unit < Units; unit++)
        {
            NativeMemory.Free((void*)_blocks[unit]);
        }

        return sum;
    }

    [Benchmark]
    public long CarveEachUnitFromTheContextsHeap()
    {
        using var heap = new FortranHeapContext(FortranHeap.Native);
        long sum = 0;
        for (var unit = 0; unit < Units; unit++)
        {
            var block = heap.Allocate(FortranHeapUsage.SavedState, GetSize(unit), 16);
            block[0] = 1;
            sum += (nint)block & 15;
        }

        return sum;
    }

    // From 16 bytes to 2048, the small ones the most.
    private static int GetSize(int unit) => 16 << (unit % 8);
}
