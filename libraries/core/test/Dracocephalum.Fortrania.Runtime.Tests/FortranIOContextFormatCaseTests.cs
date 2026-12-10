using System.Globalization;
using System.Text;
using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Formats set against what the reference compiler's library writes, for
/// cases that are made and not written: every value of a list with every
/// format of another. A file under <c>FormatCases</c> has one case a line,
/// the format, the type, the value's bits or its text, and the field the
/// reference compiler's program wrote, or an exclamation mark where its
/// statement failed.
/// </summary>
public unsafe class FortranIOContextFormatCaseTests
{
    private const int FieldLength = 40;

    [Theory]
    [InlineData("general.txt")]
    [InlineData("general-limits.txt")]
    [InlineData("signs-tabs-engineering.txt")]
    public void WriteFormatted_WhenAValueIsWrittenWithAFormat_ShouldWriteWhatTheReferenceCompilerWrites(string file)
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var differing = new List<string>();
        var count = 0;

        // Act
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "FormatCases", file)))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('~');
            var written = Write(io, parts[0], parts[1], parts[2]);
            count++;
            if (written != parts[3])
            {
                differing.Add($"{parts[0]} {parts[1]} {parts[2]}: {parts[3]} and here {written}");
            }
        }

        // Assert
        count.ShouldBeGreaterThan(0);
        differing.ShouldBeEmpty();
    }

    [Fact]
    public void WriteFormatted_WhenTheReferenceCompilerDepartsFromTheRule_ShouldWriteWhatTheRuleGivesForTheExactValue()
    {
        // Arrange: G and EN for numbers within a bit of a limit, where the
        // reference compiler's library works the limit out in floating
        // point. The file has what the rule gives, and what that compiler
        // wrote after it.
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var differing = new List<string>();
        var asTheReference = new List<string>();

        // Act
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "FormatCases", "exact-where-the-reference-departs.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('~');
            var written = Write(io, parts[0], parts[1], parts[2]);
            if (written != parts[3])
            {
                differing.Add($"{parts[0]} {parts[1]} {parts[2]}: {parts[3]} and here {written}");
            }

            if (written == parts[4])
            {
                asTheReference.Add(line);
            }
        }

        // Assert
        differing.ShouldBeEmpty();
        asTheReference.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("blank-reads.txt")]
    [InlineData("tab-reads.txt")]
    public void ReadFormatted_WhenAFieldIsReadWithAFormat_ShouldReadWhatTheReferenceCompilerReads(string file)
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var differing = new List<string>();
        var count = 0;

        // Act
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "FormatCases", file)))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('~');
            var read = Read(io, parts[0], parts[1], parts[2][1..^1]);
            count++;
            if (read != parts[3])
            {
                differing.Add($"{parts[0]} {parts[1]} {parts[2]}: {parts[3]} and here {read}");
            }
        }

        // Assert
        count.ShouldBeGreaterThan(0);
        differing.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("  12345", "(G7.2)", 123.45)]
    [InlineData(" 1.5E2 ", "(G7.2)", 150.0)]
    [InlineData("  12345", "(2PG7.2)", 1.2344999999999999)]
    [InlineData("   2.25", "(ES7.1)", 2.25)]
    [InlineData("  12345", "(1PF7.2)", 12.345000000000001)]
    public void ReadFormatted_WhenANumberIsReadWithGOrES_ShouldReadItAsFDoes(string record, string format, double expected)
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var bytes = Encoding.ASCII.GetBytes(record);
        double value;

        // Act
        fixed (byte* first = bytes)
        {
            io.ReadFormatted(first, bytes.Length, 1, Encoding.ASCII.GetBytes(format));
            io.Read(&value);
        }

        // Assert
        io.EndRead().ShouldBe(0);
        value.ShouldBe(expected);
    }

    [Fact]
    public void ReadFormatted_WhenAValueThatIsNoNumberIsReadWithG_ShouldReadItAsItsOwnLetterDoes()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var bytes = Encoding.ASCII.GetBytes("  -17  T  abcdefgh");
        var text = new byte[6];
        int number;
        int answer;

        // Act
        fixed (byte* first = bytes, taken = text)
        {
            io.ReadFormatted(first, bytes.Length, 1, "(G5,G5,G6)"u8);
            io.Read(&number);
            io.ReadLogical(&answer);
            io.Read(taken, text.Length);
        }

        // Assert
        io.EndRead().ShouldBe(0);
        number.ShouldBe(-17);
        answer.ShouldBe(1);
        Encoding.ASCII.GetString(text).ShouldBe("abcdef");
    }

    [Fact]
    public void WriteFormatted_WhenAValueThatIsNoNumberIsWrittenWithG_ShouldWriteItAsItsOwnLetterDoes()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());
        var field = new byte[16];
        var text = "abc"u8.ToArray();

        // Act
        fixed (byte* first = field, given = text)
        {
            io.WriteFormatted(first, field.Length, 1, "(G5,G4,G7.2)"u8);
            io.Write(given, text.Length);
            io.Write(true);
            io.Write(-42);
        }

        // Assert
        io.EndWrite().ShouldBe(0);
        Encoding.ASCII.GetString(field).ShouldBe("  abc   T    -42");
    }

    // What is read from a field: an integer as it is written, a number of
    // double precision as its bits, or an exclamation mark where the
    // statement failed.
    private static string Read(FortranIOContext io, string format, string kind, string field)
    {
        var bytes = Encoding.ASCII.GetBytes(field);
        int whole;
        double number;
        fixed (byte* first = bytes)
        {
            io.ReadFormatted(first, bytes.Length, 1, Encoding.ASCII.GetBytes("(" + format + ")"));
            if (kind == "I")
            {
                io.Read(&whole);
                return io.EndRead() == 0 ? whole.ToString(CultureInfo.InvariantCulture) : "!";
            }

            io.Read(&number);
            return io.EndRead() == 0 ? BitConverter.DoubleToInt64Bits(number).ToString("X16", CultureInfo.InvariantCulture) : "!";
        }
    }

    // The field a value is written into, in brackets so that its blanks
    // show, or an exclamation mark where the statement failed.
    private static string Write(FortranIOContext io, string format, string kind, string value)
    {
        var field = stackalloc byte[FieldLength];
        new Span<byte>(field, FieldLength).Fill((byte)' ');
        io.WriteFormatted(field, FieldLength, 1, Encoding.ASCII.GetBytes("(" + format + ")"));
        switch (kind)
        {
            case "D":
                io.Write(BitConverter.Int64BitsToDouble(long.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                break;
            case "R":
                io.Write(BitConverter.Int32BitsToSingle(int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                break;
            case "I":
                io.Write(int.Parse(value, CultureInfo.InvariantCulture));
                break;
            default:
                io.Write(value == ".TRUE.");
                break;
        }

        return io.EndWrite() == 0 ? "[" + Encoding.ASCII.GetString(field, FieldLength) + "]" : "!";
    }
}
