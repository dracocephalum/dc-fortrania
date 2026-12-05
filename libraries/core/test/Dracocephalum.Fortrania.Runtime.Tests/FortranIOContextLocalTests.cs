using System.Runtime.CompilerServices;
using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A context's own <see cref="FortranIO"/>, asked before the shared one:
/// what it takes and leaves, the unit that keeps the one that opened its
/// file, and one that is the own of several contexts, moved between them
/// or used by two at once.
/// </summary>
public class FortranIOContextLocalTests
{
    private static readonly FortranIOOptions WithoutDefault = new() { Rules = [new FortranFileRule { Path = "*.in", Provider = nameof(MemoryFileProvider) }] };

    [Fact]
    public unsafe void Local_WhenItHasADefaultProvider_ShouldTakeEveryFileAndLeaveTheSharedOneUnasked()
    {
        // Arrange
        var shared = new MemoryFileProvider(FortranHeap.Native);
        shared.Mount("table.dat", Records(1, 1000));
        shared.Mount("other.dat", Records(1, 1000));
        var own = new MemoryFileProvider(FortranHeap.Native);
        own.Mount("table.dat", Records(1, 5000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [shared]);
        using var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [own]);
        using var io = new FortranIOContext(sharedIO) { Local = local };
        long mine = 0, theirs = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 11, 1, &mine).ShouldBe(0);
        var other = io.Open(Caller, 12, file: "other.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);
        io.Local = null;
        io.Open(Caller, 13, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 13, 1, &theirs).ShouldBe(0);

        // Assert: a file the shared one has is not found through one that
        // takes every file.
        (mine, other, theirs).ShouldBe((5000L, 2, 1000L));
    }

    [Fact]
    public unsafe void Local_WhenItHasNoDefaultProvider_ShouldTakeWhatItsRulesTakeAndLeaveTheRest()
    {
        // Arrange
        var shared = new MemoryFileProvider(FortranHeap.Native);
        shared.Mount("a.in", Records(1, 1000));
        shared.Mount("c.in", Records(1, 1000));
        shared.Mount("b.dat", Records(1, 2000));
        var own = new MemoryFileProvider(FortranHeap.Native);
        own.Mount("a.in", Records(1, 5000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [shared]);
        using var local = TestFortran.CreateIO(WithoutDefault, providers: [own]);
        using var io = new FortranIOContext(sharedIO) { Local = local };
        long mine = 0, theirs = 0;
        int ownExists, sharedExists;

        // Act
        io.Open(Caller, 11, file: "a.in"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 11, 1, &mine).ShouldBe(0);
        io.Open(Caller, 12, file: "b.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 12, 1, &theirs).ShouldBe(0);
        io.InquireFile(Caller, "c.in"u8, exist: &ownExists).ShouldBe(0);
        io.InquireFile(Caller, "b.dat"u8, exist: &sharedExists).ShouldBe(0);

        // Assert: what a rule of its own takes is its own to answer for,
        // whatever the shared one has.
        (mine, theirs, ownExists, sharedExists).ShouldBe((5000L, 2000L, 0, 1));
    }

    [Fact]
    public void Local_WhenARuleTakesOnlyTheStreamsMounted_ShouldStandInForRegisteringThem()
    {
        // Arrange: what Register does, through a FortranIO of its own.
        var shared = new MemoryFileProvider(FortranHeap.Native);
        shared.Mount("input.txt", "SHARED\n"u8.ToArray());
        var streams = new StreamFileProvider();
        streams.Mount("input.txt", new MemoryStream("LOCAL\n"u8.ToArray()));
        var options = new FortranIOOptions
        {
            Rules = [new FortranFileRule { Condition = "Mounted", Provider = nameof(StreamFileProvider) }],
        };
        var conditions = new Dictionary<string, FortranFileRequestPredicate> { ["Mounted"] = (in FortranFileRequest request) => streams.Exists(in request) };
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [shared]);
        using var local = TestFortran.CreateIO(options, providers: [streams], ruleConditions: conditions);
        using var io = new FortranIOContext(sharedIO) { Local = local };

        // Act
        io.Open(Caller, 11, file: "input.txt"u8).ShouldBe(0);
        var mounted = ReadLine(io, 11);
        io.Close(Caller, 11).ShouldBe(0);
        streams.Unmount("input.txt");
        io.Open(Caller, 11, file: "input.txt"u8).ShouldBe(0);
        var unmounted = ReadLine(io, 11);

        // Assert
        (mounted, unmounted).ShouldBe(("LOCAL", "SHARED"));
    }

    [Fact]
    public unsafe void Local_WhenChangedOrClearedWhileAUnitIsOpen_ShouldLeaveTheUnitWithTheOneThatOpenedIt()
    {
        // Arrange: a file of one name in both.
        var shared = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(shared, "table.dat", Records(1, 1000));
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "table.dat", Records(1, 5000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [shared]);
        using var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [own]);
        using var another = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var io = new FortranIOContext(sharedIO) { Local = local };
        long read = 0, written = 7;

        // Act: opened through its own, which is then set to another and
        // to none, and closed so as to delete.
        io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        io.Local = another;
        Write(io, 11, 2, &written).ShouldBe(0);
        io.Local = null;
        Read(io, 11, 1, &read).ShouldBe(0);
        io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        read.ShouldBe(5000L);
        own.Exists(Request("table.dat")).ShouldBeFalse();
        shared.TryGetContents("table.dat", out var left).ShouldBeTrue();
        left.ShouldBe(Records(1, 1000));
    }

