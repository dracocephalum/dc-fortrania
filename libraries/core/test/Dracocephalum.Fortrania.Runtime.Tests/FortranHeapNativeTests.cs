using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranHeapNativeTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(4096)]
    [InlineData(65536)]
    public void Rent_WhenABlockIsToBeZero_ShouldGiveZerosAtTheAlignment(int alignment)
    {
        // Arrange: a block is taken, dirtied and given back first, so that
        // what the next one is given may well be memory that was used.
        using (var dirtied = FortranHeap.Native.Rent(FortranHeapUsage.Files, 300_000, alignment))
        {
            new Span<byte>(dirtied.Address, 300_000).Fill(0xEE);
        }

        // Act
        using var sut = FortranHeap.Native.Rent(FortranHeapUsage.Files, 300_000, alignment, zeroed: true);

        // Assert
        ((nuint)sut.Address % (nuint)alignment).ShouldBe((nuint)0);
        new ReadOnlySpan<byte>(sut.Address, 300_000).IndexOfAnyExcept((byte)0).ShouldBe(-1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(4096)]
    public void Resize_WhenABlockGrowsAndShrinksManyTimes_ShouldKeepWhatItHeldAtTheAlignment(int alignment)
    {
        // Arrange: other blocks are taken between, so that the block has to
        // move as it grows and comes to lie otherwise to its alignment.
        using var sut = FortranHeap.Native.Rent(FortranHeapUsage.Files, 16, alignment);
        var between = new List<FortranHeapBlock>();
        var length = 16;
        Fill(sut.Address, 0, length);

        // Act and assert
        try
        {
            for (var round = 0; round < 24; round++)
            {
                var next = round % 5 == 4 ? length / 3 : (length * 2) + 13;
                sut.Resize(next);
                ((nuint)sut.Address % (nuint)alignment).ShouldBe((nuint)0);
                Check(sut.Address, Math.Min(length, next));
                Fill(sut.Address, Math.Min(length, next), next);
                length = next;
                between.Add(FortranHeap.Native.Rent(FortranHeapUsage.Files, 1000 + (round * 777), alignment: 16));
            }
        }
        finally
        {
            foreach (var block in between)
            {
                block.Dispose();
            }
        }
    }

    [Fact]
    public void Rent_WhenALargeTableIsTakenAsZero_ShouldNotBeHeldByTheProcessUntilItIsTouched()
    {
        // Arrange: far more than the process holds, were it written over.
        const long Bytes = 512L * 1024 * 1024;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        process.Refresh();
        var before = process.WorkingSet64;

        // Act
        using var sut = FortranHeap.Native.Rent(FortranHeapUsage.Files, Bytes, alignment: 16, zeroed: true);
        sut.Address[0] = 1;
        sut.Address[Bytes - 1] = 1;
        process.Refresh();
        var grownBy = process.WorkingSet64 - before;

        // Assert: two pages were touched, and what else the process did
        // meanwhile is nowhere near the half of the table.
        grownBy.ShouldBeLessThan(Bytes / 2);
        sut.Address[Bytes / 2].ShouldBe((byte)0);
    }

    private static void Fill(byte* block, int from, int to)
    {
        for (var index = from; index < to; index++)
        {
            block[index] = (byte)((index * 31) + 7);
        }
    }

    private static void Check(byte* block, int length)
    {
        for (var index = 0; index < length; index++)
        {
            if (block[index] != (byte)((index * 31) + 7))
            {
                block[index].ShouldBe((byte)((index * 31) + 7), $"at {index}");
            }
        }
    }
}
