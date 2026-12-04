using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A provider with no files: under <see cref="FortranFileAccess.CopyOnWrite"/>
/// the files are those programs make, held by the <see cref="FortranIO"/>;
/// under anything else, the null device.
/// </summary>
public unsafe class NullFileProviderTests
{
    private static readonly FortranIOOptions InMemory = new()
    {
        DefaultProvider = nameof(NullFileProvider),
        Access = FortranFileAccess.CopyOnWrite,
        MemoryRetention = FortranFileMemoryRetention.UntilCleared,
    };

    [Fact]
    public void Open_WhenFilesAreCopiedOnWriteAndKept_ShouldHoldWhatProgramsMakeUntilDeleted()
    {
        // Arrange
        var sut = new NullFileProvider();
        using var heap = new PoisoningHeap();
        using var io = TestFortran.CreateIO(InMemory, heap, [sut]);
        using var first = new FortranIOContext(io);
        using var second = new FortranIOContext(io);
        using var another = TestFortran.CreateIO(InMemory, providers: [sut]);
        using var apart = new FortranIOContext(another);
        long value = 42, read = 0;
        int before, after, gone;

        // Act: made by one context, closed, and opened by another.
        var missing = first.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);
        first.InquireFile(Caller, "table.dat"u8, exist: &before).ShouldBe(0);
        first.Open(Caller, 11, file: "table.dat"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(first, 3, &value).ShouldBe(0);
        first.Close(Caller, 11).ShouldBe(0);
        second.InquireFile(Caller, "table.dat"u8, exist: &after).ShouldBe(0);
        second.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(second, 3, &read).ShouldBe(0);
        second.Close(Caller, 11).ShouldBe(0);
        var entry = io.FileEntries.ShouldHaveSingleItem();
        var ofAnother = apart.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);
        second.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        second.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);
        second.InquireFile(Caller, "table.dat"u8, exist: &gone).ShouldBe(0);

        // Assert: a FortranIO of its own over the same provider has none of
        // it, and the memory goes with the file.
        (missing, before, after, read).ShouldBe((2, 0, 1, 42L));
        (entry.Name, entry.Change, entry.IsKept, entry.ProviderName).ShouldBe(("table.dat", FortranFileChange.Made, true, nameof(NullFileProvider)));
        (ofAnother, gone, io.FileEntries.Count, heap.Live).ShouldBe((2, 0, 0, 0));
    }

    [Fact]
    public void Open_WhenFilesAreReadAndWrittenWhereTheyAre_ShouldDropWhatIsWrittenAsTheNullDeviceDoes()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(NullFileProvider) }, providers: [new NullFileProvider()]));
        long value = 42, read = 0;
        int whileOpen, afterwards;

        // Act
        var missing = io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);
        io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var written = Write(io, 1, &value);
        var past = Read(io, 1, &read);
        io.InquireFile(Caller, "table.dat"u8, exist: &whileOpen).ShouldBe(0);
        var deleted = io.Close(Caller, 11, status: "DELETE"u8);
        io.InquireFile(Caller, "table.dat"u8, exist: &afterwards).ShouldBe(0);
        io.Open(Caller, 12, status: "SCRATCH"u8).ShouldBe(0);
        io.Close(Caller, 12).ShouldBe(0);

        // Assert: a file is there while a unit is connected to it, as
        // FORTRAN has it, and not after.
        (missing, written, past, read, whileOpen, deleted, afterwards).ShouldBe((2, 0, 5002, 0L, 1, 0, 0));
    }

    [Fact]
    public void Close_WhenWhatIsMadeIsKeptOnlyUntilClosed_ShouldLeaveNoFileToOpenAgain()
    {
        // Arrange: as the settings say, though nothing is anywhere else.
        var options = new FortranIOOptions { DefaultProvider = nameof(NullFileProvider), Access = FortranFileAccess.CopyOnWrite };
        using var heap = new PoisoningHeap();
        using var sut = TestFortran.CreateIO(options, heap, [new NullFileProvider()]);
        using var io = new FortranIOContext(sut);
        long value = 42;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 1, &value).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        var again = io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);

        // Assert
        (again, sut.FileEntries.Count, heap.Live).ShouldBe((2, 0, 0));
    }

    [Fact]
    public void Constructor_WhenItsFilesAreToBeMapped_ShouldRefuse()
    {
        // Arrange
        var options = new FortranIOOptions { DefaultProvider = nameof(NullFileProvider), MemoryMode = FortranFileMemoryMode.Mapped };

        // Act
        var act = () => TestFortran.CreateIO(options, providers: [new NullFileProvider()]);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldContain(nameof(NullFileProvider));
    }

    private static int Read(FortranIOContext io, int record, long* value)
    {
        io.ReadUnformatted(Caller, 11, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int Write(FortranIOContext io, int record, long* value)
    {
        io.WriteUnformatted(Caller, 11, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
