using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A file on disk held in memory while a program reads it, as a snapshot
/// or mapped, as <see cref="FortranIOOptions.MemoryMode"/> says.
/// </summary>
public unsafe class DiskFileProviderMemoryModeTests
{
    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryMode_WhenAFileIsHeldInMemoryOnlyToBeRead_ShouldReadItsRecordsAndRefuseAWrite(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(40));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.Read }, providers: [new DiskFileProvider()]));
        try
        {
            long value = 0, other = -1;

            // Act
            var opened = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), status: "OLD"u8, access: "DIRECT"u8, recl: 8);
            var read = Read(io, 17, &value);
            var past = Read(io, 41, &other);
            io.WriteUnformatted(Caller, 11, 1);
            var written = io.EndWrite();
            var closed = io.Close(Caller, 11);

            // Assert
            (opened, read, value, past, written, closed).ShouldBe((0, 0, 17000L, 5002, 13, 0));
        }
        finally
        {
            File.Delete(path);
        }

        // A file let go by its unit is held by nobody, and can be deleted.
        File.Exists(path).ShouldBeFalse();
    }

    [Fact]
    public void MemoryMode_WhenTwoContextsOpenASnapshot_ShouldGiveBothOneCopyAndGiveItBackWithTheLast()
    {
        // Arrange
        var path = NewFile(Records(8));
        var heap = new CountingHeap();
        var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, providers: [new DiskFileProvider()], heap: heap);
        using var first = new FortranIOContext(shared);
        using var second = new FortranIOContext(shared);
        try
        {
            long one = 0, other = 0;

            // Act
            first.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            second.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            File.Delete(path);
            Read(first, 3, &one).ShouldBe(0);
            Read(second, 5, &other).ShouldBe(0);
            var taken = (heap.Allocated, heap.Freed);
            first.Close(Caller, 11).ShouldBe(0);
            var afterFirst = heap.Freed;
            second.Close(Caller, 11).ShouldBe(0);

            // Assert: read after the file was deleted, since it is not
            // open while it is in memory.
            (one, other).ShouldBe((3000L, 5000L));
            taken.ShouldBe((1, 0));
            (afterFirst, heap.Freed).ShouldBe((0, 1));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MemoryMode_WhenTheFileOfASnapshotThatIsOnlyReadHasChangedOnDisk_ShouldTakeAnotherForTheNextToOpenIt()
    {
        // Arrange
        var path = NewFile(Records(4));
        var heap = new CountingHeap();
        var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read }, providers: [new DiskFileProvider()], heap: heap);
        using var early = new FortranIOContext(shared);
        using var late = new FortranIOContext(shared);
        try
        {
            long before = 0, after = 0;
            early.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);

            // Act
            File.WriteAllBytes(path, Records(6, scale: 7));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
            late.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(early, 2, &before).ShouldBe(0);
            Read(late, 6, &after).ShouldBe(0);
            early.Close(Caller, 11).ShouldBe(0);
            late.Close(Caller, 11).ShouldBe(0);

            // Assert
            (before, after).ShouldBe((2000L, 42L));
            (heap.Allocated, heap.Freed).ShouldBe((2, 2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryMode_WhenAFileIsMadeOrIsNotThereYet_ShouldLeaveItOnTheDiskToBeWritten(FortranFileMemoryMode mode)
    {
        // Arrange
        var made = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        var heap = new CountingHeap();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode }, providers: [new DiskFileProvider()], heap: heap));
        try
        {
            long value = 9000, read = 0;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.WriteUnformatted(Caller, 11, 1);
            io.Put(&value, 8, 8);
            var written = io.EndWrite();
            io.Open(Caller, 12, status: "SCRATCH"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.WriteUnformatted(Caller, 12, 1);
            var scratch = io.EndWrite();
            io.Close(Caller, 11).ShouldBe(0);
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 1, &read).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);

            // Assert: on the disk while it was made, and in memory once it
            // was there to be opened.
            (written, scratch, read).ShouldBe((0, 0, 9000L));
            heap.Allocated.ShouldBe(mode == FortranFileMemoryMode.Snapshot ? 1 : 0);
            heap.Freed.ShouldBe(heap.Allocated);
        }
        finally
        {
            File.Delete(made);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryMode_WhenAFileIsEmptyOrIsText_ShouldBeReadAsFromTheDisk(FortranFileMemoryMode mode)
    {
        // Arrange
        var empty = NewFile([]);
        var text = NewFile(Encoding.ASCII.GetBytes("  42\n   7\n"));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Rules = [new FortranFileRule { ByteOrder = FortranByteOrder.BigEndian }] }, providers: [new DiskFileProvider()]));
        try
        {
            int first = 0, second = 0, none = 5;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(text), status: "OLD"u8).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(empty), status: "OLD"u8).ShouldBe(0);
            var one = ReadNumber(io, 11, &first);
            var two = ReadNumber(io, 11, &second);
            var end = ReadNumber(io, 11, &none);
            var ofEmpty = ReadNumber(io, 12, &none);
            io.Rewind(Caller, 11).ShouldBe(0);
            var again = ReadNumber(io, 11, &none);
            io.Close(Caller, 11).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);

            // Assert
            (one, two, end, ofEmpty, again).ShouldBe((0, 0, -1, -1, 0));
            (first, second, none).ShouldBe((42, 7, 42));
        }
        finally
        {
            File.Delete(empty);
            File.Delete(text);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryMode_WhenAnotherUnitHasTheFileOnTheDisk_ShouldStillTakeItIntoMemory(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(4));
        using var onDisk = new FortranIOContext(TestFortran.CreateIO());
        using var inMemory = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode }, providers: [new DiskFileProvider()]));
        try
        {
            long value = 0;
            onDisk.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);

            // Act
            var opened = inMemory.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8);
            var read = Read(inMemory, 4, &value);
            inMemory.Close(Caller, 11).ShouldBe(0);
            onDisk.Close(Caller, 11).ShouldBe(0);

            // Assert
            (opened, read, value).ShouldBe((0, 0, 4000L));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Heap_WhenNoneIsGiven_ShouldBeTheSystems() =>
        TestFortran.CreateIO(heap: null).Heap.ShouldBeSameAs(FortranHeap.Native);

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

    private static int Read(FortranIOContext io, int record, long* value)
    {
        io.ReadUnformatted(Caller, 11, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int ReadNumber(FortranIOContext io, int unit, int* value)
    {
        io.ReadFormatted(Caller, unit, "(I4)"u8);
        io.Read(value);
        return io.EndRead();
    }
}
