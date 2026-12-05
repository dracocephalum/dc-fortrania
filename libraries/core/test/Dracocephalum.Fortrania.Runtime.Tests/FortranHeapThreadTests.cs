using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What several threads may do at once with one <see cref="FortranHeap"/>,
/// which every context of a host may share: the system's own, counted.
/// </summary>
public class FortranHeapThreadTests
{
    private const int Threads = 8;

    [Fact]
    public async Task Rent_WhenManyThreadsTakeResizeAndGiveBackBlocksAtOnce_ShouldKeepEveryBlocksBytesItsOwn()
    {
        // Arrange
        var heap = new CountingHeap();

        // Act: each thread fills its blocks with a byte of its own, makes
        // some of them longer, and looks at them before giving them back.
        var threads = Enumerable.Range(1, Threads).Select(index => Run(() => CountChanged(heap, (byte)index))).ToArray();
        var changed = (await Task.WhenAll(threads)).Sum();

        // Assert
        (changed, heap.Allocated - heap.Freed).ShouldBe((0, 0));
    }

    [Fact]
    public async Task Dispose_WhenTwoThreadsDisposeOneBlockAtOnce_ShouldGiveItBackOnce()
    {
        // Arrange
        const int Count = 2_000;
        var heap = new CountingHeap();
        var blocks = Enumerable.Range(0, Count).Select(_ => heap.Rent(FortranHeapUsage.Files, 64)).ToArray();

        // Act: both go through the blocks in the same order, so that they
        // meet on each.
        var both = Enumerable.Range(0, 2).Select(_ => Run(() => DisposeAll(blocks))).ToArray();
        await Task.WhenAll(both);

        // Assert
        (heap.Allocated, heap.Freed).ShouldBe((Count, Count));
    }

    private static Task<int> Run(Func<int> work) =>
        Task.Factory.StartNew(work, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static unsafe int CountChanged(FortranHeap heap, byte own)
    {
        var random = new Random(own);
        var changed = 0;
        for (var time = 0; time < 2_000; time++)
        {
            var length = random.Next(1, 1 << 14);
            using var block = heap.Rent(FortranHeapUsage.Files, length);
            new Span<byte>(block.Address, length).Fill(own);
            if ((time & 3) == 0)
            {
                block.Resize(length * 2L);
            }

            changed += new ReadOnlySpan<byte>(block.Address, length).IndexOfAnyExcept(own) >= 0 ? 1 : 0;
        }

        return changed;
    }

    private static int DisposeAll(FortranHeapBlock[] blocks)
    {
        foreach (var block in blocks)
        {
            block.Dispose();
        }

        return 0;
    }
}