    [Fact]
    public void Local_WhenItIsTheOwnOfTwoContextsAndMovedBetweenThem_ShouldCountEachContextsUnitsInIt()
    {
        // Arrange
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "table.dat", Records(1, 1000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [own]);
        var first = new FortranIOContext(sharedIO) { Local = local };
        using var second = new FortranIOContext(sharedIO) { Local = local };

        // Act: both open the file through it, then the first gives it up
        // and the second takes another meanwhile.
        first.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        second.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        var both = local.FileEntries.Single().UnitCount;
        first.Local = null;
        second.Local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        second.Close(Caller, 11).ShouldBe(0);
        var one = local.FileEntries.Single().UnitCount;
        first.Dispose();
        var none = local.FileEntries.Count;

        // Assert: none of it was counted in the shared one.
        (both, one, none, sharedIO.FileEntries.Count).ShouldBe((2, 1, 0, 0));
        ((FortranIO)second.Local).Dispose();
    }

    [Fact]
    public void Local_WhenItSaysNobodyElseMayHaveAFile_ShouldRefuseAnotherContextOfItAndNoneOfTheShared()
    {
        // Arrange
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "ledger.dat", Records(1, 1000));
        var shared = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(shared, "ledger.dat", Records(1, 1000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [shared]);
        using var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Share = FortranFileShare.None }, providers: [own]);
        using var first = new FortranIOContext(sharedIO) { Local = local };
        using var second = new FortranIOContext(sharedIO) { Local = local };
        using var third = new FortranIOContext(sharedIO);

        // Act
        var firstOpen = first.Open(Caller, 11, file: "ledger.dat"u8);
        var secondOpen = second.Open(Caller, 11, file: "ledger.dat"u8);
        var thirdOpen = third.Open(Caller, 11, file: "ledger.dat"u8);

        // Assert
        (firstOpen, secondOpen, thirdOpen).ShouldBe((0, 13, 0));
    }

    [Fact]
    public async Task Local_WhenTwoContextsUseOneAtOnce_ShouldOpenReadAndCloseWithoutAMiss()
    {
        // Arrange: one held in memory, so that both have one copy.
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "table.dat", Records(64, 1000));
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read };
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var local = TestFortran.CreateIO(options, providers: [own]);
        var token = TestContext.Current.CancellationToken;

        // Act
        var runs = await Task.WhenAll(
            Task.Factory.StartNew(() => OpenReadAndClose(sharedIO, local, 300), token, TaskCreationOptions.LongRunning, TaskScheduler.Default),
            Task.Factory.StartNew(() => OpenReadAndClose(sharedIO, local, 300), token, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        // Assert
        runs.ShouldBe([0, 0]);
        local.FileEntries.Count.ShouldBe(0);
    }

    [Fact]
    public void Local_WhenEachCallIsGivenOneOfItsOwn_ShouldKeepNoneOfThoseItIsDoneWith()
    {
        // Arrange
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var io = new FortranIOContext(sharedIO);

        // Act: twenty calls, each through a FortranIO of its own that is
        // disposed after it, and one more, which lets go of those before.
        var gone = new List<WeakReference>();
        for (var call = 0; call < 20; call++)
        {
            gone.Add(CallThroughOneOfItsOwn(io));
        }

        CallThroughOneOfItsOwn(io);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // Assert
        gone.Count(reference => reference.IsAlive).ShouldBe(0);
    }

    [Fact]
    public void Constructor_WhenProvidersAreGivenAndNoneIsNamedTheDefault_ShouldHaveNoneAndTheOneItMakesOtherwise()
    {
        // Act
        using var given = TestFortran.CreateIO(providers: [new MemoryFileProvider(FortranHeap.Native), new NullFileProvider()]);
        using var made = TestFortran.CreateIO();

        // Assert: which was given first says nothing.
        given.DefaultProvider.ShouldBeNull();
        made.DefaultProvider.ShouldBeOfType<DiskFileProvider>();
        made.Providers.ShouldHaveSingleItem().ShouldBeSameAs(made.DefaultProvider);
    }

    [Fact]
    public void Constructor_WhenARuleNamesNoProviderWhereThereIsNoDefault_ShouldRefuse()
    {
        // Arrange
        var options = new FortranIOOptions { Rules = [new FortranFileRule { Path = "*.in" }] };

        // Act
        var act = () => TestFortran.CreateIO(options, providers: [new MemoryFileProvider(FortranHeap.Native)]);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldStartWith("Rule 1:");
    }

    [Fact]
    public void Open_WhenTheSharedOneHasNoDefaultProvider_ShouldFailWhatNoRuleTakes()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "a.in", [1]);
        MakeFile(memory, "b.dat", [1]);
        using var shared = TestFortran.CreateIO(WithoutDefault, providers: [memory]);
        using var io = new FortranIOContext(shared);

        // Act
        var taken = io.Open(Caller, 11, file: "a.in"u8);
        var left = io.Open(Caller, 12, file: "b.dat"u8);

        // Assert
        (taken, left, shared.DefaultProvider).ShouldBe((0, 2, null));
    }

    [Fact]
    public void Write_WhenAContextHasOneOfItsOwnThatTakesEveryFile_ShouldStillShowTheScreenThroughTheShared()
    {
        // Arrange
        var screen = new StringWriter();
        using var sharedIO = TestFortran.CreateIO(ScreenFileProvider.Options, providers: [new ScreenFileProvider(screen)]);
        using var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(NullFileProvider) }, providers: [new NullFileProvider()]);
        using var io = new FortranIOContext(sharedIO) { Local = local };

        // Act
        WriteLine(io, 6, "SHOWN").ShouldBe(0);

        // Assert
        screen.ToString().TrimEnd().ShouldBe("SHOWN");
    }

    [Fact]
    public unsafe void Read_WhenTheOneThatOpenedTheFileIsDisposedUnderIt_ShouldFailWithAStatusAndStillClose()
    {
        // Arrange: a snapshot, held by the context's own.
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "table.dat", Records(1, 1000));
        using var sharedIO = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read }, providers: [own]);
        using var io = new FortranIOContext(sharedIO) { Local = local };
        long read = 0;
        io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);

        // Act
        local.Dispose();
        var after = Read(io, 11, 1, &read);
        var closed = io.Close(Caller, 11);

        // Assert
        after.ShouldNotBe(0);
        (read, closed).ShouldBe((0L, 0));
    }

    // A call into a program through a FortranIO of the context's own, made
    // for it and disposed after, of which only a weak reference is left.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CallThroughOneOfItsOwn(FortranIOContext io)
    {
        var own = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(own, "table.dat", [1]);
        var local = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [own]);
        io.Local = local;
        io.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        io.Local = null;
        local.Dispose();
        return new WeakReference(local);
    }

    private static unsafe int OpenReadAndClose(FortranIO shared, FortranIO local, int times)
    {
        using var io = new FortranIOContext(shared) { Local = local };
        long value = 0;
        for (var time = 0; time < times; time++)
        {
            if (io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8) != 0
                || Read(io, 11, 1 + (time % 64), &value) != 0
                || value != (1 + (time % 64)) * 1000L
                || io.Close(Caller, 11) != 0)
            {
                return time + 1;
            }
        }

        return 0;
    }

    // Records of 8 bytes, the first holding a number given and each after
    // it so many more.
    private static byte[] Records(int count, long first)
    {
        var bytes = new byte[count * 8];
        for (var record = 0; record < count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(record * 8), first * (record + 1)).ShouldBeTrue();
        }

        return bytes;
    }

    private static unsafe string? ReadLine(FortranIOContext io, int unit)
    {
        byte* text = stackalloc byte[40];
        io.ReadFormatted(Caller, unit, "(A)"u8);
        io.Read(text, 40);
        return io.EndRead() == 0 ? Encoding.ASCII.GetString(text, 40).TrimEnd() : null;
    }

    private static unsafe int WriteLine(FortranIOContext io, int unit, string line)
    {
        var bytes = Encoding.ASCII.GetBytes(line);
        io.WriteFormatted(Caller, unit, "(A)"u8);
        fixed (byte* text = bytes)
        {
            io.Write(text, bytes.Length);
        }

        return io.EndWrite();
    }

    private static unsafe int Read(FortranIOContext io, int unit, int record, long* value)
    {
        io.ReadUnformatted(Caller, unit, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static unsafe int Write(FortranIOContext io, int unit, int record, long* value)
    {
        io.WriteUnformatted(Caller, unit, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
