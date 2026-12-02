using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The rules of a disk provider, by which some of its files are treated
/// otherwise than the rest, and how long what is held in memory is kept.
/// </summary>
public unsafe class DiskFileRuleTests
{
    [Fact]
    public void Rules_WhenAFolderHasARule_ShouldTreatItsFilesBySomeSpellingAndTheRestAsTheProviderSays()
    {
        // Arrange: files under a folder are written with nothing reaching
        // the disk, and the rest are written on the disk.
        var folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "data", "deep"));
        var guarded = Path.Combine(folder, "data", "deep", "table.bin");
        var plain = Path.Combine(folder, "results.bin");
        File.WriteAllBytes(guarded, Records(2));
        File.WriteAllBytes(plain, Records(2));
        var sut = new DiskFileProvider();
        sut.Rules.Add(DiskFileRule.ForDirectory(Path.Combine(folder, "data")) with
        {
            MemoryMode = FortranFileMemoryMode.Mapped,
            Access = FortranFileAccess.CopyOnWrite,
        });
        using var io = new FortranIOContext(new FortranIO(sut));
        try
        {
            long value = -1, seen = 0;

            // Act: the guarded file by a spelling with a step back in it.
            var spelled = Path.Combine(folder, "data", "deep", "..", "deep", "TABLE.BIN");
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? spelled : guarded), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(plain), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 11, 1, &value).ShouldBe(0);
            Write(io, 12, 1, &value).ShouldBe(0);
            Read(io, 11, 1, &seen).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);

            // Assert
            seen.ShouldBe(-1);
            File.ReadAllBytes(guarded).ShouldBe(Records(2));
            File.ReadAllBytes(plain)[..8].ShouldBe(BitConverter.GetBytes(-1L));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Rules_WhenSeveralTakeAFile_ShouldTreatItAsTheFirstSays()
    {
        // Arrange
        var path = NewFile(Records(2));
        var sut = new DiskFileProvider { Access = FortranFileAccess.Read };
        var byRoutine = new DiskFileRule((in FortranFileRequest request) => request.ProgramUnit == Caller && request.Unit == 12);
        var all = new DiskFileRule((in FortranFileRequest _) => true) { Access = FortranFileAccess.Read };
        sut.Rules.Add(all);
        sut.Rules.Insert(0, byRoutine);
        using var io = new FortranIOContext(new FortranIO(sut));
        try
        {
            long value = 5;

            // Act: unit 12 is taken by the first rule, which says nothing
            // and so reads and writes; unit 11 by the second.
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var refused = Write(io, 11, 1, &value);
            io.Close(Caller, 11).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var written = Write(io, 12, 1, &value);
            io.Close(Caller, 12).ShouldBe(0);
            var removed = sut.Rules.Remove(byRoutine);
            var count = sut.Rules.Count;
            sut.Rules.Clear();

            // Assert
            (refused, written, removed, count).ShouldBe((13, 0, true, 1));
            (sut.Rules.Count, sut.Rules.Remove(all)).ShouldBe((0, false));
            File.ReadAllBytes(path)[..8].ShouldBe(BitConverter.GetBytes(5L));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryRetention_WhenNothingIsSaid_ShouldLetGoOfWhatAProgramWroteWhenTheFileIsClosed(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(2));
        var made = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var heap = new PoisoningHeap();
        var sut = new DiskFileProvider { MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite, Heap = heap };
        using var io = new FortranIOContext(new FortranIO(sut));
        try
        {
            long value = -1, during = 0, after = 0;
            int exists, existsMade;

            // Act: written and read while open, then closed and opened
            // again; a file made, closed, and asked about; and one deleted.
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 11, 1, &value).ShouldBe(0);
            Read(io, 11, 1, &during).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            var held = heap.Live;
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 11, 1, &after).ShouldBe(0);
            io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(path), exist: &exists).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(made), exist: &existsMade).ShouldBe(0);

            // Assert: what the program did is gone with the file's unit,
            // and the next to ask finds the disk as it is.
            (during, after, exists, existsMade).ShouldBe((-1L, 1000L, 1, 0));
            (held, heap.Live, sut.GetNames().Count).ShouldBe((0, 0, 0));
            File.ReadAllBytes(path).ShouldBe(Records(2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MemoryRetention_WhenASnapshotThatIsOnlyReadIsKept_ShouldTakeItOnceUntilTheFileChangesOrTheProviderIsCleared()
    {
        // Arrange
        var path = NewFile(Records(2));
        var heap = new CountingHeap();
        var sut = new DiskFileProvider
        {
            MemoryMode = FortranFileMemoryMode.Snapshot,
            Access = FortranFileAccess.Read,
            MemoryRetention = FortranFileMemoryRetention.UntilCleared,
            Heap = heap,
        };
        using var io = new FortranIOContext(new FortranIO(sut));
        try
        {
            long first = 0, changed = 0;

            // Act
            for (var round = 0; round < 3; round++)
            {
                io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
                Read(io, 11, 1, &first).ShouldBe(0);
                io.Close(Caller, 11).ShouldBe(0);
            }

            var afterThree = (heap.Allocated, heap.Freed);
            File.WriteAllBytes(path, Records(3, scale: 7));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 11, 1, &changed).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            var afterChange = (heap.Allocated, heap.Freed);
            sut.Clear();

            // Assert
            (first, changed).ShouldBe((1000L, 7L));
            afterThree.ShouldBe((1, 0));
            afterChange.ShouldBe((2, 1));
            (heap.Allocated, heap.Freed).ShouldBe((2, 2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Rules_WhenSeveralAreGivenAtOnce_ShouldTakeThemInTheirOrder()
    {
        // Arrange
        var first = DiskFileRule.ForDirectory("one");
        var second = DiskFileRule.ForDirectory("two") with { Access = FortranFileAccess.Read };
        var third = DiskFileRule.ForDirectory("three");

        // Act: one after another, as a list, and where the provider is made.
        var sut = new DiskFileProvider { Rules = { first } };
        sut.Rules.AddRange(second, third);
        sut.Rules.AddRange(new List<DiskFileRule> { first });

        // Assert
        sut.Rules.ShouldBe([first, second, third, first]);
        sut.Rules[1].Access.ShouldBe(FortranFileAccess.Read);
        Should.Throw<ArgumentNullException>(() => sut.Rules.AddRange(first, null!));
        sut.Rules.Count.ShouldBe(4);
    }

    [Fact]
    public void AddRange_WhenSeveralRulesAreGivenAtOnce_ShouldTakeThemInTheirOrder()
    {
        // Arrange
        var first = DiskFileRule.ForDirectory("one");
        var second = DiskFileRule.ForDirectory("two") with { Access = FortranFileAccess.Read };
        var third = DiskFileRule.ForDirectory("three");

        // Act: where the provider is made, one after another, and as a list.
        var sut = new DiskFileProvider { Rules = { first } };
        sut.Rules.AddRange(second, third);
        sut.Rules.AddRange(new List<DiskFileRule> { first });

        // Assert
        sut.Rules.ShouldBe([first, second, third, first]);
        sut.Rules[1].Access.ShouldBe(FortranFileAccess.Read);
        Should.Throw<ArgumentNullException>(() => sut.Rules.AddRange(null!));
    }

    [Fact]
    public void ForDirectory_WhenThePathIsNone_ShouldRefuse()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => DiskFileRule.ForDirectory(string.Empty));
        Should.Throw<ArgumentNullException>(() => new DiskFileRule(null!));
        Should.Throw<ArgumentNullException>(() => new DiskFileProvider().Rules.Add(null!));
    }

    private static string NewFile(byte[] contents)
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, contents);
        return path;
    }

    // Records of 8 bytes, each its own number times the scale.
    private static byte[] Records(int count, long scale = 1000)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * scale).ShouldBeTrue();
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
