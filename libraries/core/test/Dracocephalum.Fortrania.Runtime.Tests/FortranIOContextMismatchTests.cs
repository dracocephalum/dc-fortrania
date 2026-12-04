using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A statement that does not fit how its unit was opened. The status
/// values are the reference compiler's, each measured: 5001 where the
/// statement has what the unit cannot take, a format or none, or a record
/// number; 5003 where it lacks the record number direct access needs. A
/// format on the wrong side comes first.
/// </summary>
public unsafe class FortranIOContextMismatchTests
{
    [Theory]
    [InlineData("DIRECT", "UNFORMATTED", false, false, 5003)]
    [InlineData("DIRECT", "UNFORMATTED", true, true, 5001)]
    [InlineData("DIRECT", "UNFORMATTED", true, false, 5001)]
    [InlineData("DIRECT", "FORMATTED", false, true, 5001)]
    [InlineData("DIRECT", "FORMATTED", false, false, 5001)]
    [InlineData("DIRECT", "FORMATTED", true, false, 5003)]
    [InlineData("SEQUENTIAL", "FORMATTED", false, false, 5001)]
    [InlineData("SEQUENTIAL", "FORMATTED", true, true, 5001)]
    [InlineData("SEQUENTIAL", "FORMATTED", false, true, 5001)]
    [InlineData("SEQUENTIAL", "UNFORMATTED", true, false, 5001)]
    [InlineData("SEQUENTIAL", "UNFORMATTED", false, true, 5001)]
    [InlineData("SEQUENTIAL", "UNFORMATTED", true, true, 5001)]
    public void Write_WhenTheStatementDoesNotFitTheUnit_ShouldGiveTheReferenceCompilersNumber(string access, string form, bool hasFormat, bool hasRecord, int expected)
    {
        // Arrange
        using var io = Open(access, form);

        // Act
        Begin(io, hasFormat, hasRecord, isRead: false);
        var status = io.EndWrite();

        // Assert
        status.ShouldBe(expected);
    }

    [Theory]
    [InlineData("DIRECT", "UNFORMATTED", false, false, 5003)]
    [InlineData("DIRECT", "UNFORMATTED", true, true, 5001)]
    [InlineData("DIRECT", "FORMATTED", false, true, 5001)]
    [InlineData("DIRECT", "FORMATTED", true, false, 5003)]
    [InlineData("SEQUENTIAL", "FORMATTED", false, false, 5001)]
    [InlineData("SEQUENTIAL", "UNFORMATTED", true, false, 5001)]
    public void Read_WhenTheStatementDoesNotFitTheUnit_ShouldGiveTheReferenceCompilersNumber(string access, string form, bool hasFormat, bool hasRecord, int expected)
    {
        // Arrange
        using var io = Open(access, form);

        // Act
        Begin(io, hasFormat, hasRecord, isRead: true);
        var status = io.EndRead();

        // Assert
        status.ShouldBe(expected);
    }

    [Fact]
    public void WriteList_WhenTheUnitIsNotOneForTextInSequence_ShouldGiveTheNumberOfAFormattedStatement()
    {
        // Arrange
        using var direct = Open("DIRECT", "FORMATTED");
        using var unformatted = Open("SEQUENTIAL", "UNFORMATTED");

        // Act
        direct.WriteList(Caller, 11);
        var onDirect = direct.EndWrite();
        unformatted.WriteList(Caller, 11);
        var onUnformatted = unformatted.EndWrite();

        // Assert
        (onDirect, onUnformatted).ShouldBe((5003, 5001));
    }

    private static FortranIOContext Open(string access, string form)
    {
        var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", new MemoryStream(new byte[16]));
        var isDirect = access == "DIRECT";
        io.Open(Caller, 11, file: "memory"u8, access: System.Text.Encoding.ASCII.GetBytes(access), form: System.Text.Encoding.ASCII.GetBytes(form), recl: isDirect ? 8 : null).ShouldBe(0);
        return io;
    }

    private static void Begin(FortranIOContext io, bool hasFormat, bool hasRecord, bool isRead)
    {
        switch (hasFormat, hasRecord, isRead)
        {
            case (true, true, true): io.ReadFormatted(Caller, 11, "(I2)"u8, record: 1); break;
            case (true, true, false): io.WriteFormatted(Caller, 11, "(I2)"u8, record: 1); break;
            case (true, false, true): io.ReadFormatted(Caller, 11, "(I2)"u8); break;
            case (true, false, false): io.WriteFormatted(Caller, 11, "(I2)"u8); break;
            case (false, true, true): io.ReadUnformatted(Caller, 11, record: 1); break;
            case (false, true, false): io.WriteUnformatted(Caller, 11, record: 1); break;
            case (false, false, true): io.ReadUnformatted(Caller, 11); break;
            default: io.WriteUnformatted(Caller, 11); break;
        }
    }
}
