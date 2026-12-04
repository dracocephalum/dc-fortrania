using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranHeapContextTests
{
    [Fact]
    public void Allocate_WhenPiecesAreSmall_ShouldCarveThemFromOneChunkZeroedAndAligned()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);

        // Act
        var first = sut.Allocate(24, 8, FortranHeapUse.SavedState);
        var second = sut.Allocate(1, 1, FortranHeapUse.SavedState);
        var third = sut.Allocate(100, 64, FortranHeapUse.SavedState);
        var none = sut.Allocate(0, 16, FortranHeapUse.SavedState);

        // Assert
        heap.Allocated.ShouldBe(1);
        sut.ReservedBytes.ShouldBe(FortranHeapContext.ChunkBytes);
        sut.GetBytes(FortranHeapUse.SavedState).ShouldBe(24 + 1 + 100 + 1);
        sut.GetBytes(FortranHeapUse.WorkingBuffers).ShouldBe(0);
        (second - first).ShouldBe(24);
        ((nint)third % 64).ShouldBe(0);
        (third > second).ShouldBeTrue();
        ((nint)none % 16).ShouldBe(0);
        new ReadOnlySpan<byte>(third, 100).ToArray().ShouldAllBe(value => value == 0);
    }

    [Fact]
    public void Allocate_WhenAChunkIsFull_ShouldTakeAnotherAndLeaveTheFirstWhereItIs()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);
        var first = sut.Allocate(8, 8, FortranHeapUse.SavedState);
        *(long*)first = 42;

        // Act
        for (var index = 0; index < 20; index++)
        {
            sut.Allocate(8000, 16, FortranHeapUse.SavedState);
        }

        // Assert
        heap.Allocated.ShouldBe(3);
        sut.ReservedBytes.ShouldBe(3 * FortranHeapContext.ChunkBytes);
        (*(long*)first).ShouldBe(42);
    }

    [Fact]
    public void Allocate_WhenAPieceIsLarge_ShouldGiveItABlockOfItsOwn()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);

        // Act
        var large = sut.Allocate(100_000, 16, FortranHeapUse.SavedState);

        // Assert
        heap.Allocated.ShouldBe(1);
        sut.ReservedBytes.ShouldBe(100_000);
        large[99_999].ShouldBe((byte)0);
    }

    [Fact]
    public void FreeBlock_WhenABlockIsGivenBack_ShouldCountItNoLongerAndRefuseItASecondTime()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);
        var block = sut.AllocateBlock(4096, 64, zeroed: false, FortranHeapUse.WorkingBuffers);
        var held = (sut.ReservedBytes, sut.GetBytes(FortranHeapUse.WorkingBuffers));

        // Act
        sut.FreeBlock(block);

        // Assert
        held.ShouldBe((4096, 4096));
        ((nint)block % 64).ShouldBe(0);
        sut.ReservedBytes.ShouldBe(0);
        sut.GetBytes(FortranHeapUse.WorkingBuffers).ShouldBe(0);
        heap.Freed.ShouldBe(1);
        Should.Throw<ArgumentException>(() => sut.FreeBlock(block));
    }

    [Fact]
    public void Dispose_WhenChunksAndBlocksAreHeld_ShouldGiveEveryOneBack()
    {
        // Arrange
        var heap = new CountingHeap();
        var sut = new FortranHeapContext(heap);
        sut.Allocate(8, 8, FortranHeapUse.SavedState);
        sut.Allocate(50_000, 8, FortranHeapUse.SavedState);
        sut.AllocateBlock(64, 64, zeroed: true, FortranHeapUse.WorkingBuffers);

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        heap.Allocated.ShouldBe(3);
        heap.Freed.ShouldBe(3);
        sut.ReservedBytes.ShouldBe(0);
        Should.Throw<ObjectDisposedException>(() => sut.Allocate(8, 8, FortranHeapUse.SavedState));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(128)]
    public void Allocate_WhenTheAlignmentIsNoPowerOfTwoUpToAChunks_ShouldRefuse(int alignment)
    {
        // Arrange
        using var sut = new FortranHeapContext(FortranHeap.Native);

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => sut.Allocate(8, alignment, FortranHeapUse.SavedState));
    }

    [Fact]
    public void Heap_WhenAContextIsUsed_ShouldCountWhatItsStateAndItsArenaHoldAndGiveItBack()
    {
        // Arrange
        var heap = new CountingHeap();
        var context = new FortranContext(new FortranContextOptions { BufferPlacement = BufferPlacement.Arena }, heap, TestFortran.CreateIO());

        // Act
        context.StateMemory.Allocate(40);
        context.StateMemory.Allocate(24);
        context.Arena.Register("Library", 4096, 4096, [], BufferPlacement.Default);
        context.Arena.Push();
        var state = context.Heap.GetBytes(FortranHeapUse.SavedState);
        var buffers = context.Heap.GetBytes(FortranHeapUse.WorkingBuffers);
        var reserved = context.Heap.ReservedBytes;
        context.Arena.Pop();
        context.Dispose();

        // Assert
        state.ShouldBe(64);
        state.ShouldBe(context.StateMemory.Allocated);
        buffers.ShouldBe(4096);
        reserved.ShouldBe(FortranHeapContext.ChunkBytes + 4096);
        heap.Allocated.ShouldBe(2);
        heap.Freed.ShouldBe(2);
    }

    [Fact]
    public void Heap_WhenTwoContextsAreGivenOne_ShouldServeBoth()
    {
        // Arrange
        var heap = new CountingHeap();
        using var first = new FortranContext(new FortranContextOptions(), heap, TestFortran.CreateIO());
        using var second = new FortranContext(new FortranContextOptions(), heap, TestFortran.CreateIO());

        // Act
        var one = first.StateMemory.Allocate(8);
        var other = second.StateMemory.Allocate(8);

        // Assert
        heap.Allocated.ShouldBe(2);
        (one != other).ShouldBeTrue();
    }
}
