using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// Whether a program runs at another speed for where its units' saved
/// state lies: each unit's in a block of the system's own, zeroed by the
/// system, which is how it was, against each carved from the blocks of a
/// context's heap, or a block of that heap for a large one, which is how
/// it is. The code that uses the state is the same; only the addresses
/// differ.
/// </summary>
/// <remarks>
/// <para>
/// The units are 256 of small state, 16 to 976 bytes in no regular
/// order, as most are, and
/// eight of large, 64 KB to 1 MB, as those that hold tables are. Two
/// things are done to them. One touches two words of every small unit's
/// state in turn, as calls from one routine to the next do. The other
/// runs over the large states in pairs, adding to each number of one a
/// multiple of the same number of the other, as a routine does that
/// takes from one table and keeps in another.
/// </para>
/// <para>
/// The sizes are in no regular order because a regular one decides the
/// outcome. With sizes that came round every 4080 bytes, a little under a
/// page, the carved units were touched at addresses a page apart less a
/// few bytes and took 1.28 of the time; with these they take less than
/// the system's blocks do. It is the addresses and not the heap: units
/// laid one after another lie as their sizes have it.
/// </para>
/// <para>
/// The second of each as it was is the control: it is the baseline's own
/// code over the baseline's own memory, and what it differs by is what
/// where the compiled code lies is worth here.
/// </para>
/// </remarks>
[SkipLocalsInit]
public unsafe class StateLayoutBenchmarks : IDisposable
{
    private const int SmallUnits = 256;
    private const int LargeUnits = 8;

    private readonly nint[] _systemSmall = new nint[SmallUnits];
    private readonly nint[] _systemLarge = new nint[LargeUnits];
    private readonly nint[] _carvedSmall = new nint[SmallUnits];
    private readonly nint[] _carvedLarge = new nint[LargeUnits];
    private FortranHeapContext? _heap;

    [GlobalSetup]
    public void Allocate()
    {
        _heap = new FortranHeapContext(FortranHeap.Native);
        for (var unit = 0; unit < SmallUnits; unit++)
        {
            _systemSmall[unit] = (nint)NativeMemory.AllocZeroed((nuint)SmallSize(unit));
            _carvedSmall[unit] = (nint)_heap.Allocate(FortranHeapUsage.SavedState, SmallSize(unit), 16);
        }

        for (var unit = 0; unit < LargeUnits; unit++)
        {
            _systemLarge[unit] = (nint)NativeMemory.AllocZeroed((nuint)LargeSize(unit));
            _carvedLarge[unit] = (nint)_heap.Allocate(FortranHeapUsage.SavedState, LargeSize(unit), 16);
            for (var index = 0; index < LargeSize(unit) / sizeof(double); index++)
            {
                ((double*)_systemLarge[unit])[index] = index;
                ((double*)_carvedLarge[unit])[index] = index;
            }
        }
    }

    [GlobalCleanup]
    public void Dispose()
    {
        foreach (var block in _systemSmall)
        {
            NativeMemory.Free((void*)block);
        }

        foreach (var block in _systemLarge)
        {
            NativeMemory.Free((void*)block);
        }

        Array.Clear(_systemSmall);
        Array.Clear(_systemLarge);
        _heap?.Dispose();
        _heap = null;
        GC.SuppressFinalize(this);
    }

    [BenchmarkCategory("Scalars")]
    [Benchmark(Baseline = true)]
    public long TouchEveryUnitInBlocksOfTheSystems() => Touch(_systemSmall);

    [BenchmarkCategory("Scalars")]
    [Benchmark]
    public long TouchEveryUnitInBlocksOfTheSystemsOnceMore() => Touch(_systemSmall);

    [BenchmarkCategory("Scalars")]
    [Benchmark]
    public long TouchEveryUnitCarvedFromTheHeap() => Touch(_carvedSmall);

    [BenchmarkCategory("Arrays")]
    [Benchmark(Baseline = true)]
    public double RunOverTablesInBlocksOfTheSystems() => RunOver(_systemLarge);

    [BenchmarkCategory("Arrays")]
    [Benchmark]
    public double RunOverTablesInBlocksOfTheSystemsOnceMore() => RunOver(_systemLarge);

    [BenchmarkCategory("Arrays")]
    [Benchmark]
    public double RunOverTablesOfTheHeap() => RunOver(_carvedLarge);

    // From 16 bytes to 976, in an order that does not come round.
    private static int SmallSize(int unit) => 16 * (1 + ((unit * 37) % 61));

    // 64 KB, 128 KB, 256 KB and 1 MB, twice over, so that the pairs are
    // of one size and a size that is whole pages.
    private static int LargeSize(int unit) => (unit / 2) switch
    {
        0 => 64 * 1024,
        1 => 128 * 1024,
        2 => 256 * 1024,
        _ => 1024 * 1024,
    };

    private static long Touch(nint[] units)
    {
        long sum = 0;
        for (var round = 0; round < 16; round++)
        {
            for (var unit = 0; unit < units.Length; unit++)
            {
                var state = (long*)units[unit];
                state[0] += round;
                sum += state[0] + state[1];
            }
        }

        return sum;
    }

    private static double RunOver(nint[] units)
    {
        double sum = 0;
        for (var pair = 0; pair < units.Length; pair += 2)
        {
            var from = (double*)units[pair];
            var into = (double*)units[pair + 1];
            var count = LargeSize(pair) / sizeof(double);
            for (var index = 0; index < count; index++)
            {
                into[index] = (into[index] * 0.5) + (from[index] * 0.25);
            }

            sum += into[count - 1];
        }

        return sum;
    }
}
