using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The two ways a file kept in memory is laid out: what either holds, what
/// a file that is one block takes from its heap as it grows, by how many
/// units are connected to it, and what several threads may do to a file of
/// either kind at once.
/// </summary>
public class MemoryFileProviderLayoutTests
{
    [Theory]
    [InlineData(MemoryFileLayout.Segmented)]
    [InlineData(MemoryFileLayout.Contiguous)]
    public void Write_WhenAFileGrowsIsCutOffAndGrowsAgain_ShouldHoldTheSameInEitherLayout(MemoryFileLayout layout)
    {
        // Arrange
        using var heap = new PoisoningHeap();
        var provider = new MemoryFileProvider { Heap = heap, Layout = layout };
        using var file = provider.Open(Request("a.dat", FortranFileStatus.New));
        var written = new byte[20_000];
        Random.Shared.NextBytes(written);
        var read = new byte[20_000];
        var edge = new byte[8];

        // Act
        file.Write(0, []);
        var empty = file.Length;
        file.Write(1000, written);
        var count = file.Read(1000, read);
        file.Truncate(1002);
        file.Write(1006, [9]);
        file.Truncate(1008);
        var atEdge = file.Read(1000, edge);
        var hole = new byte[4];
        file.Read(0, hole).ShouldBe(4);
        provider.TryGetContents("a.dat", out var copy).ShouldBeTrue();

        // Assert
        (empty, count, atEdge, file.Length).ShouldBe((0L, 20_000, 8, 1008L));
        read.ShouldBe(written);
        edge.ShouldBe([written[0], written[1], 0, 0, 0, 0, 9, 0]);
        hole.ShouldBe([0, 0, 0, 0]);
        copy.Length.ShouldBe(1008);
        copy[1006].ShouldBe((byte)9);
        provider.Clear();
    }

    [Fact]
    public void Write_WhenOneUnitMakesAContiguousFileLonger_ShouldKeepNoBlockTheFileHasLeft()
    {
        // Arrange
        using var heap = new PoisoningHeap();
        var provider = new MemoryFileProvider { Heap = heap, Layout = MemoryFileLayout.Contiguous };
        using var file = provider.Open(Request("a.dat", FortranFileStatus.New));
        var most = 0;

        // Act: from 4 KB to 512 KB, the block moved each time it doubles.
        for (long record = 0; record < 60_000; record++)
        {
            file.Write(record * 8, BitConverter.GetBytes(record));
            most = Math.Max(most, heap.Live);
        }

        var last = new byte[8];
        file.Read(59_999 * 8, last).ShouldBe(8);

        // Assert
        most.ShouldBe(1);
        BitConverter.ToInt64(last).ShouldBe(59_999);
    }

    [Fact]
    public void Write_WhenAContiguousFileIsSharedWhileItGrows_ShouldKeepTheBlocksItLeftUntilNobodyCanBeInOne()
    {
        // Arrange
        using var heap = new PoisoningHeap();
        var provider = new MemoryFileProvider { Heap = heap, Layout = MemoryFileLayout.Contiguous };
        var writer = provider.Open(Request("a.dat", FortranFileStatus.New));
        var reader = provider.Open(Request("a.dat", FortranFileStatus.Old));
        var other = provider.Open(Request("a.dat", FortranFileStatus.Old));

        // Act: three moves while shared, to 8, 16 and 32 KB.
        writer.Write(0, new byte[4096]);
        var atFirst = heap.Live;
        writer.Write(4096, [1]);
        writer.Write(8192, [1]);
        writer.Write(16_384, [1]);
        var whileShared = heap.Live;
        reader.Dispose();
        var withTwoLeft = heap.Live;
        other.Dispose();
        var withOneLeft = heap.Live;
        writer.Write(32_768, [1]);
        var afterGrowingAlone = heap.Live;
        var again = provider.Open(Request("a.dat", FortranFileStatus.Old));
        writer.Write(65_536, [1]);
        var sharedAgain = heap.Live;
        again.Dispose();
        writer.Dispose();
        var withNobody = heap.Live;
        provider.Delete(Request("a.dat"));

        // Assert: what was left goes when one unit makes the file longer
        // alone, and when the last unit is closed.
        (atFirst, whileShared, withTwoLeft, withOneLeft).ShouldBe((1, 4, 4, 4));
        (afterGrowingAlone, sharedAgain, withNobody, heap.Live).ShouldBe((1, 2, 1, 0));
    }

