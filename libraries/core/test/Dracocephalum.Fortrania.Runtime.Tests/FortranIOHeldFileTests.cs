using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a <see cref="FortranIO"/> holds of a file, whatever provider gives
/// it: a snapshot written back through the provider, a file kept from
/// changes, one only read, and what it is told it may not do.
/// </summary>
public unsafe class FortranIOHeldFileTests
{
    [Fact]
    public void Snapshot_WhenTheProviderIsNotTheDisks_ShouldBeWrittenBackThroughIt()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "table.bin", Records(2));
        using var heap = new PoisoningHeap();
        using var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, providers: [memory], heap: heap);
        using var io = new FortranIOContext(sut);
        long value = -1, appended = 3000, seen = 0;

        // Act: one record changed and one written past the end, read
        // while open, and closed.
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var held = heap.Live;
        Write(io, 11, 1, &value).ShouldBe(0);
        Write(io, 11, 3, &appended).ShouldBe(0);
        Read(io, 11, 1, &seen).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert: the snapshot came from the heap, and is gone with the
        // unit; the provider's file has what was written.
        (held > 0, heap.Live, seen).ShouldBe((true, 0, -1L));
        memory.TryGetContents("table.bin", out var contents).ShouldBeTrue();
        contents.ShouldBe([.. BitConverter.GetBytes(-1L), .. BitConverter.GetBytes(2000L), .. BitConverter.GetBytes(3000L)]);
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    public void CopyOnWrite_WhenTheProviderIsNotTheDisks_ShouldKeepItsFileAsItWas(FortranFileMemoryMode mode)
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.bin", Records(2));
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        using var sut = TestFortran.CreateIO(options, providers: [memory]);
        using var io = new FortranIOContext(sut);
        long value = -1, again = 0;

        // Act: written, closed, and read again.
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 11, 1, &value).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 11, 1, &again).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert: kept by the FortranIO, and the provider's file untouched.
        again.ShouldBe(-1);
        KeptFiles.GetNames(sut).ShouldBe(["table.bin"]);
        memory.TryGetContents("table.bin", out var contents).ShouldBeTrue();
        contents.ShouldBe(Records(2));
    }

    [Fact]
    public void Read_WhenTheProviderGivesAFileThatCanBeWritten_ShouldStillRefuseAWrite()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.bin", Records(2));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Access = FortranFileAccess.Read }, providers: [memory]));
        long value = -1, seen = 0;

        // Act
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var written = Write(io, 11, 1, &value);
        Read(io, 11, 1, &seen).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert
        (written, seen).ShouldBe((13, 1000L));
        memory.TryGetContents("table.bin", out var contents).ShouldBeTrue();
        contents.ShouldBe(Records(2));
    }

    [Fact]
    public void Constructor_WhenFilesAreToBeMappedFromAProviderThatHasNoFileOfTheSystems_ShouldRefuse()
    {
        // Arrange
        MemoryFileProvider[] memory = [new(FortranHeap.Native)];
        var byRule = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Rules = [new FortranFileRule { Path = "*.bsp", MemoryMode = FortranFileMemoryMode.Mapped }] };

        // Act & Assert
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Mapped }, providers: memory)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(byRule, providers: memory)).Message.ShouldStartWith("Rule 1:");
        TestFortran.CreateIO(new FortranIOOptions { Rules = byRule.Rules }).Rules.Count.ShouldBe(1);
        TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, providers: memory).DefaultProvider.ShouldBeSameAs(memory[0]);
    }

    [Fact]
    public void Dispose_WhenAFileIsKept_ShouldLetGoOfItAndOpenNothingMore()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.bin", Records(2));
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        var sut = TestFortran.CreateIO(options, providers: [memory], heap: heap);
        using var io = new FortranIOContext(sut);
        long value = -1;
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 11, 1, &value).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        var kept = heap.Live;

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        (kept > 0, heap.Live).ShouldBe((true, 0));
        KeptFiles.GetNames(sut).ShouldBeEmpty();
        var request = FileRequests.Request("table.bin");
        Should.Throw<ObjectDisposedException>(() => sut.Open(memory, in request, "table.bin", sut.MakeUnitList(), out _));
    }

    [Theory]
    [InlineData(FortranFileAccess.ReadWrite)]
    [InlineData(FortranFileAccess.CopyOnWrite)]
    [InlineData(FortranFileAccess.Read)]
    public void Dispose_WhenAUnitIsStillConnected_ShouldGiveBackItsMemoryAndFailItsNextStatement(FortranFileAccess access)
    {
        // Arrange: a snapshot written to, kept from changes, or only read,
        // with its unit left open.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "table.bin", Records(2));
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = access, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        var sut = TestFortran.CreateIO(options, providers: [memory], heap: heap);
        using var io = new FortranIOContext(sut);
        long value = -1, seen = 0;
        io.Open(Caller, 11, file: "table.bin"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        if (access != FortranFileAccess.Read)
        {
            Write(io, 11, 1, &value).ShouldBe(0);
        }

        var whileOpen = heap.Live;

        // Act
        sut.Dispose();
        var afterDispose = heap.Live;
        var read = Read(io, 11, 1, &seen);
        var error = io.LastError;
        var closed = io.Close(Caller, 11);

        // Assert: given back at once, what was written written back where
        // it goes back, and the unit failing where it would read memory.
        (whileOpen > 0, afterDispose, heap.Live).ShouldBe((true, 0, 0));
        read.ShouldNotBe(0);
        error.ShouldNotBeNull().ShouldContain("given back");
        closed.ShouldBe(0);
        memory.TryGetContents("table.bin", out var contents).ShouldBeTrue();
        BitConverter.ToInt64(contents).ShouldBe(access == FortranFileAccess.ReadWrite ? -1L : 1000L);
    }

    // Records of 8 bytes, each its own number times a thousand.
    private static byte[] Records(int count)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * 1000L).ShouldBeTrue();
        }

        return bytes;
    }

    private static int Read(FortranIOContext io, int unit, int record, long* value)
    {
        io.ReadUnformatted(Caller, unit, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int Write(FortranIOContext io, int unit, int record, long* value)
    {
        io.WriteUnformatted(Caller, unit, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
