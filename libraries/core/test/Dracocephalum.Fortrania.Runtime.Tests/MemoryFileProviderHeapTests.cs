using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a file kept in memory takes from its heap and gives back to it,
/// and what several threads may do to one file at once.
/// </summary>
public class MemoryFileProviderHeapTests
{
    [Fact]
    public void Write_WhenAFileGrowsPastOneBlockAndAnother_ShouldKeepEveryByteAndCopyNone()
    {
        // Arrange: blocks of 4, 8 and 16 KB hold the first 28 KB.
        var heap = new CountingHeap();
        var provider = new MemoryFileProvider(heap);
        using var file = provider.Open(Request("a.dat", FortranFileStatus.New));
        var written = new byte[20_000];
        Random.Shared.NextBytes(written);
        var read = new byte[20_000];

        // Act: one write over three blocks, and a read that starts in the
        // first and ends in the third.
        file.Write(1000, written);
        var afterOne = heap.Allocated;
        file.Write(21_000, [1, 2, 3]);
        var count = file.Read(1000, read);
        var tail = new byte[8];
        var atEnd = file.Read(20_999, tail);

        // Assert
        (afterOne, heap.Allocated, heap.Freed).ShouldBe((3, 3, 0));
        (file.Length, count, atEnd).ShouldBe((21_003L, 20_000, 4));
        read.ShouldBe(written);
        tail[..4].ShouldBe([written[^1], 1, 2, 3]);
    }

    [Fact]
    public void Write_WhenAFileIsLongerThanTheDoublingBlocks_ShouldHoldItInBlocksOfOneSize()
    {
        // Arrange: eleven blocks that double hold 8 MB less 4 KB, and
        // every block after them is of 4 MB.
        var heap = new CountingHeap();
        var provider = new MemoryFileProvider(heap);
        using var file = provider.Open(Request("large.dat", FortranFileStatus.New));
        const long Far = (20L * 1024 * 1024) + 5;
        var buffer = new byte[3];

        // Act
        file.Write(Far, [9, 8, 7]);
        var read = file.Read(Far, buffer);
        var hole = new byte[4];
        file.Read((8L * 1024 * 1024) - 4096 - 2, hole).ShouldBe(4);

        // Assert
        heap.Allocated.ShouldBe(11 + 4);
        (file.Length, read).ShouldBe((Far + 3, 3));
        buffer.ShouldBe([9, 8, 7]);
        hole.ShouldBe([0, 0, 0, 0]);
    }

    [Fact]
    public void Truncate_WhenAFileIsCutOffAndWrittenPastItsEndAgain_ShouldShowZerosWhereTheOldBytesWere()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using var file = provider.Open(Request("a.dat", FortranFileStatus.New));
        file.Write(0, [1, 2, 3, 4, 5, 6, 7, 8]);
        var buffer = new byte[8];

        // Act
        file.Truncate(2);
        file.Write(6, [9]);
        file.Truncate(8);
        var read = file.Read(0, buffer);

