using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A run of bytes in blocks of a heap, by itself. What it does behind a
/// file kept in memory, and what several threads may do to it at once, the
/// tests of that provider have.
/// </summary>
public class SegmentedMemoryTests
{
    [Fact]
    public void Write_WhenTheRunGrowsOverBlocks_ShouldHoldEveryByteAndZerosWhereNothingWasWritten()
    {
        // Arrange: blocks of 4, 8 and 16 KB hold the first 28 KB.
        var heap = new CountingHeap();
        using var sut = new SegmentedMemory(heap);
        var written = new byte[20_000];
        Random.Shared.NextBytes(written);
        var read = new byte[20_000];
        var hole = new byte[4];

        // Act
        sut.Write(1000, written);
        var count = sut.Read(1000, read);
        sut.Read(996, hole).ShouldBe(4);
        var atEnd = sut.Read(20_998, new byte[8]);
        var past = sut.Read(21_000, new byte[8]);

        // Assert
        (sut.Length, count, atEnd, past, heap.Allocated).ShouldBe((21_000L, 20_000, 2, 0, 3));
        read.ShouldBe(written);
        hole.ShouldBe([0, 0, 0, 0]);
    }

    [Fact]
    public void Truncate_WhenTheRunIsCutOffAndGrowsAgain_ShouldKeepItsBlocksAndShowZeros()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new SegmentedMemory(heap);
        sut.Write(0, [1, 2, 3, 4, 5, 6, 7, 8]);
        var buffer = new byte[8];

        // Act
        sut.Truncate(2);
        var cut = sut.Length;
        sut.Write(6, [9]);
        sut.Truncate(8);
        sut.Read(0, buffer).ShouldBe(8);

        // Assert
        (cut, sut.Length, heap.Allocated).ShouldBe((2L, 8L, 1));
        buffer.ShouldBe([1, 2, 0, 0, 0, 0, 9, 0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispose_WhenBlocksAreHeld_ShouldGiveEachBackWithItsLengthAndRefuseWhatComesAfter(bool isLeftToAFinalizer)
    {
        // Arrange: a heap that refuses a block given back with another
        // length than it was taken with.
        using var heap = new PoisoningHeap();
        var sut = new SegmentedMemory(heap, isLeftToAFinalizer);
        sut.Write(0, new byte[30_000]);
        var held = heap.Live;

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        (held, heap.Live, sut.Length).ShouldBe((4, 0, 0L));
        sut.Read(0, new byte[4]).ShouldBe(0);
        Should.Throw<ObjectDisposedException>(() => sut.Write(0, [1]));
        Should.Throw<ObjectDisposedException>(() => sut.Truncate(4));
    }
}
