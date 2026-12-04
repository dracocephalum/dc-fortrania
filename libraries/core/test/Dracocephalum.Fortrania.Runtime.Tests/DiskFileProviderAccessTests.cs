using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a program may do to the files of a disk provider, as the
/// <see cref="FortranIOOptions.Access"/> says, in each way the provider
/// has of holding a file.
/// </summary>
public unsafe class DiskFileProviderAccessTests
{
    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void Write_WhenAFileIsHeldInMemory_ShouldChangeItGrowItAndPutItOnTheDiskWhenFlushedAndClosed(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(4));
        var name = Encoding.UTF8.GetBytes(path);
        var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode }, providers: [new DiskFileProvider()]);
        using var io = new FortranIOContext(shared);
        using var other = new FortranIOContext(shared);
        try
        {
            long changed = -5, appended = 9000, far = 12_000, read = 0, seen = 0, hole = -1;

            // Act: a record written over, one put after the last, and one
            // further on, with a record between that nothing wrote.
            io.Open(Caller, 11, file: name, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            other.Open(Caller, 11, file: name, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 2, &changed).ShouldBe(0);
            Write(io, 5, &appended).ShouldBe(0);
            Write(io, 7, &far).ShouldBe(0);
            Read(other, 2, &seen).ShouldBe(0);
            Read(other, 6, &hole).ShouldBe(0);
            Read(other, 7, &read).ShouldBe(0);
            io.Flush();
            var flushed = ReadShared(path);
            Write(other, 8, &appended).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            other.Close(Caller, 11).ShouldBe(0);

            // Assert: every unit has the one copy, and the disk has it
            // when it is flushed and when the units are closed.
            (seen, hole, read).ShouldBe((-5L, 0L, 12_000L));
            flushed.ShouldBe(Longs(1000, -5, 3000, 4000, 9000, 0, 12_000));
            File.ReadAllBytes(path).ShouldBe(Longs(1000, -5, 3000, 4000, 9000, 0, 12_000, 9000));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void Write_WhenATextFileIsWrittenFromItsStart_ShouldCutItOffAfterWhatWasWritten(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Encoding.ASCII.GetBytes("first line\nsecond line\nthird line\n"));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode }, providers: [new DiskFileProvider()])) { NewLine = "\n" };
        try
        {
            // Act: a line read, one written in place of the second, and
            // with that the file ends.
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), status: "OLD"u8).ShouldBe(0);
            ReadLine(io).ShouldBe("first line");
            WriteLine(io, "2");
            io.Rewind(Caller, 11).ShouldBe(0);
            ReadLine(io).ShouldBe("first line");
            ReadLine(io).ShouldBe("2");
            ReadLine(io).ShouldBeNull();
            WriteLine(io, "and a longer line than any before it");
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            File.ReadAllText(path).ShouldBe("first line\n2\nand a longer line than any before it\n");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void Write_WhenTheFileIsEmpty_ShouldGrowItFromNothing(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile([]);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode }, providers: [new DiskFileProvider()]));
        try
        {
            long value = 7;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 2, &value).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            File.ReadAllBytes(path).ShouldBe(Longs(0, 7));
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
    public void Access_WhenFilesAreOnlyRead_ShouldRefuseEveryWriteAndEveryFileThatWouldBeMade(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(2));
        var missing = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.Read }, providers: [new DiskFileProvider()]));
        try
        {
            long value = 5, read = 0;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 2, &read).ShouldBe(0);
            var written = Write(io, 1, &value);
            var deleted = io.Close(Caller, 11, status: "DELETE"u8);
            var asNew = io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(missing), status: "NEW"u8);
            var unknown = io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(missing));
            var old = io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(missing), status: "OLD"u8);
            var replaced = io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(path), status: "REPLACE"u8);
            var scratch = io.Open(Caller, 12, status: "SCRATCH"u8);

            // Assert: 13 where it is the provider that refuses, and 2 for a
            // file that is to be there and is not.
            (read, written, deleted).ShouldBe((2000L, 13, 13));
            (asNew, unknown, old, replaced, scratch).ShouldBe((13, 13, 2, 13, 13));
            File.ReadAllBytes(path).ShouldBe(Records(2));
            File.Exists(missing).ShouldBeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Write_WhenTheFileOnDiskMayOnlyBeRead_ShouldFailWhereItWouldReachTheDisk()
    {
        // Arrange
        var mapped = NewFile(Records(2));
        var taken = NewFile(Records(2));
        File.SetAttributes(mapped, FileAttributes.ReadOnly);
        File.SetAttributes(taken, FileAttributes.ReadOnly);
        using var onMap = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Mapped }, providers: [new DiskFileProvider()]));
        using var onSnapshot = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, providers: [new DiskFileProvider()]));
        try
        {
            long value = 5, read = 0;

            // Act: a mapping cannot be taken to be written, so the write
            // fails; a snapshot is written, and fails when it goes back.
            onMap.Open(Caller, 11, file: Encoding.UTF8.GetBytes(mapped), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var toMap = Write(onMap, 1, &value);
            Read(onMap, 1, &read).ShouldBe(0);
            var mapClosed = onMap.Close(Caller, 11);
            onSnapshot.Open(Caller, 11, file: Encoding.UTF8.GetBytes(taken), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var toSnapshot = Write(onSnapshot, 1, &value);
            var snapshotClosed = onSnapshot.Close(Caller, 11);

            // Assert
            (toMap, read, mapClosed).ShouldBe((13, 1000L, 0));
            (toSnapshot, snapshotClosed).ShouldBe((0, 13));
        }
        finally
        {
            File.SetAttributes(mapped, FileAttributes.Normal);
            File.SetAttributes(taken, FileAttributes.Normal);
            File.Delete(mapped);
            File.Delete(taken);
        }
    }

    [Fact]
    public void Flush_WhenAProgramCallsForIt_ShouldPutWhatAUnitWroteOnTheDisk()
    {
        // Arrange
        var path = NewFile(Records(2));
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot }, providers: [new DiskFileProvider()]));
        var io = context.IO;
        try
        {
            long first = -1, second = -2;
            int unit = 11, none = 77, screen = 6;

            // Act: CALL FLUSH ( 11 ), then CALL FLUSH with no unit.
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 1, &first).ShouldBe(0);
            var before = ReadShared(path);
            context.Flush(&unit);
            var afterOne = ReadShared(path);
            Write(io, 2, &second).ShouldBe(0);
            context.Flush(&none);
            context.Flush(&screen);
            var afterNone = ReadShared(path);
            context.Flush();
            var afterAll = ReadShared(path);

            // Assert
            before.ShouldBe(Records(2));
            afterOne.ShouldBe(Longs(-1, 2000));
            afterNone.ShouldBe(Longs(-1, 2000));
            afterAll.ShouldBe(Longs(-1, -2));
        }
        finally
        {
            context.Dispose();
            File.Delete(path);
        }
    }

    private static string NewFile(byte[] contents)
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, contents);
        return path;
    }

    // Read as another program would while a unit has the file.
    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    // Records of 8 bytes, each its own number times the scale.
    private static byte[] Records(int count, long scale = 1000) =>
        Longs([.. Enumerable.Range(1, count).Select(record => record * scale)]);

    private static byte[] Longs(params long[] values)
    {
        var bytes = new byte[values.Length * 8];
        for (var index = 0; index < values.Length; index++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(index * 8), values[index]).ShouldBeTrue();
        }

        return bytes;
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

    private static string? ReadLine(FortranIOContext io)
    {
        byte* text = stackalloc byte[40];
        io.ReadFormatted(Caller, 11, "(A)"u8);
        io.Read(text, 40);
        return io.EndRead() == 0 ? Encoding.ASCII.GetString(text, 40).TrimEnd() : null;
    }

    private static void WriteLine(FortranIOContext io, string line)
    {
        var bytes = Encoding.ASCII.GetBytes(line);
        io.WriteFormatted(Caller, 11, "(A)"u8);
        fixed (byte* text = bytes)
        {
            io.Write(text, bytes.Length);
        }

        io.EndWrite().ShouldBe(0);
    }
}
