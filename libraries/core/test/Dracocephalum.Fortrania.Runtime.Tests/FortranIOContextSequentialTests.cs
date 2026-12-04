using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Unformatted records in sequence. The bytes and the status values
/// expected here are the reference compiler's for the same statements on a
/// machine of this byte order, except where a test says the runtime goes
/// its own way.
/// </summary>
public unsafe class FortranIOContextSequentialTests
{
    // What the reference compiler writes for WRITE (u) 42, D, 'HELLO' with
    // D of 1.5, -2.25 and 3, then WRITE (u), then WRITE (u) 7.
    private static readonly byte[] Reference =
    [
        0x21, 0, 0, 0,
        0x2a, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0xf8, 0x3f,
        0, 0, 0, 0, 0, 0, 0x02, 0xc0,
        0, 0, 0, 0, 0, 0, 0x08, 0x40,
        (byte)'H', (byte)'E', (byte)'L', (byte)'L', (byte)'O',
        0x21, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0,
        4, 0, 0, 0, 7, 0, 0, 0, 4, 0, 0, 0,
    ];

    [Fact]
    public void WriteUnformatted_WhenRecordsAreWrittenInSequence_ShouldLayThemOutAsTheReferenceCompilerDoes()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream);
        var number = 42;
        double* values = stackalloc double[] { 1.5, -2.25, 3 };
        var seven = 7;

        // Act
        io.WriteUnformatted(Caller, 11);
        io.Put(&number, 4, 4);
        io.Put(values, 24, 8);
        fixed (byte* text = "HELLO"u8)
        {
            io.Put(text, 5, 1);
        }

        var first = io.EndWrite();
        io.WriteUnformatted(Caller, 11);
        var second = io.EndWrite();
        io.WriteUnformatted(Caller, 11);
        io.Put(&seven, 4, 4);
        var third = io.EndWrite();

        // Assert
        (first, second, third).ShouldBe((0, 0, 0));
        stream.ToArray().ShouldBe(Reference);
    }

    [Fact]
    public void ReadUnformatted_WhenAFileOfTheReferenceCompilersIsRead_ShouldGiveItsItemsAndItsStatuses()
    {
        // Arrange
        using var io = Open(new MemoryStream(Reference.ToArray()));
        int number = 0, other = 0, again = 0;
        double* values = stackalloc double[3];
        byte* text = stackalloc byte[5];

        // Act
        io.ReadUnformatted(Caller, 11);
        io.Get(&number, 4, 4);
        io.Get(values, 24, 8);
        io.Get(text, 5, 1);
        var whole = io.EndRead();
        var pastEmpty = Read(io, &other, 4);
        io.ReadUnformatted(Caller, 11);
        io.Get(&other, 4, 4);
        io.Get(&again, 4, 4);
        var pastShort = io.EndRead();
        var atEnd = Read(io, &again, 4);
        var afterEnd = Read(io, &again, 4);
        var backOverEnd = io.Backspace(Caller, 11);
        var back = io.Backspace(Caller, 11);
        var reread = Read(io, &again, 4);

        // Assert
        whole.ShouldBe(0);
        (number, values[0], values[1], values[2]).ShouldBe((42, 1.5, -2.25, 3.0));
        new ReadOnlySpan<byte>(text, 5).ToArray().ShouldBe("HELLO"u8.ToArray());
        (pastEmpty, pastShort, other).ShouldBe((5016, 5016, 7));
        (atEnd, afterEnd, backOverEnd, back).ShouldBe((-1, 5008, 0, 0));
        (reread, again).ShouldBe((0, 7));
    }

    [Fact]
    public void ReadUnformatted_WhenItemsTakeLessThanTheRecord_ShouldPassOverTheRestAndSkipARecordWithNoItem()
    {
        // Arrange
        using var io = Open(new MemoryStream(Reference.ToArray()));
        int first = 0, last = 0;

        // Act
        var partial = Read(io, &first, 4);
        io.ReadUnformatted(Caller, 11);
        var skipped = io.EndRead();
        var third = Read(io, &last, 4);

        // Assert
        (partial, skipped, third).ShouldBe((0, 0, 0));
        (first, last).ShouldBe((42, 7));
    }

    [Fact]
    public void WriteUnformatted_WhenWrittenInTheMiddle_ShouldMakeTheRecordTheLastOfTheFile()
    {
        // Arrange
        var stream = new MemoryStream();
        stream.Write(Reference);
        using var io = Open(stream);
        int value = 99, read = 0;

        // Act
        io.ReadUnformatted(Caller, 11);
        io.EndRead().ShouldBe(0);
        io.WriteUnformatted(Caller, 11);
        io.Put(&value, 4, 4);
        var written = io.EndWrite();
        var afterWrite = Read(io, &read, 4);
        var backOverEnd = io.Backspace(Caller, 11);
        var stillAtEnd = Read(io, &read, 4);
        io.Backspace(Caller, 11).ShouldBe(0);
        io.Backspace(Caller, 11).ShouldBe(0);
        var reread = Read(io, &read, 4);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert
        (written, afterWrite, backOverEnd, stillAtEnd).ShouldBe((0, -1, 0, -1));
        (reread, read).ShouldBe((0, 99));
        stream.ToArray().ShouldBe([.. Reference.AsSpan(0, 41), 4, 0, 0, 0, 99, 0, 0, 0, 4, 0, 0, 0]);
    }

    [Fact]
    public void WriteUnformatted_WhenARecordIsLong_ShouldGrowWithItsItemsAndReadBackWholeOrInParts()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream);
        var items = new long[1000];
        for (var index = 0; index < items.Length; index++)
        {
            items[index] = index * 3L;
        }

        var whole = new long[10_000];
        var parts = new long[10_000];

        // Act
        io.WriteUnformatted(Caller, 11);
        fixed (long* source = items)
        {
            for (var round = 0; round < 10; round++)
            {
                io.Put(source, 8000, 8);
            }
        }

        var written = io.EndWrite();
        io.Rewind(Caller, 11).ShouldBe(0);
        int readWhole, readParts;
        fixed (long* target = whole)
        {
            readWhole = Read(io, target, 80_000);
        }

        io.Backspace(Caller, 11).ShouldBe(0);
        fixed (long* target = parts)
        {
            io.ReadUnformatted(Caller, 11);
            io.Get(target, 8, 8);
            io.Get(target + 1, 79_992, 8);
            readParts = io.EndRead();
        }

        // Assert
        (written, readWhole, readParts).ShouldBe((0, 0, 0));
        stream.Length.ShouldBe(80_008);
        whole.AsSpan(9000).ToArray().ShouldBe(items);
        parts.ShouldBe(whole);
    }

    [Theory]
    [InlineData(new byte[] { 8, 0, 0, 0, 1, 0, 0, 0 }, 5017)]
    [InlineData(new byte[] { 4, 0 }, 5009)]
    public void ReadUnformatted_WhenTheFileIsCutShort_ShouldSaySoAsTheReferenceCompilerDoes(byte[] file, int expected)
    {
        // Arrange
        using var io = Open(new MemoryStream(file));
        long value = 0;

        // Act
        var status = Read(io, &value, 8);

        // Assert
        status.ShouldBe(expected);
    }

    /// <summary>
    /// The reference compiler reads such a record as a piece of one of two
    /// gigabytes or more, and gives the operating system's number when it
    /// steps back over a count that cannot be right; the runtime gives the
    /// number of a file that is not laid out as it should be for both.
    /// </summary>
    [Fact]
    public void ReadUnformatted_WhenACountCannotBeOne_ShouldRefuseTheReadAndTheStepBack()
    {
        // Arrange
        using var negative = Open(new MemoryStream([0xfc, 0xff, 0xff, 0xff, 1, 0, 0, 0, 0xfc, 0xff, 0xff, 0xff]));
        using var wrongAfter = Open(new MemoryStream([4, 0, 0, 0, 5, 0, 0, 0, 9, 0, 0, 0]));
        int value = 0;

        // Act
        var read = Read(negative, &value, 4);
        var forward = Read(wrongAfter, &value, 4);
        var back = wrongAfter.Backspace(Caller, 11);

        // Assert
        (read, forward, value, back).ShouldBe((5009, 0, 5, 5009));
    }

    [Fact]
    public void ReadUnformatted_WhenTheUnitIsNotOneForRecordsInSequence_ShouldRefuse()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("direct", new MemoryStream(new byte[16]));
        io.Register("text", new MemoryStream());
        io.Register("fixed", new ReadOnlyMemory<byte>(Reference));
        io.Open(Caller, 11, file: "direct"u8, access: "DIRECT"u8, recl: 16).ShouldBe(0);
        io.Open(Caller, 12, file: "text"u8).ShouldBe(0);
        io.Open(Caller, 13, file: "fixed"u8, form: "UNFORMATTED"u8).ShouldBe(0);
        int value = 0;

        // Act & Assert
        Read(io, &value, 4, unit: 11).ShouldBe(5003);
        Read(io, &value, 4, unit: 12).ShouldBe(5001);
        Read(io, &value, 4, unit: 19).ShouldBe(5001);
        io.WriteUnformatted(Caller, 12);
        io.EndWrite().ShouldBe(5001);
        io.WriteUnformatted(Caller, 13);
        io.Put(&value, 4, 4);
        io.EndWrite().ShouldBe(13);
        Read(io, &value, 4, unit: 13).ShouldBe(0);
        value.ShouldBe(42);
    }

    private static FortranIOContext Open(MemoryStream stream)
    {
        var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", stream);
        io.Open(Caller, 11, file: "memory"u8, form: "UNFORMATTED"u8).ShouldBe(0);
        return io;
    }

    private static int Read(FortranIOContext io, void* address, int bytes, int unit = 11)
    {
        io.ReadUnformatted(Caller, unit);
        io.Get(address, bytes, 1);
        return io.EndRead();
    }
}
