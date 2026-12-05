using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The files of a <see cref="FortranIO"/> as a host sees them: what units
/// have open, what is held and kept, and letting go of what is kept.
/// </summary>
public unsafe class FortranIOFilesTests
{
    [Fact]
    public void Files_WhenUnitsOfTwoContextsHaveOneFile_ShouldListItOnceWithBothUntilTheyAreClosed()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", Records(2));
        using var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [memory]);
        using var first = new FortranIOContext(sut);
        using var second = new FortranIOContext(sut);
        first.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        second.Open(Caller, 12, file: "table.dat"u8).ShouldBe(0);
        first.Open(Caller, 13, status: "SCRATCH"u8).ShouldBe(0);

        // Act
        var whileOpen = sut.FileEntries.ToList();
        first.Close(Caller, 11).ShouldBe(0);
        second.Close(Caller, 12).ShouldBe(0);
        first.Close(Caller, 13).ShouldBe(0);

        // Assert: the scratch file is there with no name, and nothing is
        // held of either.
        whileOpen.Count.ShouldBe(2);
        var table = whileOpen.Single(entry => entry.Name == "table.dat");
        (table.UnitCount, table.MemoryMode, table.Access, table.Change, table.IsKept, table.ProviderName)
            .ShouldBe((2, FortranFileMemoryMode.None, FortranFileAccess.ReadWrite, FortranFileChange.None, false, nameof(MemoryFileProvider)));
        whileOpen.Single(entry => entry.Name.Length == 0).UnitCount.ShouldBe(1);
        sut.FileEntries.Count.ShouldBe(0);
        sut.FileEntries.ShouldBeEmpty();
    }

    [Fact]
    public void TryOpen_WhenAFileIsHeld_ShouldGiveItToReadOnlyAndKeepItUntilDisposed()
    {
        // Arrange: a snapshot written to by its unit.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "table.dat", Records(2));
        using var heap = new PoisoningHeap();
        using var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, heap, [memory]);
        using var io = new FortranIOContext(sut);
        long value = -1;
        io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 11, 1, &value).ShouldBe(0);
        var entry = sut.FileEntries.ShouldHaveSingleItem();

        // Act: opened by the host, and the unit closed meanwhile.
        entry.TryOpen(out var file).ShouldBeTrue();
        io.Close(Caller, 11).ShouldBe(0);
        var heldForTheHost = heap.Live;
        var unitsWhileTheHostReads = sut.FileEntries.Single().UnitCount;
        var bytes = new byte[8];
        var read = file.Read(0, bytes);
        var refused = Should.Throw<UnauthorizedAccessException>(() => file.Write(0, bytes));
        file.Dispose();

        // Assert
        (entry.MemoryMode, entry.UnitCount).ShouldBe((FortranFileMemoryMode.Snapshot, 1));
        unitsWhileTheHostReads.ShouldBe(0);
        (read, BitConverter.ToInt64(bytes), file.CanWrite).ShouldBe((8, -1L, false));
        refused.ShouldNotBeNull();
        (heldForTheHost > 0, heap.Live).ShouldBe((true, 0));
        entry.TryOpen(out _).ShouldBeFalse();
    }

    [Fact]
    public void Release_WhenAProgramChangedFilesKeptFromChanges_ShouldLetGoOfEachOnlyOnceNoUnitHasIt()
    {
        // Arrange: one file written, one made, one deleted.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("written.dat", Records(2));
        memory.Mount("deleted.dat", Records(2));
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            MemoryMode = FortranFileMemoryMode.Snapshot,
            Access = FortranFileAccess.CopyOnWrite,
            MemoryRetention = FortranFileMemoryRetention.UntilCleared,
        };
        using var sut = TestFortran.CreateIO(options, heap, [memory]);
        using var io = new FortranIOContext(sut);
        long value = -1;
        io.Open(Caller, 11, file: "written.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 11, 1, &value).ShouldBe(0);
        io.Open(Caller, 12, file: "made.dat"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 12, 1, &value).ShouldBe(0);
        io.Close(Caller, 12).ShouldBe(0);
        io.Open(Caller, 13, file: "deleted.dat"u8).ShouldBe(0);
        io.Close(Caller, 13, status: "DELETE"u8).ShouldBe(0);

        // Act: the one still open is refused, then let go once closed.
        var entries = sut.FileEntries.ToDictionary(entry => entry.Name);
        var whileOpen = sut.FileEntries.Release(entries["written.dat"]);
        io.Close(Caller, 11).ShouldBe(0);
        var released = (sut.FileEntries.Release(entries["written.dat"]), sut.FileEntries.Release(entries["made.dat"]), sut.FileEntries.Release(entries["deleted.dat"]));
        var again = sut.FileEntries.Release(entries["made.dat"]);
        int exists;
        io.InquireFile(Caller, "deleted.dat"u8, exist: &exists).ShouldBe(0);

        // Assert
        entries.Count.ShouldBe(3);
        (entries["written.dat"].Change, entries["written.dat"].UnitCount, entries["written.dat"].IsKept).ShouldBe((FortranFileChange.Written, 1, true));
        (entries["made.dat"].Change, entries["made.dat"].UnitCount).ShouldBe((FortranFileChange.Made, 0));
        (entries["deleted.dat"].Change, entries["deleted.dat"].TryOpen(out _)).ShouldBe((FortranFileChange.Deleted, false));
        (whileOpen, released, again).ShouldBe((false, (true, true, true), false));
        (exists, heap.Live).ShouldBe((1, 0));
        sut.FileEntries.ShouldBeEmpty();
    }

    [Fact]
    public void Clear_WhenASnapshotOnlyReadIsKept_ShouldLetGoOfItAsOfWhatProgramsChanged()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", Records(2));
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        using var sut = TestFortran.CreateIO(options, heap, [memory]);
        using var io = new FortranIOContext(sut);
        io.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        // Act
        var kept = sut.FileEntries.ShouldHaveSingleItem();
        var heldBefore = heap.Live;
        sut.FileEntries.Clear();

        // Assert
        (kept.MemoryMode, kept.Access, kept.UnitCount, kept.IsKept).ShouldBe((FortranFileMemoryMode.Snapshot, FortranFileAccess.Read, 0, true));
        (heldBefore > 0, heap.Live).ShouldBe((true, 0));
        sut.FileEntries.ShouldBeEmpty();
        kept.TryOpen(out _).ShouldBeFalse();
    }

    [Fact]
    public void Files_WhenTheFortranIOIsDisposedOrTheEntryIsAnothers_ShouldGiveAndReleaseNothing()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", Records(1));
        var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [memory]);
        using var other = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [memory]);
        var io = new FortranIOContext(sut);
        io.Open(Caller, 11, file: "table.dat"u8).ShouldBe(0);
        var entry = sut.FileEntries.ShouldHaveSingleItem();

        // Act
        var byAnother = other.FileEntries.Release(entry);
        var plain = entry.TryOpen(out var file);
        file?.Dispose();
        io.Dispose();
        sut.Dispose();

        // Assert
        (byAnother, plain).ShouldBe((false, true));
        sut.FileEntries.ShouldBeEmpty();
        entry.TryOpen(out _).ShouldBeFalse();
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

    private static int Write(FortranIOContext io, int unit, int record, long* value)
    {
        io.WriteUnformatted(Caller, unit, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
