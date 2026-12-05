using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A disk provider under <see cref="FortranFileAccess.CopyOnWrite"/>, in each
/// way it has of holding a file: a program reads and writes, and nothing
/// it does reaches the disk.
/// </summary>
public unsafe class DiskFileProviderCopyOnWriteTests
{
    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void Write_WhenNothingIsToReachTheDisk_ShouldKeepWhatWasWrittenForWhoeverOpensTheFileNext(FortranFileMemoryMode mode)
    {
        // Arrange: a file that may not be written on the disk either.
        var path = NewFile(Records(4));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var name = Encoding.UTF8.GetBytes(path);
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        using var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider()], heap: heap);
        using var io = new FortranIOContext(sut);
        using var other = new FortranIOContext(sut);
        try
        {
            long changed = -5, appended = 6000, before = 0, seen = 0, again = 0, last = 0;

            // Act: read, written over, written past the end, closed by
            // every unit and opened again.
            io.Open(Caller, 11, file: name, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            other.Open(Caller, 11, file: name, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(other, 2, &before).ShouldBe(0);
            Write(io, 2, &changed).ShouldBe(0);
            Write(io, 6, &appended).ShouldBe(0);
            Read(other, 2, &seen).ShouldBe(0);
            io.Flush();
            io.Close(Caller, 11).ShouldBe(0);
            other.Close(Caller, 11).ShouldBe(0);
            var kept = KeptFiles.GetNames(sut);
            io.Open(Caller, 11, file: name, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 2, &again).ShouldBe(0);
            Read(io, 6, &last).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            sut.FileEntries.Clear();
            var afterClear = (KeptFiles.GetNames(sut).Count, heap.Live);
            io.Open(Caller, 11, file: name, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var pristine = Read(io, 6, &last);
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            (before, seen, again, last).ShouldBe((2000L, -5L, -5L, 6000L));
            kept.ShouldBe([path]);
            afterClear.ShouldBe((0, 0));
            pristine.ShouldBe(5002);
            File.ReadAllBytes(path).ShouldBe(Records(4));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void Open_WhenAFileIsMadeReplacedOrDeleted_ShouldDoItInMemoryAndLeaveTheDiskAlone(FortranFileMemoryMode mode)
    {
        // Arrange
        var there = NewFile(Records(2));
        var made = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        using var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider()], heap: heap);
        using var io = new FortranIOContext(sut);
        try
        {
            long value = 77, read = 0;
            int exists, existsMade;

            // Act
            var asNew = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "NEW"u8, access: "DIRECT"u8, recl: 8);
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 1, &value).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(made), exist: &existsMade).ShouldBe(0);
            var madeTwice = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8);
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 1, &read).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            io.Open(Caller, 12, status: "SCRATCH"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 3, &value, unit: 12).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);

            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "REPLACE"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            long none = 0;
            var ofReplaced = Read(io, 1, &none);
            io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(there), exist: &exists).ShouldBe(0);
            var asOld = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "OLD"u8, access: "DIRECT"u8, recl: 8);
            var madeAgain = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "NEW"u8, access: "DIRECT"u8, recl: 8);
            io.Close(Caller, 11).ShouldBe(0);
            var names = KeptFiles.GetNames(sut);
            sut.FileEntries.Clear();

            // Assert
            (asNew, existsMade, madeTwice, read).ShouldBe((17, 1, 17, 77L));
            (ofReplaced, exists, asOld, madeAgain).ShouldBe((5002, 0, 2, 0));
            names.Order().ShouldBe(new[] { made, there }.Order());
            File.Exists(made).ShouldBeFalse();
            File.ReadAllBytes(there).ShouldBe(Records(2));
            heap.Live.ShouldBe(0);
        }
        finally
        {
            File.Delete(there);
            File.Delete(made);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void TryOpenRead_WhenAProgramHasEnded_ShouldGiveTheHostWhatItLeftToSave(FortranFileMemoryMode mode)
    {
        // Arrange
        var contents = new byte[200_000];
        Random.Shared.NextBytes(contents);
        var path = NewFile(contents);
        var unread = NewFile(Records(1));
        var options = new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared };
        using var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider()]);
        try
        {
            using (var io = new FortranIOContext(sut))
            {
                long value = 42, read = 0;
                io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
                Write(io, 1, &value).ShouldBe(0);
                Write(io, 25_001, &value).ShouldBe(0);
                io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(unread), access: "DIRECT"u8, recl: 8).ShouldBe(0);
                Read(io, 1, &read, unit: 12).ShouldBe(0);
            }

            // Act: only the file that was written is kept.
            var name = KeptFiles.GetNames(sut).ShouldHaveSingleItem();
            KeptFiles.TryOpenRead(sut, name, out var stream).ShouldBeTrue();
            using var saved = new MemoryStream();
            using (stream)
            {
                stream.CopyTo(saved);
            }

            var missing = KeptFiles.TryOpenRead(sut, unread, out var none);
            sut.FileEntries.Clear();

            // Assert
            var expected = new byte[200_008];
            contents.CopyTo(expected, 0);
            BitConverter.TryWriteBytes(expected, 42L).ShouldBeTrue();
            BitConverter.TryWriteBytes(expected.AsSpan(200_000), 42L).ShouldBeTrue();
            name.ShouldBe(path);
            saved.ToArray().ShouldBe(expected);
            (missing, none).ShouldBe((false, null));
            File.ReadAllBytes(path).ShouldBe(contents);
        }
        finally
        {
            File.Delete(path);
            File.Delete(unread);
        }
    }

    [Fact]
    public void GetNames_WhenNothingIsKept_ShouldGiveNone()
    {
        // Arrange
        using var written = TestFortran.CreateIO(new FortranIOOptions { MemoryMode = FortranFileMemoryMode.Snapshot });

        // Act & Assert
        KeptFiles.GetNames(written).ShouldBeEmpty();
        KeptFiles.TryOpenRead(written, "nothing", out var none).ShouldBeFalse();
        none.ShouldBeNull();
        written.FileEntries.Clear();
    }

    private static string NewFile(byte[] contents)
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, contents);
        return path;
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

    private static int Read(FortranIOContext io, int record, long* value, int unit = 11)
    {
        io.ReadUnformatted(Caller, unit, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int Write(FortranIOContext io, int record, long* value, int unit = 11)
    {
        io.WriteUnformatted(Caller, unit, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
