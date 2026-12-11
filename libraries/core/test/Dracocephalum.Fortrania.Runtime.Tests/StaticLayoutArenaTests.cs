using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class StaticLayoutArenaTests
{
    [Fact]
    public void Register_WhenTheContextChoosesNothing_ShouldKeepAProjectOnTheStackUnlessItWasTranslatedForTheArena()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;

        // Act
        var both = sut.Register("Both", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var stack = sut.Register("Stack", 100, 100, [], LocalBufferPlacement.Stack, hasLargeBuffers: false);
        var arena = sut.Register("Arena", 100, 100, [], LocalBufferPlacement.Arena, hasLargeBuffers: false);
        var idle = arena.CurrentSource;
        sut.Push();

        // Assert
        both.CurrentSource.ShouldBe(BufferSource.Stack);
        ((nint)both.Start).ShouldBe(0);
        stack.CurrentSource.ShouldBe(BufferSource.Stack);
        idle.ShouldBe(BufferSource.None);
        arena.CurrentSource.ShouldBe(BufferSource.Arena);
        ((nint)arena.Start).ShouldNotBe(0);
        sut.Bytes.ShouldBe(100);
    }

    [Fact]
    public void Register_WhenAProjectOfABalancedContextHasLargeBuffers_ShouldGiveItARegionWhileNoCopyIsOpenAndAnotherInEachCopyOpened()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;

        // Act
        var region = sut.Register("Library", 6000, 6000, [], LocalBufferPlacement.Balanced, hasLargeBuffers: true);
        var idle = (nint)region.Start;
        new Span<byte>(region.Start, 6000).Fill(7);
        sut.Push();
        var opened = (nint)region.Start;
        var source = region.CurrentSource;
        sut.Pop();

        // Assert: the stack for what the context places, and memory of
        // the arena's for the rest, the outermost call's apart from that
        // of a call through a procedure argument.
        source.ShouldBe(BufferSource.Stack);
        region.LargeSource.ShouldBe(BufferSource.Arena);
        sut.Bytes.ShouldBe(6000);
        idle.ShouldNotBe(0);
        opened.ShouldNotBe(0);
        opened.ShouldNotBe(idle);
        ((nint)region.Start).ShouldBe(idle);
        region.Start[5999].ShouldBe((byte)7);
    }

    [Fact]
    public void Register_WhenALibraryOfAProjectOfABalancedContextIsTheFirstWithLargeBuffers_ShouldGiveTheProjectItsRegionThen()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var first = sut.Register("Library", 6000, 6000, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var before = (sut.Bytes, (nint)first.Start);

        // Act
        var second = sut.Register("Library", 6000, 6000, [], LocalBufferPlacement.Balanced, hasLargeBuffers: true);

        // Assert
        before.ShouldBe((0, 0));
        second.ShouldBeSameAs(first);
        sut.Bytes.ShouldBe(6000);
        ((nint)first.Start).ShouldNotBe(0);
    }

    [Fact]
    public void Register_WhenTheContextChoosesTheStack_ShouldKeepAProjectWithLargeBuffersOutOfTheArena()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Stack }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;

        // Act
        var region = sut.Register("Library", 6000, 6000, [], LocalBufferPlacement.Balanced, hasLargeBuffers: true);
        sut.Push();

        // Assert
        region.CurrentSource.ShouldBe(BufferSource.Stack);
        region.LargeSource.ShouldBe(BufferSource.Stack);
        ((nint)region.Start).ShouldBe(0);
        sut.Bytes.ShouldBe(0);
    }

    [Fact]
    public void Push_WhenTheContextChoosesTheArena_ShouldGiveAProjectARegionItCanWriteAllOf()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var region = context.StaticLayoutArena.Register("Library", 4096, 4096, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        // Act
        context.StaticLayoutArena.Push();

        // Assert
        region.CurrentSource.ShouldBe(BufferSource.Arena);
        new Span<byte>(region.Start, 4096).Fill(7);
        region.Start[4095].ShouldBe((byte)7);
        ((nint)region.Start % 64).ShouldBe(0);
    }

    [Fact]
    public void Register_WhenAskedAgainForAProject_ShouldGiveTheSameRegion()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var first = context.StaticLayoutArena.Register("Library", 64, 64, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        // Act
        var second = context.StaticLayoutArena.Register("Library", 64, 64, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        // Assert
        second.ShouldBeSameAs(first);
    }

    [Theory]
    [InlineData(LocalBufferPlacement.Stack, LocalBufferPlacement.Arena, "stack", "arena")]
    [InlineData(LocalBufferPlacement.Arena, LocalBufferPlacement.Stack, "arena", "stack")]
    public void Register_WhenTheProjectWasTranslatedForTheOtherPlaceAlone_ShouldRefuseAndSayBoth(
        LocalBufferPlacement chosen,
        LocalBufferPlacement translatedFor,
        string chosenName,
        string translatedName)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = chosen }, FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var thrown = Should.Throw<InvalidOperationException>(() => context.StaticLayoutArena.Register("Library", 64, 64, [], translatedFor, hasLargeBuffers: false));

        // Assert
        thrown.Message.ShouldBe($"The context keeps local buffers in the {chosenName}, and Library was translated for the {translatedName} alone.");
    }

    [Fact]
    public void Register_WhenAProjectRefersToAnother_ShouldPutTheOthersRegionAfterItsOwnWhicheverIsMadeFirst()
    {
        // Arrange: the library is made first and alone, as when a host
        // calls it before the program that also calls it is made.
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var library = sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Bytes.ShouldBe(300);

        // Act
        var program = sut.Register("Program", 100, 400, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();

        // Assert
        sut.Bytes.ShouldBe(400);
        (library.Start - program.Start).ShouldBe(100);
    }

    [Fact]
    public void Register_WhenTheProgramIsMadeFirst_ShouldHaveRoomForWhatItReachesBeforeThatIsMade()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var program = sut.Register("Program", 100, 400, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();
        var before = (nint)program.Start;

        // Act: the library is made on the first call into it, while the
        // program's own procedures hold addresses into the copy open.
        var library = sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        // Assert: nothing moved, nothing was replaced.
        sut.Bytes.ShouldBe(400);
        ((nint)program.Start).ShouldBe(before);
        (library.Start - program.Start).ShouldBe(100);
        sut.RetiredCount.ShouldBe(0);
    }

    [Fact]
    public void Register_WhenAnotherLibraryOfAProjectAsksForMore_ShouldGrowTheRegionAndMoveWhatLiesAfterIt()
    {
        // Arrange: one library of the program made, which needs little of
        // its region, and the library the program calls into after it.
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var program = sut.Register("Program", 50, 350, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var library = sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Bytes.ShouldBe(350);

        // Act: another library of the program, which needs more.
        var again = sut.Register("Program", 120, 420, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var grown = sut.Bytes;
        var smaller = sut.Register("Program", 10, 310, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();

        // Assert: one region, as large as the most asked for.
        again.ShouldBeSameAs(program);
        smaller.ShouldBeSameAs(program);
        grown.ShouldBe(420);
        sut.Bytes.ShouldBe(420);
        (library.Start - program.Start).ShouldBe(120);
    }

    [Fact]
    public void Register_WhenTheArenaMustGrowWhileACopyIsOpen_ShouldKeepTheOldCopyUntilItIsClosed()
    {
        // Arrange: a procedure running in the open copy, holding its address.
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var region = sut.Register("Library", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();
        var held = region.Start;
        new Span<byte>(held, 100).Fill(5);

        // Act: a library that needs more, made by code the translation did
        // not see while the procedure runs.
        sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var kept = sut.RetiredCount;
        var fresh = (nint)region.Start;
        new Span<byte>(region.Start, 300).Fill(9);
        sut.Pop();

        // Assert: what the running procedure holds was left alone, and freed
        // only once the copy it was in was closed.
        kept.ShouldBe(1);
        fresh.ShouldNotBe((nint)held);
        sut.Bytes.ShouldBe(300);
        sut.RetiredCount.ShouldBe(0);
        region.CurrentSource.ShouldBe(BufferSource.None);
    }

    [Fact]
    public void Register_WhenTheArenaMustGrowInACallbackLevel_ShouldReplaceEveryOpenCopyEachWhenItsDepthIsOpenAgain()
    {
        // Arrange: a call from outside, and a callback inside it.
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var region = sut.Register("Library", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();
        var outer = (nint)region.Start;
        new Span<byte>(region.Start, 100).Fill(1);
        sut.Push();

        // Act: the arena grows in the callback, which closes, and then the
        // call from outside goes on.
        sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var keptInCallback = sut.RetiredCount;
        new Span<byte>(region.Start, 300).Fill(2);
        sut.Pop();
        var keptAfterCallback = sut.RetiredCount;
        var outerAgain = (nint)region.Start;
        new Span<byte>(region.Start, 300).Fill(3);
        sut.Pop();

        // Assert: both copies replaced; the callback's freed when it closed,
        // the outer one's when the call from outside did; the outer call
        // given a copy of the new size when it went on.
        keptInCallback.ShouldBe(2);
        keptAfterCallback.ShouldBe(1);
        outerAgain.ShouldNotBe(outer);
        sut.RetiredCount.ShouldBe(0);
        sut.Depth.ShouldBe(0);
    }

    [Fact]
    public void Register_WhenTheArenaGrowsWhileNothingRuns_ShouldFreeTheCopiesMadeBeforeAndKeepNone()
    {
        // Arrange: copies made for two depths, and closed.
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var region = sut.Register("Library", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();
        sut.Push();
        sut.Pop();
        sut.Pop();

        // Act
        sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();

        // Assert
        sut.RetiredCount.ShouldBe(0);
        new Span<byte>(region.Start, 300).Fill(4);
        region.Start[299].ShouldBe((byte)4);
    }

    [Fact]
    public void Push_WhenAProcedureIsCalledThroughAnArgument_ShouldMoveEveryRegionToACopyOfItsOwnAndPopMoveThemBack()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        var program = sut.Register("Program", 100, 400, ["Library"], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        var library = sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.Push();
        var outer = ((nint)program.Start, (nint)library.Start);
        new Span<byte>(library.Start, 300).Fill(1);

        // Act
        sut.Push();
        var inner = ((nint)program.Start, (nint)library.Start);
        new Span<byte>(library.Start, 300).Fill(2);
        sut.Push();
        var innermost = (nint)program.Start;
        sut.Pop();
        var again = ((nint)program.Start, (nint)library.Start);
        sut.Pop();

        // Assert
        inner.ShouldNotBe(outer);
        (inner.Item2 - inner.Item1).ShouldBe(100);
        innermost.ShouldNotBe(inner.Item1);
        again.ShouldBe(inner);
        ((nint)program.Start, (nint)library.Start).ShouldBe(outer);
        sut.Depth.ShouldBe(1);

        // What the outer chain wrote is as it left it.
        new ReadOnlySpan<byte>(library.Start, 300).IndexOfAnyExcept((byte)1).ShouldBe(-1);
    }

    [Fact]
    public void Pop_WhenTheCallEndsByAnException_ShouldStillCloseTheCopyAndFreeWhatItKept()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        sut.Register("Library", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);

        // Act: as the method that opens a copy for a call from outside does.
        Should.Throw<InvalidOperationException>(() =>
        {
            sut.Push();
            try
            {
                sut.Register("Library", 300, 300, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
                throw new InvalidOperationException("STOP");
            }
            finally
            {
                sut.Pop();
            }
        });

        // Assert
        sut.Depth.ShouldBe(0);
        sut.RetiredCount.ShouldBe(0);
    }

    [Fact]
    public void Pop_WhenNoCopyIsOpen_ShouldRefuse()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act & Assert
        Should.Throw<InvalidOperationException>(context.StaticLayoutArena.Pop).Message.ShouldBe("No copy of the arena is open to close.");
    }

    [Fact]
    public void Push_WhenMoreCallbacksRunInsideOneAnotherThanTheHostAllows_ShouldRefuse()
    {
        // Arrange: the call from outside, and two callbacks inside it.
        using var context = new FortranContext(new FortranContextOptions { CallbackDepth = 2 }, FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;
        sut.Push();
        sut.Push();
        sut.Push();

        // Act
        var thrown = Should.Throw<FortranCallbackDepthException>(sut.Push);

        // Assert
        thrown.Message.ShouldStartWith("More than 2 calls through a procedure argument are running, one inside another.");
        sut.Depth.ShouldBe(3);
    }

    [Fact]
    public void CallbackDepth_WhenAHostLeavesItAlone_ShouldBeSixteen()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var sut = context.StaticLayoutArena;

        // Act: the call from outside, and sixteen callbacks inside it.
        for (var depth = 0; depth < 17; depth++)
        {
            sut.Push();
        }

        // Assert
        sut.Depth.ShouldBe(17);
        Should.Throw<FortranCallbackDepthException>(sut.Push);
    }
}
