using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class DynamicLayoutArenaTests
{
    [Fact]
    public void Take_WhenNoFrameWasEverTaken_ShouldHoldNothingUntilTheFirst()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act & Assert
        arena.IsEmpty.ShouldBeTrue();
        arena.HeldBytes.ShouldBe(0);
        context.Heap.GetBytes(FortranHeapUsage.CallFrames).ShouldBe(0);

        var frame = arena.Take(100);

        ((nint)frame % 64).ShouldBe(0);
        arena.IsEmpty.ShouldBeFalse();
        arena.HeldBytes.ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
        context.Heap.GetBytes(FortranHeapUsage.CallFrames).ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
    }

    [Fact]
    public void Take_WhenACallReturnsAndAnotherAsksForMore_ShouldGiveTheSameMemoryAgain()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act: a call of 4 KB that returns, and then one of 5 KB.
        var mark = arena.GetMark();
        var first = arena.Take(4096);
        arena.Release(mark);
        var second = arena.Take(5120);

        // Assert
        ((nint)second).ShouldBe((nint)first);
        arena.ChunkCount.ShouldBe(1);
    }

    [Fact]
    public void Take_WhenACallIsStillRunning_ShouldPutTheNextFrameAfterItsOwn()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act
        var outer = arena.Take(4096);
        var mark = arena.GetMark();
        var inner = arena.Take(5120);
        arena.Release(mark);
        var again = arena.Take(100);

        // Assert
        (inner - outer).ShouldBe(4096);
        ((nint)again).ShouldBe((nint)inner);
    }

    [Fact]
    public void Take_WhenAFrameDoesNotFitWhatIsLeft_ShouldBeginAChunkTwiceTheOneBefore()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act: the first chunk is filled but for a little, three times over.
        arena.Take(DynamicLayoutArena.SmallestChunkBytes - 100);
        arena.Take(1000);
        var afterTwo = arena.HeldBytes;
        arena.Take(2 * DynamicLayoutArena.SmallestChunkBytes);
        var afterThree = arena.HeldBytes;

        // Assert
        afterTwo.ShouldBe(3L * DynamicLayoutArena.SmallestChunkBytes);
        afterThree.ShouldBe(7L * DynamicLayoutArena.SmallestChunkBytes);
        arena.ChunkCount.ShouldBe(3);
    }

    [Theory]
    [InlineData(DynamicLayoutArena.LargestChunkBytes, DynamicLayoutArena.LargestChunkBytes)]
    [InlineData(DynamicLayoutArena.LargestChunkBytes + 1, DynamicLayoutArena.LargestChunkBytes + 64)]
    [InlineData(20_000_000, 20_000_000)]
    [InlineData(200_000, 262_144)]
    public void Take_WhenTheFirstFrameIsLarge_ShouldMakeAChunkOfAPowerOfTwoOrOfTheFramesOwnSize(int bytes, int expected)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act
        var frame = arena.Take(bytes);
        frame[0] = 1;
        frame[bytes - 1] = 2;

        // Assert: a frame larger than chunks are is not made twice its size.
        arena.HeldBytes.ShouldBe(expected);
    }

    [Fact]
    public void Release_WhenChunksAreLeftEmpty_ShouldGiveThemBackButForOneAndAllButTheFirstWhenNoFrameIsLeft()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        var empty = arena.GetMark();
        arena.Take(DynamicLayoutArena.SmallestChunkBytes);
        var inFirst = arena.GetMark();
        arena.Take(2 * DynamicLayoutArena.SmallestChunkBytes);
        var inSecond = arena.GetMark();
        arena.Take(4 * DynamicLayoutArena.SmallestChunkBytes);
        arena.Take(8 * DynamicLayoutArena.SmallestChunkBytes);
        arena.ChunkCount.ShouldBe(4);

        // Act & Assert: the chunk above the one gone back to is kept.
        arena.Release(inSecond);
        arena.ChunkCount.ShouldBe(3);
        arena.Release(inFirst);
        arena.ChunkCount.ShouldBe(2);

        // The chunk kept is used again, and not another made.
        arena.Take(2 * DynamicLayoutArena.SmallestChunkBytes);
        arena.ChunkCount.ShouldBe(2);

        arena.Release(empty);
        arena.IsEmpty.ShouldBeTrue();
        arena.ChunkCount.ShouldBe(1);
        arena.HeldBytes.ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
        context.Heap.GetBytes(FortranHeapUsage.CallFrames).ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
    }

    [Fact]
    public void Release_WhenTheOnlyChunkWasMadeForOneLargeFrame_ShouldKeepNothing()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        var empty = arena.GetMark();
        arena.Take(20_000_000);

        // Act
        arena.Release(empty);

        // Assert
        arena.HeldBytes.ShouldBe(0);
        arena.Take(100);
        arena.HeldBytes.ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
    }

    [Fact]
    public void Take_WhenALargeFrameIsTakenAgainInsideOneCall_ShouldUseTheChunkKeptForIt()
    {
        // Arrange: a routine of 20 MB called in a loop by one that is running.
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        arena.Take(1000);
        var mark = arena.GetMark();
        var first = arena.Take(20_000_000);
        arena.Release(mark);

        // Act
        var second = arena.Take(20_000_000);

        // Assert
        ((nint)second).ShouldBe((nint)first);
        arena.ChunkCount.ShouldBe(2);
    }

    [Theory]
    [InlineData(1, DynamicLayoutArena.SmallestChunkBytes)]
    [InlineData(100_000, 131_072)]
    [InlineData(384_000, 524_288)]
    [InlineData(50_000_000, DynamicLayoutArena.LargestChunkBytes)]
    public void Hold_WhenALibrarySaysWhatItsCallsNeed_ShouldMakeTheFirstChunkThatLargeAndKeepIt(long said, int expected)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act: nothing is taken for what is said, only for a frame.
        arena.Hold(said);
        var before = arena.HeldBytes;
        var empty = arena.GetMark();
        arena.Take(100);
        arena.Release(empty);

        // Assert
        before.ShouldBe(0);
        arena.HeldWhenEmptyBytes.ShouldBe(expected);
        arena.HeldBytes.ShouldBe(expected);
    }

    [Fact]
    public void Hold_WhenALibraryThatNeedsMoreJoinsOne_ShouldGiveTheSmallerFirstChunkBackWhenItIsEmptyAndNeverLowerWhatIsKept()
    {
        // Arrange: a first library, and a call of it that is running when
        // the second is made.
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        var empty = arena.GetMark();
        var frame = arena.Take(1000);
        frame[0] = 7;

        // Act
        arena.Hold(300_000);
        arena.Hold(10);
        var whileRunning = arena.HeldBytes;
        var stillThere = frame[0];
        arena.Release(empty);
        var whenEmpty = arena.HeldBytes;
        arena.Take(1000);

        // Assert: the chunk a call is in is never taken from under it.
        whileRunning.ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
        stillThere.ShouldBe((byte)7);
        whenEmpty.ShouldBe(0);
        arena.HeldBytes.ShouldBe(524_288);
        arena.HeldWhenEmptyBytes.ShouldBe(524_288);
    }

    [Theory]
    [InlineData(new long[] { 512, 1024, 1024, 4096, 5120, 7168, 20_000_000 }, DynamicLayoutArena.SmallestChunkBytes)]
    [InlineData(new long[] { 30_000, 30_000, 30_000, 30_000, 30_000, 30_000, 30_000, 30_000, 30_000, 900_000 }, 131_072)]
    [InlineData(new long[] { 8000 }, DynamicLayoutArena.SmallestChunkBytes)]
    [InlineData(new long[] { 400_000, 320_000, 240_000 }, DynamicLayoutArena.LargestChunkBytes)]
    [InlineData(new long[] { 20_000_000 }, DynamicLayoutArena.SmallestChunkBytes)]
    [InlineData(new long[0], DynamicLayoutArena.SmallestChunkBytes)]
    public void Declare_WhenALibrarySaysTheFramesItsProceduresTake_ShouldKeepRoomForMostOfThemAFewCallsDeep(long[] frames, int expected)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        context.DynamicLayoutArena.Declare(frames);

        // Assert: one procedure that asks for 20 MB among six that ask
        // for a few kilobytes decides nothing.
        context.DynamicLayoutArena.HeldWhenEmptyBytes.ShouldBe(expected);
        context.DynamicLayoutArena.HeldBytes.ShouldBe(0);
    }

    [Fact]
    public void Declare_WhenASecondLibraryJoins_ShouldWorkOutWhatIsKeptFromTheFramesOfBoth()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;

        // Act
        arena.Declare([1000, 2000, 3000]);
        var first = arena.HeldWhenEmptyBytes;
        arena.Declare([200_000, 200_000, 200_000, 200_000, 200_000, 200_000]);

        // Assert
        first.ShouldBe(DynamicLayoutArena.SmallestChunkBytes);
        arena.HeldWhenEmptyBytes.ShouldBe(DynamicLayoutArena.LargestChunkBytes);
    }

    [Fact]
    public void Pop_WhenACopyOfTheOtherArenaIsClosed_ShouldLetGoOfTheFramesTakenWhileItWasOpen()
    {
        // Arrange: a call through a procedure argument, which opens a
        // copy, and frames taken beneath it by calls that a throw ended.
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        arena.Take(1000);
        var before = arena.GetMark();

        // Act
        context.StaticLayoutArena.Push();
        arena.Take(2000);
        arena.Take(300_000);
        context.StaticLayoutArena.Pop();
        var again = arena.Take(10);

        // Assert: the frame of the call around it is left as it was.
        arena.Release(before);
        ((nint)again % 64).ShouldBe(0);
        arena.IsEmpty.ShouldBeFalse();
        arena.ChunkCount.ShouldBeLessThanOrEqualTo(2);
    }

    [Fact]
    public void Clear_WhenFramesWereLeftByACallThatThrew_ShouldLetGoOfAllOfThem()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        arena.Take(DynamicLayoutArena.SmallestChunkBytes);
        arena.Take(DynamicLayoutArena.LargestChunkBytes);
        arena.Take(3_000_000);

        // Act
        arena.Clear();

        // Assert
        arena.IsEmpty.ShouldBeTrue();
        arena.ChunkCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void Take_WhenAskedForLessThanNothing_ShouldThrow(long bytes)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        context.DynamicLayoutArena.Take(100);

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => context.DynamicLayoutArena.Take(bytes));
    }

    [Fact]
    public void Take_WhenTheContextIsDisposed_ShouldThrow()
    {
        // Arrange
        var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        arena.Take(100);
        context.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => arena.Take(DynamicLayoutArena.LargestChunkBytes));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TakeAndRelease_WhenCallsOfEverySizeBeginAndEndInAnyOrderCallsCan_ShouldNeverGiveTwoRunningCallsTheSameBytes(int seed)
    {
        // Arrange: calls nested as calls are, each writing a number of its
        // own over its whole frame as it begins and finding it there as it
        // ends. A call ends alone, or with every call inside it at once, as
        // one that threw does. Sizes are a few bytes, most of a chunk, and
        // more than the largest chunk.
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var arena = context.DynamicLayoutArena;
        var random = new Random(seed);
        var running = new Stack<(FrameMark Mark, nint Frame, int Bytes, byte Stamp)>();
        var most = 0L;
        byte stamp = 0;

        // Act
        for (var step = 0; step < 4000; step++)
        {
            var begins = running.Count == 0 || (running.Count < 60 && random.Next(100) < 55);
            if (begins)
            {
                var bytes = random.Next(100) switch
                {
                    < 70 => random.Next(1, 9000),
                    < 92 => random.Next(30_000, 400_000),
                    < 98 => random.Next(900_000, 1_100_000),
                    _ => random.Next(2_000_000, 5_000_000),
                };
                var mark = arena.GetMark();
                var frame = arena.Take(bytes);
                new Span<byte>(frame, bytes).Fill(++stamp);
                running.Push((mark, (nint)frame, bytes, stamp));
                most = Math.Max(most, arena.HeldBytes);
                continue;
            }

            // Every call still running holds what it wrote.
            if (step % 50 == 0)
            {
                foreach (var call in running)
                {
                    new Span<byte>((byte*)call.Frame, call.Bytes).ContainsAnyExcept(call.Stamp).ShouldBeFalse();
                }
            }

            var ended = running.Pop();
            new Span<byte>((byte*)ended.Frame, ended.Bytes).ContainsAnyExcept(ended.Stamp).ShouldBeFalse();
            for (var unwound = random.Next(100) < 10 ? random.Next(running.Count + 1) : 0; unwound > 0; unwound--)
            {
                ended = running.Pop();
            }

            arena.Release(ended.Mark);
            arena.ChunkCount.ShouldBeLessThanOrEqualTo(ended.Mark.Chunk + 2);
        }

        while (running.TryPop(out var last))
        {
            arena.Release(last.Mark);
        }

        // Assert
        most.ShouldBeGreaterThan(DynamicLayoutArena.LargestChunkBytes);
        arena.IsEmpty.ShouldBeTrue();
        arena.ChunkCount.ShouldBeLessThanOrEqualTo(1);
        arena.HeldBytes.ShouldBeLessThanOrEqualTo(DynamicLayoutArena.LargestChunkBytes);
        context.Heap.GetBytes(FortranHeapUsage.CallFrames).ShouldBe(arena.HeldBytes);
    }
}