    [Theory]
    [InlineData(MemoryFileLayout.Segmented)]
    [InlineData(MemoryFileLayout.Contiguous)]
    public async Task Read_WhenUnitsComeAndGoWhileFilesGrow_ShouldNeverSeeMemoryGivenBack(MemoryFileLayout layout)
    {
        // Arrange: every record of 8 bytes holds its own number, and a
        // block given back is filled with a byte no record holds.
        using var heap = new PoisoningHeap();
        var provider = new MemoryFileProvider { Heap = heap, Layout = layout };
        const int Rounds = 30;
        const int Records = 20_000;
        var current = "none";
        var failures = 0;
        var reads = 0L;
        using var stop = new CancellationTokenSource();

        // Act: some units stay with a file while it grows, and others are
        // connected and closed again and again, so that a file is made
        // longer now alone and now shared.
        var readers = Enumerable.Range(0, 4).Select(index => OnAThreadOfItsOwn(() =>
        {
            Span<byte> record = stackalloc byte[8];
            var random = new Random(index);
            var stays = index < 2;
            while (!stop.IsCancellationRequested)
            {
                FortranFile file;
                try
                {
                    file = provider.Open(Request(Volatile.Read(ref current), FortranFileStatus.Old));
                }
                catch (FileNotFoundException)
                {
                    continue;
                }

                using (file)
                {
                    for (var read = 0; read < (stays ? 4000 : 20) && !stop.IsCancellationRequested; read++)
                    {
                        var length = file.Length;
                        if (length < 8)
                        {
                            continue;
                        }

                        var number = random.NextInt64(length / 8);
                        if (file.Read(number * 8, record) != 8 || BitConverter.ToInt64(record) != number)
                        {
                            Interlocked.Increment(ref failures);
                        }

                        Interlocked.Increment(ref reads);
                    }
                }
            }
        })).ToArray();

        for (var round = 0; round < Rounds; round++)
        {
            var name = $"file-{round}";
            using var writer = provider.Open(Request(name, FortranFileStatus.New));
            Volatile.Write(ref current, name);
            for (long number = 0; number < Records; number++)
            {
                writer.Write(number * 8, BitConverter.GetBytes(number));

                // The file is not grown faster than it is read: on a
                // machine of few processors the writer would be done
                // before a reader had begun.
                if (number % 1000 == 0)
                {
                    var seen = Volatile.Read(ref reads);
                    SpinWait.SpinUntil(() => Volatile.Read(ref reads) > seen, TimeSpan.FromSeconds(30)).ShouldBeTrue();
                }
            }

            provider.Delete(Request(name));
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);

        // Assert
        failures.ShouldBe(0);
        reads.ShouldBeGreaterThan(1000);
        heap.Live.ShouldBe(0);
    }

    [Theory]
    [InlineData(MemoryFileLayout.Segmented)]
    [InlineData(MemoryFileLayout.Contiguous)]
    public async Task Write_WhenOneContextRewritesRecordsWhileAnotherMakesTheFileLonger_ShouldLoseNoWrite(MemoryFileLayout layout)
    {
        // Arrange: a file is moved a few times as it grows, and the time
        // it takes is short, so many files are grown, each with a unit
        // that is writing its first records all the while.
        using var heap = new PoisoningHeap();
        var provider = new MemoryFileProvider { Heap = heap, Layout = layout };
        const int Rounds = 60;
        const int Rewritten = 500;
        const int Appended = 70_000;
        var lost = 0;
        var passes = 0L;
        var unequal = 0;

        // Act
        for (var round = 0; round < Rounds; round++)
        {
            var name = $"file-{round}";
            using var appender = provider.Open(Request(name, FortranFileStatus.New));
            appender.Write(0, new byte[Rewritten * 8]);
            var last = new long[Rewritten];
            var began = 0;
            using var stop = new CancellationTokenSource();

            // Before a record is written again it is read, and has to hold
            // what was written to it the time before; a write that went
            // into a block the file was leaving would not be there.
            void Rewrite()
            {
                using var file = provider.Open(Request(name, FortranFileStatus.Old));
                Span<byte> held = stackalloc byte[8];
                long value = 0;
                while (!stop.IsCancellationRequested)
                {
                    for (var record = 0; record < Rewritten; record++)
                    {
                        if (file.Read(record * 8L, held) != 8 || BitConverter.ToInt64(held) != last[record])
                        {
                            Interlocked.Increment(ref lost);
                        }

                        last[record] = ++value;
                        file.Write(record * 8L, BitConverter.GetBytes(value));
                    }

                    Volatile.Write(ref began, 1);
                    Interlocked.Increment(ref passes);
                }
            }

            var rewriter = OnAThreadOfItsOwn(Rewrite);
            SpinWait.SpinUntil(() => Volatile.Read(ref began) == 1, TimeSpan.FromSeconds(30)).ShouldBeTrue();
            for (long number = Rewritten; number < Appended; number++)
            {
                appender.Write(number * 8, BitConverter.GetBytes(number));
            }

            await stop.CancelAsync();
            await rewriter;
            var record8 = new byte[8];
            for (var record = 0; record < Rewritten; record++)
            {
                appender.Read(record * 8L, record8).ShouldBe(8);
                if (BitConverter.ToInt64(record8) != last[record])
                {
                    unequal++;
                }
            }

            appender.Length.ShouldBe(Appended * 8L);
            provider.Delete(Request(name));
        }

        // Assert
        (lost, unequal).ShouldBe((0, 0));
        passes.ShouldBeGreaterThan(Rounds);
    }

    // Not from the pool of threads, which gives a new one slowly where the
    // tests beside this one have taken those it has.
    private static Task OnAThreadOfItsOwn(Action action) =>
        Task.Factory.StartNew(action, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
}
