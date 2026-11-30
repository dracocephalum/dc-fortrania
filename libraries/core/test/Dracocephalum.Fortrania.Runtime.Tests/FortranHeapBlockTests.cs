using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranHeapBlockTests
{
    [Fact]
    public void Rent_WhenABlockIsTaken_ShouldKnowItsHeapItsLengthAndItsAlignment()
    {
        // Arrange
        var heap = new CountingHeap();

        // Act
        using var sut = heap.Rent(100, alignment: 4096, zeroed: true);

        // Assert
        (sut.Length, sut.IsDisposed, sut.ClearsOnDispose).ShouldBe((100L, false, false));
        sut.Heap.ShouldBeSameAs(heap);
        ((nint)sut.Address % 4096).ShouldBe(0);
        new ReadOnlySpan<byte>(sut.Address, 100).ToArray().ShouldAllBe(value => value == 0);
        heap.Allocated.ShouldBe(1);
    }

    [Fact]
    public void Dispose_WhenCalledMoreThanOnce_ShouldGiveTheBlockBackOnceAndRefuseItsAddress()
    {
        // Arrange
        var heap = new CountingHeap();
        var sut = heap.Rent(16);

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        (heap.Allocated, heap.Freed, sut.IsDisposed).ShouldBe((1, 1, true));
        Should.Throw<ObjectDisposedException>(() => _ = sut.Address);
    }

    [Fact]
    public void Dispose_WhenTheBlockClearsItself_ShouldLeaveNothingOfWhatItHeldForTheHeap()
    {
        // Arrange
        var heap = new KeepingHeap();
        var sut = heap.Rent(8);
        sut.Address[3] = 42;

        // Act
        sut.Dispose();
        var left = heap.LastFreed[3];
        var clearing = heap.Rent(8);
        clearing.ClearsOnDispose = true;
        clearing.Address[3] = 42;
        clearing.Dispose();

        // Assert
        (left, heap.LastFreed[3]).ShouldBe(((byte)42, (byte)0));
        heap.Release();
    }

    [Theory]
    [InlineData(-1, 16)]
    [InlineData(8, 0)]
    [InlineData(8, 24)]
    public void Rent_WhenTheLengthOrTheAlignmentIsNone_ShouldRefuse(long bytes, int alignment) =>
        Should.Throw<ArgumentOutOfRangeException>(() => FortranHeap.Native.Rent(bytes, alignment));

    [Fact]
    public void Rent_WhenNoBytesAreWanted_ShouldStillGiveABlock()
    {
        // Act
        using var sut = FortranHeap.Native.Rent(0);

        // Assert
        sut.Length.ShouldBe(0);
        ((nint)sut.Address).ShouldNotBe(0);
    }

    // A heap that keeps what is given back until it is told to let go, so
    // that a test can look at what a freed block still holds.
    private sealed class KeepingHeap : FortranHeap
    {
        private readonly List<(nint Block, nuint Bytes)> _freed = [];

        public byte* LastFreed => (byte*)_freed[^1].Block;

        public override void* Allocate(nuint bytes, nuint alignment, bool zeroed) => Native.Allocate(bytes, alignment, zeroed);

        public override void Free(void* block, nuint bytes) => _freed.Add(((nint)block, bytes));

        public void Release()
        {
            foreach (var (block, bytes) in _freed)
            {
                Native.Free((void*)block, bytes);
            }

            _freed.Clear();
        }
    }
}
