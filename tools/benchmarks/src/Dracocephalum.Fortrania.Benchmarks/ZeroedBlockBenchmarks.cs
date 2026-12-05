using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// What a block that is to be zero costs to take: one the heap writes
/// over with zeros, which is how the native heap gave it, against one the
/// system gives as zero, which is how it gives it.
/// </summary>
/// <remarks>
/// <para>
/// A program unit's state is taken zero on the unit's first call, and a
/// large program has units whose state is a table of many megabytes of
/// which a run uses a little. So the first is such a table: 64 MB taken,
/// a byte written in each of sixteen pages spread over it, and all of it
/// given back. Memory the system gives as zero is paid for a page at a
/// time as each is first touched; memory written over is paid for whole.
/// </para>
/// <para>
/// The second is a chunk as a context's heap takes them, 64 KB on a line
/// of cache, written whole: what is all used gains nothing from being
/// zero already, and is here to show it loses nothing. The third is a
/// megabyte that need not be zero, taken and given back, for what the
/// room the heap keeps before a block costs where nothing is cleared.
/// </para>
/// <para>
/// Each has the baseline once more as its control. None is a computation
/// path; a context takes a unit's state once.
/// </para>
/// </remarks>
public unsafe class ZeroedBlockBenchmarks
{
    private const int TableBytes = 64 * 1024 * 1024;
    private const int TablePagesTouched = 16;
    private const int ChunkBytes = 64 * 1024;
    private const int PlainBytes = 1024 * 1024;

    // Where the blocks come from, held so that every candidate is a call
    // on the benchmark's own instance.
    private readonly FortranHeap _heap = FortranHeap.Native;
    private readonly int _tableBytes = TableBytes;
    private readonly int _chunkBytes = ChunkBytes;
    private readonly int _plainBytes = PlainBytes;

    [BenchmarkCategory("Table")]
    [Benchmark(Baseline = true)]
    public long TakeATableAndWriteZerosOverIt() => TakeClearedByHand(_tableBytes, 16, TablePagesTouched);

    [BenchmarkCategory("Table")]
    [Benchmark]
    public long TakeATableAndWriteZerosOverItOnceMore() => TakeClearedByHand(_tableBytes, 16, TablePagesTouched);

    [BenchmarkCategory("Table")]
    [Benchmark]
    public long TakeATableOfTheHeapAsZero() => TakeOfTheHeap(_tableBytes, 16, zeroed: true, TablePagesTouched);

    [BenchmarkCategory("Table")]
    [Benchmark]
    public long TakeATableAsAUnitsState()
    {
        using var heap = new FortranHeapContext(FortranHeap.Native);
        return Touch(heap.Allocate(FortranHeapUsage.SavedState, _tableBytes, 16), _tableBytes, TablePagesTouched);
    }

    [BenchmarkCategory("Chunk")]
    [Benchmark(Baseline = true)]
    public long TakeAChunkAndWriteZerosOverIt() => TakeClearedByHand(_chunkBytes, 64, places: 0);

    [BenchmarkCategory("Chunk")]
    [Benchmark]
    public long TakeAChunkAndWriteZerosOverItOnceMore() => TakeClearedByHand(_chunkBytes, 64, places: 0);

    [BenchmarkCategory("Chunk")]
    [Benchmark]
    public long TakeAChunkOfTheHeapAsZero() => TakeOfTheHeap(_chunkBytes, 64, zeroed: true, places: 0);

    [BenchmarkCategory("Plain")]
    [Benchmark(Baseline = true)]
    public long TakeAMegabyteOfTheSystemAtAnAlignment()
    {
        var block = (byte*)NativeMemory.AlignedAlloc((nuint)_plainBytes, 64);
        var sum = Touch(block, _plainBytes, places: 1);
        NativeMemory.AlignedFree(block);
        return sum;
    }

    [BenchmarkCategory("Plain")]
    [Benchmark]
    public long TakeAMegabyteOfTheSystemAtAnAlignmentOnceMore() => TakeAMegabyteOfTheSystemAtAnAlignment();

    [BenchmarkCategory("Plain")]
    [Benchmark]
    public long TakeAMegabyteOfTheHeap() => TakeOfTheHeap(_plainBytes, 64, zeroed: false, places: 1);

    private static long TakeClearedByHand(int bytes, int alignment, int places)
    {
        var block = (byte*)NativeMemory.AlignedAlloc((nuint)bytes, (nuint)alignment);
        NativeMemory.Clear(block, (nuint)bytes);
        var sum = Touch(block, bytes, places);
        NativeMemory.AlignedFree(block);
        return sum;
    }

    private long TakeOfTheHeap(int bytes, int alignment, bool zeroed, int places)
    {
        using var block = _heap.Rent(FortranHeapUsage.Files, bytes, alignment, zeroed);
        return Touch(block.Address, bytes, places);
    }

    // Writes a byte at each of so many places spread evenly over the
    // block, or every byte of it where no number of places is given, and
    // gives what the places held before, which is nothing for a block
    // that was zero.
    private static long Touch(byte* block, int bytes, int places)
    {
        long sum = 0;
        if (places == 0)
        {
            for (var index = 0; index < bytes; index += sizeof(long))
            {
                sum += *(long*)(block + index);
                *(long*)(block + index) = index;
            }

            return sum;
        }

        var step = bytes / places;
        for (var place = 0; place < places; place++)
        {
            sum += block[place * step] & (places == 1 ? 0 : 0xFF);
            block[place * step] = 1;
        }

        return sum;
    }
}
