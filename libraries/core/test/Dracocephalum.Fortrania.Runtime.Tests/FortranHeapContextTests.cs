using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranHeapContextTests
{
    [Fact]
    public void Allocate_WhenPiecesAreSmall_ShouldCarveThemFromOneBlockZeroedAndAligned()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);

        // Act
        var first = sut.Allocate(FortranHeapUsage.SavedState, 24, 8);
        var second = sut.Allocate(FortranHeapUsage.SavedState, 1, 1);
        var third = sut.Allocate(FortranHeapUsage.SavedState, 100, 64);
        var none = sut.Allocate(FortranHeapUsage.SavedState, 0, 16);

        // Assert
        heap.Allocated.ShouldBe(1);
        sut.ReservedBytes.ShouldBe(FortranHeapContext.CarvedBlockBytes);
        sut.GetBytes(FortranHeapUsage.SavedState).ShouldBe(24 + 1 + 100 + 1);
        sut.GetBytes(FortranHeapUsage.LocalBuffers).ShouldBe(0);
        (second - first).ShouldBe(24);
        ((nint)third % 64).ShouldBe(0);
        (third > second).ShouldBeTrue();
        ((nint)none % 16).ShouldBe(0);
        new ReadOnlySpan<byte>(third, 100).ToArray().ShouldAllBe(value => value == 0);
    }

    [Fact]
    public void Allocate_WhenABlockIsFull_ShouldTakeAnotherAndLeaveTheFirstWhereItIs()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);
        var first = sut.Allocate(FortranHeapUsage.SavedState, 8, 8);
        *(long*)first = 42;

        // Act
        for (var index = 0; index < 20; index++)
        {
            sut.Allocate(FortranHeapUsage.SavedState, 8000, 16);
        }

        // Assert
        heap.Allocated.ShouldBe(3);
        sut.ReservedBytes.ShouldBe(3 * FortranHeapContext.CarvedBlockBytes);
        (*(long*)first).ShouldBe(42);
    }

    [Fact]
    public void Allocate_WhenAPieceIsLarge_ShouldGiveItABlockOfItsOwn()
    {
        // Arrange
        var heap = new CountingHeap();
        using var sut = new FortranHeapContext(heap);

        // Act
        var large = sut.Allocate(FortranHeapUsage.SavedState, 100_000, 16);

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
        var block = sut.AllocateBlock(FortranHeapUsage.LocalBuffers, 4096, 64, zeroed: false);
        var held = (sut.ReservedBytes, sut.GetBytes(FortranHeapUsage.LocalBuffers));

        // Act
        sut.FreeBlock(block);

        // Assert
        held.ShouldBe((4096, 4096));
        ((nint)block % 64).ShouldBe(0);
        sut.ReservedBytes.ShouldBe(0);
        sut.GetBytes(FortranHeapUsage.LocalBuffers).ShouldBe(0);
        heap.Freed.ShouldBe(1);
        Should.Throw<ArgumentException>(() => sut.FreeBlock(block));
    }

    [Fact]
    public void Dispose_WhenBlocksAndBlocksAreHeld_ShouldGiveEveryOneBack()
    {
        // Arrange
        var heap = new CountingHeap();
        var sut = new FortranHeapContext(heap);
        sut.Allocate(FortranHeapUsage.SavedState, 8, 8);
        sut.Allocate(FortranHeapUsage.SavedState, 50_000, 8);
        sut.AllocateBlock(FortranHeapUsage.LocalBuffers, 64, 64, zeroed: true);

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        heap.Allocated.ShouldBe(3);
        heap.Freed.ShouldBe(3);
        sut.ReservedBytes.ShouldBe(0);
        Should.Throw<ObjectDisposedException>(() => sut.Allocate(FortranHeapUsage.SavedState, 8, 8));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(128)]
    public void Allocate_WhenTheAlignmentIsNoPowerOfTwoUpToABlocks_ShouldRefuse(int alignment)
    {
        // Arrange
        using var sut = new FortranHeapContext(FortranHeap.Native);

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => sut.Allocate(FortranHeapUsage.SavedState, 8, alignment));
    }

    [Fact]
    public void Heap_WhenAContextIsUsed_ShouldCountWhatItsStateAndItsArenaHoldAndGiveItBack()
    {
        // Arrange
        var heap = new CountingHeap();
        var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, heap, TestFortran.CreateIO());

        // Act
        context.StateMemory.Allocate(40);
        context.StateMemory.Allocate(24);
        context.StaticLayoutArena.Register("Library", 4096, 4096, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        context.StaticLayoutArena.Push();
        var state = context.Heap.GetBytes(FortranHeapUsage.SavedState);
        var buffers = context.Heap.GetBytes(FortranHeapUsage.LocalBuffers);
        var reserved = context.Heap.ReservedBytes;
        context.StaticLayoutArena.Pop();
        context.Dispose();

        // Assert
        state.ShouldBe(64);
        state.ShouldBe(context.StateMemory.Allocated);
        buffers.ShouldBe(4096);
        reserved.ShouldBe(FortranHeapContext.CarvedBlockBytes + 4096);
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