        // Assert
        read.ShouldBe(8);
        buffer.ShouldBe([1, 2, 0, 0, 0, 0, 9, 0]);
    }

    [Fact]
    public void Delete_WhenAUnitStillHasTheFile_ShouldGiveItsMemoryBackWithThatUnit()
    {
        // Arrange
        var heap = new CountingHeap();
        var provider = new MemoryFileProvider(heap);
        var first = provider.Open(Request("a.dat", FortranFileStatus.New));
        var second = provider.Open(Request("a.dat", FortranFileStatus.Old));
        first.Write(0, [1]);

        // Act
        provider.Delete(Request("a.dat"));
        var afterDelete = heap.Freed;
        first.Dispose();
        first.Dispose();
        var afterFirst = heap.Freed;
        var buffer = new byte[1];
        second.Read(0, buffer).ShouldBe(1);
        second.Dispose();

        // Assert
        (afterDelete, afterFirst, heap.Freed).ShouldBe((0, 0, 1));
        buffer[0].ShouldBe((byte)1);
    }

    [Fact]
    public void Constructor_WhenNoHeapIsGiven_ShouldThrow()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new MemoryFileProvider(null!)).ParamName.ShouldBe("heap");
    }

    [Fact]
    public void Dispose_WhenFilesAreThere_ShouldGiveTheirMemoryBackAsClearDoes()
    {
        // Arrange
        var heap = new CountingHeap();
        var sut = new MemoryFileProvider(heap);
        MakeFile(sut, "made.dat", [1, 2]);

        // Act
        sut.Dispose();

        // Assert
        (heap.Allocated, heap.Freed, sut.Count).ShouldBe((1, 1, 0));
    }

    [Fact]
    public void Clear_WhenFilesAreThere_ShouldDeleteThemAllAndKeepWhatAUnitStillHas()
    {
        // Arrange
        var heap = new CountingHeap();
        var provider = new MemoryFileProvider(heap);
        MakeFile(provider, "kept.dat", [1, 2]);
        MakeFile(provider, "closed.dat", [3]);
        provider.Mount("closed.dat", new byte[] { 4, 5 });
        using (var scratch = provider.Open(Request(string.Empty, FortranFileStatus.Scratch)))
        {
            scratch.Write(0, [6]);
        }

        var open = provider.Open(Request("kept.dat", FortranFileStatus.Old));
        var beforeClear = (heap.Allocated, heap.Freed);

        // Act
        provider.Clear();
        var afterClear = heap.Freed;
        var buffer = new byte[2];
        open.Read(0, buffer).ShouldBe(2);
        open.Dispose();

        // Assert: the file mounted over gave its memory back, what is
        // mounted takes none of the heap's, and the scratch file went with
        // its unit.
        beforeClear.ShouldBe((3, 2));
        (afterClear, heap.Freed, provider.Count).ShouldBe((2, 3, 0));
        buffer.ShouldBe([1, 2]);
        provider.TryGetContents("kept.dat", out var none).ShouldBeFalse();
        none.ShouldBeEmpty();
    }

    [Fact]
    public async Task Read_WhenAnotherThreadMakesTheFileLonger_ShouldSeeOnlyWhatWasWritten()
    {
        // Arrange: every record of 8 bytes holds its own number, so a
        // reader that saw memory that is not the file's would find another.
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using var writer = provider.Open(Request("growing.dat", FortranFileStatus.New));
        const int Records = 200_000;
        var failures = 0;
        var reads = 0L;
        using var stop = new CancellationTokenSource();

        // Act
        var readers = Enumerable.Range(0, 3).Select(_ => OnAThreadOfItsOwn(() =>
        {
            using var reader = provider.Open(Request("growing.dat", FortranFileStatus.Old));
            Span<byte> record = stackalloc byte[8];
            var random = new Random();
            while (!stop.IsCancellationRequested)
            {
                var length = reader.Length;
                if (length < 8)
                {
                    continue;
                }

                var number = random.NextInt64(length / 8);
                if (reader.Read(number * 8, record) != 8 || BitConverter.ToInt64(record) != number)
                {
                    Interlocked.Increment(ref failures);
                }

                Interlocked.Increment(ref reads);
            }
        })).ToArray();

        for (long number = 0; number < Records; number++)
        {
            writer.Write(number * 8, BitConverter.GetBytes(number));

            // The file is not grown faster than it is read: on a machine
            // of few processors the writer would be done before a reader
            // had begun.
            if (number % 5000 == 0)
            {
                var seen = Volatile.Read(ref reads);
                SpinWait.SpinUntil(() => Volatile.Read(ref reads) > seen, TimeSpan.FromSeconds(30)).ShouldBeTrue();
            }
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);

        // Assert
        failures.ShouldBe(0);
        reads.ShouldBeGreaterThan(Records / 5000);
        writer.Length.ShouldBe(Records * 8L);
    }

    [Fact]
    public void Constructor_WhenNoHeapIsGiven_ShouldTakeTheSystems() =>
        new MemoryFileProvider(FortranHeap.Native).Heap.ShouldBeSameAs(FortranHeap.Native);

    // Not from the pool of threads, which gives a new one slowly where the
    // tests beside this one have taken those it has.
    private static Task OnAThreadOfItsOwn(Action action) =>
        Task.Factory.StartNew(action, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
}
