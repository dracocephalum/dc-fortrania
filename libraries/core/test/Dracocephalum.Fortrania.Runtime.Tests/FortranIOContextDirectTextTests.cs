using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Text by record number. The bytes and the status values expected here
/// are the reference compiler's for the same statements, except where a
/// test says the runtime goes its own way.
/// </summary>
public unsafe class FortranIOContextDirectTextTests
{
    [Fact]
    public void WriteFormatted_WhenRecordsAreWrittenByNumber_ShouldFillEachWithBlanksAndEndNoLine()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream);

        // Act
        io.WriteFormatted(Caller, 11, "(I3)"u8, record: 3);
        io.Write(42);
        io.EndWrite().ShouldBe(0);
        Write(io, 1, "(A)", "ABCDEFGH").ShouldBe(0);
        io.WriteFormatted(Caller, 11, "(I2,/,I2)"u8, record: 5);
        io.Write(11);
        io.Write(22);
        io.EndWrite().ShouldBe(0);
        io.WriteFormatted(Caller, 11, "()"u8, record: 8);
        io.EndWrite().ShouldBe(0);

        // Assert: what the reference compiler's file holds, the records
        // never written zeros.
        Encoding.ASCII.GetString(stream.ToArray()).ShouldBe(
            "ABCDEFGH" + Zeros(8) + " 42     " + Zeros(8) + "11      " + "22      " + Zeros(8) + "        ");
    }

    [Fact]
    public void ReadFormatted_WhenARecordIsReadByNumber_ShouldTakeBlanksPastItsEndAndTheNextRecordAfterASlash()
    {
        // Arrange
        using var io = Open(new MemoryStream(Encoding.ASCII.GetBytes(" 42     " + "11      " + "22      " + "ABCDEFGH" + "12")));
        int first = -1, second = -1, third = -1, fourth = -1;
        byte* text = stackalloc byte[12];

        // Act
        io.ReadFormatted(Caller, 11, "(I6,I6)"u8, record: 1);
        io.Read(&first);
        io.Read(&second);
        var pastEnd = io.EndRead();
        io.ReadFormatted(Caller, 11, "(I2,/,I2)"u8, record: 2);
        io.Read(&third);
        io.Read(&fourth);
        var slash = io.EndRead();
        io.ReadFormatted(Caller, 11, "(A)"u8, record: 5);
        io.Read(text, 12);
        var cutShort = io.EndRead();

        // Assert
        (pastEnd, first, second).ShouldBe((0, 42, 0));
        (slash, third, fourth).ShouldBe((0, 11, 22));
        cutShort.ShouldBe(0);
        Encoding.ASCII.GetString(text, 12).ShouldBe("12          ");
    }

    /// <summary>
    /// The reference compiler reads such zeros as the number 0; the runtime
    /// says they are no number, as it does of any other bytes that are none.
    /// </summary>
    [Fact]
    public void ReadFormatted_WhenARecordWasNeverWritten_ShouldGiveItsZerosAsTextAndRefuseThemAsANumber()
    {
        // Arrange
        using var io = Open(new MemoryStream(new byte[16]));
        int number = 7;
        byte* text = stackalloc byte[2];

        // Act
        io.ReadFormatted(Caller, 11, "(I2)"u8, record: 1);
        io.Read(&number);
        var asNumber = io.EndRead();
        io.ReadFormatted(Caller, 11, "(A2)"u8, record: 2);
        io.Read(text, 2);
        var asText = io.EndRead();

        // Assert
        (asNumber, number).ShouldBe((5010, 7));
        (asText, text[0], text[1]).ShouldBe((0, (byte)0, (byte)0));
    }

    [Theory]
    [InlineData(0, 5002)]
    [InlineData(-3, 5002)]
    [InlineData(4, 5002)]
    [InlineData(40, 5002)]
    public void ReadFormatted_WhenThereIsNoSuchRecord_ShouldSaySo(int record, int expected)
    {
        // Arrange
        using var io = Open(new MemoryStream(Encoding.ASCII.GetBytes("one     two     three   ")));
        int value = 7;

        // Act
        io.ReadFormatted(Caller, 11, "(I2)"u8, record);
        io.Read(&value);
        var status = io.EndRead();

        // Assert
        status.ShouldBe(expected);
        value.ShouldBe(7);
    }

    /// <summary>
    /// The reference compiler gives status 0 for a slash that moves past
    /// the last record, and blanks for what is read there; the runtime
    /// says there is no such record, as it does for one named by number.
    /// </summary>
    [Fact]
    public void ReadFormatted_WhenASlashMovesPastTheLastRecord_ShouldSayThereIsNoSuchRecord()
    {
        // Arrange
        using var io = Open(new MemoryStream(Encoding.ASCII.GetBytes("11      ")));
        int first = 0, second = 7;

        // Act
        io.ReadFormatted(Caller, 11, "(I2,/,I2)"u8, record: 1);
        io.Read(&first);
        io.Read(&second);
        var status = io.EndRead();

        // Assert
        (status, first, second).ShouldBe((5002, 11, 7));
    }

    [Fact]
    public void WriteFormatted_WhenARecordIsLongerThanTheUnits_ShouldGiveTheEndOfTheRecordAndWriteNothingOfIt()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream);

        // Act
        var whole = Write(io, 1, "(A)", "ABCDEFGH");
        var tooLong = Write(io, 1, "(A)", "abcdefghi");
        io.WriteFormatted(Caller, 11, "(I2,/,A)"u8, record: 2);
        io.Write(33);
        fixed (byte* text = "abcdefghi"u8)
        {
            io.Write(text, 9);
        }

        var secondTooLong = io.EndWrite();

        // Assert: the record before the slash is written, as the reference
        // compiler writes it; of the one too long it leaves a part, and
        // the runtime nothing.
        (whole, tooLong, secondTooLong).ShouldBe((0, -2, -2));
        Encoding.ASCII.GetString(stream.ToArray()).ShouldBe("ABCDEFGH" + "33      ");
    }

    [Fact]
    public void WriteFormatted_WhenTheUnitIsNotOneForTextByRecord_ShouldRefuse()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("text", new MemoryStream());
        io.Register("records", new MemoryStream(new byte[16]));
        io.Register("fixed", new ReadOnlyMemory<byte>(Encoding.ASCII.GetBytes("12      ")));
        io.Open(Caller, 11, file: "text"u8).ShouldBe(0);
        io.Open(Caller, 12, file: "records"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        io.Open(Caller, 13, file: "fixed"u8, access: "DIRECT"u8, form: "FORMATTED"u8, recl: 8).ShouldBe(0);
        int value = 0;

        // Act & Assert
        Write(io, 1, "(A)", "X", unit: 11).ShouldBe(5001);
        Write(io, 1, "(A)", "X", unit: 12).ShouldBe(5001);
        Write(io, 1, "(A)", "X", unit: 19).ShouldBe(5001);
        Write(io, 1, "(A)", "X", unit: 13).ShouldBe(13);
        io.ReadFormatted(Caller, 12, "(I2)"u8, record: 1);
        io.EndRead().ShouldBe(5001);
        io.ReadFormatted(Caller, 13, "(I2)"u8, record: 1);
        io.Read(&value);
        io.EndRead().ShouldBe(0);
        value.ShouldBe(12);
        io.CurrentRecord.ShouldBe(1);
    }

    private static FortranIOContext Open(MemoryStream stream)
    {
        var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", stream);
        io.Open(Caller, 11, file: "memory"u8, access: "DIRECT"u8, form: "FORMATTED"u8, recl: 8).ShouldBe(0);
        return io;
    }

    private static int Write(FortranIOContext io, int record, string format, string text, int unit = 11)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        io.WriteFormatted(Caller, unit, Encoding.ASCII.GetBytes(format), record);
        fixed (byte* first = bytes)
        {
            io.Write(first, bytes.Length);
        }

        return io.EndWrite();
    }

    private static string Zeros(int count) => new('\0', count);
}
