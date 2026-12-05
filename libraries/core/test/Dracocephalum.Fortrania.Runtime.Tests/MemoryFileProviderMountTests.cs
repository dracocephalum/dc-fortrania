using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Memory of the host's mounted under a name: read where it lies, and the
/// host's alone to take away, so that a program changes nothing of it.
/// </summary>
public unsafe class MemoryFileProviderMountTests
{
    [Fact]
    public void Mount_WhenAProgramWritesReplacesDeletesOrMakesTheFile_ShouldRefuseEachAndLeaveTheHostsBytes()
    {
        // Arrange: memory given to be read only.
        var bytes = Records(2);
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("table.dat", new ReadOnlyMemory<byte>(bytes));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [sut]));
        long value = -1, read = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 2, &read).ShouldBe(0);
        var written = Write(io, 1, &value);
        var deleted = io.Close(Caller, 11, status: "DELETE"u8);
        var replaced = io.Open(Caller, 11, file: "table.dat"u8, status: "REPLACE"u8, access: "DIRECT"u8, recl: 8);
        var made = io.Open(Caller, 11, file: "table.dat"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 8);

        // Assert
        read.ShouldBe(2000L);
        (written, deleted, replaced, made).ShouldBe((13, 13, 13, 17));
        bytes.ShouldBe(Records(2));
        sut.Exists(Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public void Mount_WhenTheFileIsCopiedOnWrite_ShouldLetAProgramChangeItAndLeaveTheHostsBytes()
    {
        // Arrange: one mount, read where it lies by two FortranIOs.
        var bytes = Records(2);
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("table.dat", bytes);
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Access = FortranFileAccess.CopyOnWrite };
        using var shared = TestFortran.CreateIO(options, providers: [sut]);
        using var io = new FortranIOContext(shared);
        using var plain = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [sut]);
        using var other = new FortranIOContext(plain);
        long value = -1, read = 0, seen = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 1, &value).ShouldBe(0);
        Write(io, 3, &value).ShouldBe(0);
        Read(io, 1, &read).ShouldBe(0);
        other.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(other, 1, &seen).ShouldBe(0);
        io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        (read, seen).ShouldBe((-1L, 1000L));
        bytes.ShouldBe(Records(2));
        sut.Exists(Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public void Mount_WhenTheHostsMemoryChanges_ShouldBeReadWhereItLies()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3 };
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("a.dat", new ReadOnlyMemory<byte>(bytes));
        using var file = sut.Open(Request("a.dat", FortranFileStatus.Old));
        var buffer = new byte[3];

        // Act
        bytes[1] = 9;
        var read = file.Read(0, buffer);

        // Assert
        (read, file.Length, file.CanWrite).ShouldBe((3, 3L, false));
        buffer.ShouldBe(new byte[] { 1, 9, 3 });
        Should.Throw<UnauthorizedAccessException>(() => file.Write(0, [7]));
        Should.Throw<UnauthorizedAccessException>(() => file.Truncate(0));
    }

    [Fact]
    public void Unmount_WhenAUnitHasTheFile_ShouldTakeTheNameAndLeaveTheUnitItsFile()
    {
        // Arrange
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("a.dat", new byte[] { 1, 2 });
        MakeFile(sut, "made.dat", [3]);
        using var held = sut.Open(Request("a.dat", FortranFileStatus.Old));

        // Act
        var unmounted = sut.Unmount("a.dat");
        var again = sut.Unmount("a.dat");
        var made = sut.Unmount("made.dat");

        // Assert: a file a program made is not the host's to unmount.
        (unmounted, again, made).ShouldBe((true, false, false));
        sut.Exists(Request("a.dat")).ShouldBeFalse();
        sut.GetNames().ShouldBe(["made.dat"]);
        held.Length.ShouldBe(2);
    }

    [Fact]
    public void Mount_WhenAFileOfTheNameIsThere_ShouldTakeItsPlace()
    {
        // Arrange
        var sut = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(sut, "a.dat", [1, 2, 3]);

        // Act
        sut.Mount("a.dat", new byte[] { 4 });

        // Assert
        sut.TryGetContents("a.dat", out var contents).ShouldBeTrue();
        contents.ShouldBe(new byte[] { 4 });
        Should.Throw<UnauthorizedAccessException>(() => sut.Delete(Request("a.dat")));
    }

    [Fact]
    public void Mount_WhenMemoryMayBeWritten_ShouldBeWrittenWhereItLiesAndBeFullPastIt()
    {
        // Arrange: an array, which mounts to be written.
        var bytes = Records(3);
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("table.dat", bytes);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [sut]));
        long value = -2, past = -4, read = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var written = Write(io, 2, &value);
        var full = Write(io, 4, &past);
        Read(io, 3, &read).ShouldBe(0);
        var beyond = Read(io, 4, &read);
        var deleted = io.Close(Caller, 11, status: "DELETE"u8);
        var replaced = io.Open(Caller, 12, file: "table.dat"u8, status: "REPLACE"u8, access: "DIRECT"u8, recl: 8);

        // Assert: the program's write is in the host's memory at once, and
        // the record past it finds the disk full.
        (written, full, beyond, deleted, replaced).ShouldBe((0, 28, 5002, 13, 13));
        BitConverter.ToInt64(bytes, 8).ShouldBe(-2L);
        read.ShouldBe(3000L);
        sut.Exists(Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public void Truncate_WhenAWritableMountIsMadeShorterAndLonger_ShouldKeepItsLengthWithinTheMemory()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("a.dat", bytes);
        using var file = sut.Open(Request("a.dat", FortranFileStatus.Old));

        // Act: cut to two bytes, grown to five, and written at seven.
        file.Truncate(2);
        var cut = (file.Length, file.Read(0, new byte[8]));
        file.Truncate(5);
        file.Write(7, [9]);
        sut.TryGetContents("a.dat", out var contents).ShouldBeTrue();
        var full = Should.Throw<IOException>(() => file.Truncate(9));
        var past = Should.Throw<IOException>(() => file.Write(6, [1, 2, 3]));

        // Assert: what lay past the cut is zeros when the file grows over
        // it again, and the host's memory holds what the file does.
        cut.ShouldBe((2L, 2));
        contents.ShouldBe(new byte[] { 1, 2, 0, 0, 0, 0, 0, 9 });
        bytes.ShouldBe(new byte[] { 1, 2, 0, 0, 0, 0, 0, 9 });
        (full.HResult, past.HResult, file.Length).ShouldBe((unchecked((int)0x80070070), unchecked((int)0x80070070), 8L));
    }

    [Fact]
    public void Write_WhenASequentialFileIsWrittenAgainShorter_ShouldTellTheHostTheLengthItEndsAt()
    {
        // Arrange: room for more than is written.
        var bytes = new byte[64];
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("log.txt", bytes);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [sut]));

        // Act: two lines, and one written over them from the start.
        io.Open(Caller, 11, file: "log.txt"u8, status: "OLD"u8).ShouldBe(0);
        WriteLine(io, "FIRST LINE"u8).ShouldBe(0);
        WriteLine(io, "SECOND LINE"u8).ShouldBe(0);
        io.Rewind(Caller, 11).ShouldBe(0);
        WriteLine(io, "ONE"u8).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        sut.TryGetContents("log.txt", out var contents).ShouldBeTrue();
        sut.TryOpenRead("log.txt", out var stream).ShouldBeTrue();
        long streamLength;
        int streamRead;
        using (stream)
        {
            streamLength = stream.Length;
            streamRead = stream.ReadAtLeast(new byte[64], 64, throwOnEndOfStream: false);
        }

        // Assert: the copy and the stream both end where the file does,
        // though the memory past it still holds what was written before.
        System.Text.Encoding.ASCII.GetString(contents).TrimEnd().ShouldBe("ONE");
        contents.Length.ShouldBeLessThan(64);
        (streamLength, streamRead).ShouldBe((contents.LongLength, contents.Length));
        bytes.AsSpan(contents.Length).ToArray().ShouldContain(b => b != 0);
    }

    // Records of 8 bytes, each its own number times a thousand.
    [Fact]
    public void Read_WhenAnotherThreadMakesAWritableMountLonger_ShouldSeeOnlyWhatWasWritten()
    {
        // Arrange: a mount cut to nothing, which records of 64 bytes, each
        // all of a byte of its number, then fill in order.
        const int Length = 64;
        const int Count = 16_000;
        var sut = new MemoryFileProvider(FortranHeap.Native);
        sut.Mount("growing", new Memory<byte>(new byte[Length * Count]));
        using var writer = sut.Open(Request("growing", FortranFileStatus.Old));
        using var reader = sut.Open(Request("growing", FortranFileStatus.Old));
        writer.Truncate(0);
        var isReading = 0;
        var isDone = 0;
        var writing = new Thread(() =>
        {
            Span<byte> record = stackalloc byte[Length];
            SpinWait.SpinUntil(() => Volatile.Read(ref isReading) != 0);
            for (var number = 0; number < Count; number++)
            {
                record.Fill(MakeByte(number));
                writer.Write((long)number * Length, record);
            }

            Volatile.Write(ref isDone, 1);
        });

        // Act: the reader reads the last record the file has, which is the
        // one most lately written.
        var wrong = 0;
        Span<byte> seen = stackalloc byte[Length];
        writing.Start();
        Volatile.Write(ref isReading, 1);
        while (Volatile.Read(ref isDone) == 0)
        {
            var number = (int)(reader.Length / Length) - 1;
            if (number >= 0 && (reader.Read((long)number * Length, seen) != Length || seen.IndexOfAnyExcept(MakeByte(number)) >= 0))
            {
                wrong++;
            }
        }

        writing.Join();

        // Assert
        (wrong, reader.Length).ShouldBe((0, (long)Length * Count));
    }

    private static byte MakeByte(int number) => (byte)((number % 255) + 1);

    private static byte[] Records(int count)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * 1000L).ShouldBeTrue();
        }

        return bytes;
    }

    private static int Read(FortranIOContext io, int record, long* value)
    {
        io.ReadUnformatted(Caller, 11, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int WriteLine(FortranIOContext io, ReadOnlySpan<byte> line)
    {
        io.WriteFormatted(Caller, 11, "(A)"u8);
        fixed (byte* text = line)
        {
            io.Write(text, line.Length);
        }

        return io.EndWrite();
    }

    private static int Write(FortranIOContext io, int record, long* value)
    {
        io.WriteUnformatted(Caller, 11, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
