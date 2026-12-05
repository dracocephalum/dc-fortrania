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
        using var sut = heap.Rent(FortranHeapUsage.Files, 100, alignment: 4096, zeroed: true);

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
        var sut = heap.Rent(FortranHeapUsage.Files, 16);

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
        var sut = heap.Rent(FortranHeapUsage.Files, 8);
        sut.Address[3] = 42;

        // Act
        sut.Dispose();
        var left = heap.LastFreed[3];
        var clearing = heap.Rent(FortranHeapUsage.Files, 8);
        clearing.ClearsOnDispose = true;
        clearing.Address[3] = 42;
        clearing.Dispose();

        // Assert
        (left, heap.LastFreed[3]).ShouldBe(((byte)42, (byte)0));
        heap.Release();
    }

    [Fact]
    public void Resize_WhenABlockIsMadeLonger_ShouldKeepWhatItHeldAndGoBackWithItsNewLength()
    {
        // Arrange: a heap put around the system's sees a block made longer
        // as one taken and one given back.
        var heap = new CountingHeap();
        var sut = heap.Rent(FortranHeapUsage.Files, 8, alignment: 64);
        sut.Address[7] = 42;

        // Act
        sut.Resize(100_000);
        var kept = sut.Address[7];
        sut.Address[99_999] = 1;
        var moved = (heap.Allocated, heap.Freed);
        sut.Dispose();

        // Assert
        (sut.Length, sut.Alignment, kept).ShouldBe((100_000L, 64, (byte)42));
        moved.ShouldBe((2, 1));
        (heap.Allocated, heap.Freed).ShouldBe((2, 2));
        (heap.Inner, heap.IsManaged).ShouldBe((FortranHeap.Native, false));
        Should.Throw<ObjectDisposedException>(() => sut.Resize(8));
    }

    [Fact]
    public void Resize_WhenTheHeapIsTheSystems_ShouldKeepWhatTheBlockHeld()
    {
        // Arrange
        using var sut = FortranHeap.Native.Rent(FortranHeapUsage.Files, 16);
        new Span<byte>(sut.Address, 16).Fill(7);

        // Act
        sut.Resize(1 << 20);
        sut.Resize(4);

        // Assert
        sut.Length.ShouldBe(4);
        new ReadOnlySpan<byte>(sut.Address, 4).ToArray().ShouldBe([7, 7, 7, 7]);
        Should.Throw<ArgumentOutOfRangeException>(() => sut.Resize(-1));
    }

    [Theory]
    [InlineData(-1, 16)]
    [InlineData(8, 0)]
    [InlineData(8, 24)]
    public void Rent_WhenTheLengthOrTheAlignmentIsNone_ShouldRefuse(long bytes, int alignment) =>
        Should.Throw<ArgumentOutOfRangeException>(() => FortranHeap.Native.Rent(FortranHeapUsage.Files, bytes, alignment));

    [Fact]
    public void Rent_WhenNoBytesAreWanted_ShouldStillGiveABlock()
    {
        // Act
        using var sut = FortranHeap.Native.Rent(FortranHeapUsage.Files, 0);

        // Assert
        sut.Length.ShouldBe(0);
        ((nint)sut.Address).ShouldNotBe(0);
    }

    // A heap that keeps what is given back until it is told to let go, so
    // that a test can look at what a freed block still holds.
    private sealed class KeepingHeap : DelegatingFortranHeap
    {
        private readonly List<(nint Block, nuint Bytes)> _freed = [];

        public KeepingHeap()
            : base(Native)
        {
        }

        public byte* LastFreed => (byte*)_freed[^1].Block;

        protected internal override void Free(FortranHeapUsage usage, void* block, nuint bytes) => _freed.Add(((nint)block, bytes));

        public void Release()
        {
            foreach (var (block, bytes) in _freed)
            {
                base.Free(FortranHeapUsage.Files, (void*)block, bytes);
            }

            _freed.Clear();
        }
    }
}
