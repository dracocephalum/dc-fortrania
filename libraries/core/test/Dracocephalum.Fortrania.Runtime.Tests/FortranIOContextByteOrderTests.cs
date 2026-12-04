using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Unformatted files of the other byte order. The bytes expected here are
/// the reference compiler's for the same statements with
/// <c>CONVERT='BIG_ENDIAN'</c>, and the tests are written for a machine
/// that puts the least significant byte first, as every machine they run
/// on does.
/// </summary>
public unsafe class FortranIOContextByteOrderTests
{
    // What the reference compiler writes, most significant byte first, for
    // WRITE (u) 42, D, 'ABC', H, 2.5, .TRUE. with D of 1.5 and -2.25 and H
    // two integers of two bytes, 258 and -2, and then WRITE (u).
    private static readonly byte[] Reference =
    [
        0, 0, 0, 0x23,
        0, 0, 0, 0x2a,
        0x3f, 0xf8, 0, 0, 0, 0, 0, 0,
        0xc0, 0x02, 0, 0, 0, 0, 0, 0,
        (byte)'A', (byte)'B', (byte)'C',
        0x01, 0x02, 0xff, 0xfe,
        0x40, 0x20, 0, 0,
        0, 0, 0, 1,
        0, 0, 0, 0x23,
        0, 0, 0, 0, 0, 0, 0, 0,
    ];

    [Fact]
    public void WriteUnformatted_WhenTheFileIsOfTheOtherOrder_ShouldTurnEachNumberAndTheCountsRoundAndLeaveText()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream, convert: "BIG_ENDIAN");
        var number = 42;
        double* values = stackalloc double[] { 1.5, -2.25 };
        short* halves = stackalloc short[] { 258, -2 };
        var real = 2.5f;
        var logical = 1;

        // Act
        io.WriteUnformatted(Caller, 11);
        io.Put(&number, 4, 4);
        io.Put(values, 16, 8);
        fixed (byte* text = "ABC"u8)
        {
            io.Put(text, 3, 1);
        }

        io.Put(halves, 4, 2);
        io.Put(&real, 4, 4);
        io.Put(&logical, 4, 4);
        var first = io.EndWrite();
        io.WriteUnformatted(Caller, 11);
        var second = io.EndWrite();

        // Assert
        (first, second).ShouldBe((0, 0));
        stream.ToArray().ShouldBe(Reference);
        (number, values[0], halves[0]).ShouldBe((42, 1.5, (short)258));
    }

    [Fact]
    public void ReadUnformatted_WhenTheFileIsOfTheOtherOrder_ShouldGiveItsNumbersAndStepBackByItsCounts()
    {
        // Arrange
        using var io = Open(new MemoryStream(Reference.ToArray()), convert: "big_endian");
        int number = 0, again = 0, logical = 0;
        double* values = stackalloc double[2];
        byte* text = stackalloc byte[3];
        short* halves = stackalloc short[2];
        float real = 0;

        // Act
        io.ReadUnformatted(Caller, 11);
        io.Get(&number, 4, 4);
        io.Get(values, 16, 8);
        io.Get(text, 3, 1);
        io.Get(halves, 4, 2);
        io.Get(&real, 4, 4);
        io.Get(&logical, 4, 4);
        var read = io.EndRead();
        io.ReadUnformatted(Caller, 11);
        var empty = io.EndRead();
        io.Backspace(Caller, 11).ShouldBe(0);
        io.Backspace(Caller, 11).ShouldBe(0);
        io.ReadUnformatted(Caller, 11);
        io.Get(&again, 4, 4);
        var reread = io.EndRead();

        // Assert
        (read, empty, reread).ShouldBe((0, 0, 0));
        (number, values[0], values[1], real, logical, again).ShouldBe((42, 1.5, -2.25, 2.5f, 1, 42));
        (halves[0], halves[1]).ShouldBe(((short)258, (short)-2));
        new ReadOnlySpan<byte>(text, 3).ToArray().ShouldBe("ABC"u8.ToArray());
    }

    [Fact]
    public void ReadUnformatted_WhenARecordByNumberIsOneItemOrSeveral_ShouldTurnEachRoundOnce()
    {
        // Arrange: what the reference compiler writes for a record of 16
        // bytes, 42, 1.5 and 'ABC', with CONVERT='SWAP'.
        byte[] record = [0, 0, 0, 0x2a, 0x3f, 0xf8, 0, 0, 0, 0, 0, 0, (byte)'A', (byte)'B', (byte)'C', 0];
        using var stream = new MemoryStream();
        using var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", stream);
        io.Open(Caller, 11, file: "memory"u8, access: "DIRECT"u8, recl: 16, convert: "SWAP"u8).ShouldBe(0);
        var number = 42;
        var value = 1.5;
        int readNumber = 0;
        double readValue = 0;
        int* whole = stackalloc int[4];

        // Act
        io.WriteUnformatted(Caller, 11, record: 1);
        io.Put(&number, 4, 4);
        io.Put(&value, 8, 8);
        fixed (byte* text = "ABC"u8)
        {
            io.Put(text, 3, 1);
        }

        io.EndWrite().ShouldBe(0);
        io.ReadUnformatted(Caller, 11, record: 1);
        io.Get(&readNumber, 4, 4);
        io.Get(&readValue, 8, 8);
        io.EndRead().ShouldBe(0);
        io.ReadUnformatted(Caller, 11, record: 1);
        io.Get(whole, 16, 4);
        io.EndRead().ShouldBe(0);

        // Assert
        stream.ToArray().ShouldBe(record);
        (readNumber, readValue, whole[0]).ShouldBe((42, 1.5, 42));
    }

    [Theory]
    [InlineData(FortranByteOrder.BigEndian, "LITTLE_ENDIAN", FortranByteOrder.LittleEndian, FortranByteOrder.LittleEndian, true)]
    [InlineData(FortranByteOrder.LittleEndian, "BIG_ENDIAN", FortranByteOrder.BigEndian, FortranByteOrder.BigEndian, false)]
    [InlineData(FortranByteOrder.Default, "BIG_ENDIAN", FortranByteOrder.LittleEndian, FortranByteOrder.LittleEndian, true)]
    [InlineData(FortranByteOrder.Default, "SWAP", FortranByteOrder.LittleEndian, FortranByteOrder.LittleEndian, true)]
    [InlineData(FortranByteOrder.Default, "NATIVE", FortranByteOrder.BigEndian, FortranByteOrder.BigEndian, false)]
    [InlineData(FortranByteOrder.Default, "", FortranByteOrder.BigEndian, FortranByteOrder.LittleEndian, true)]
    [InlineData(FortranByteOrder.Default, "", FortranByteOrder.LittleEndian, FortranByteOrder.BigEndian, false)]
    [InlineData(FortranByteOrder.Default, "", FortranByteOrder.Default, FortranByteOrder.BigEndian, true)]
    [InlineData(FortranByteOrder.Default, "", FortranByteOrder.Default, FortranByteOrder.Default, false)]
    public void Open_WhenSeveralSayAByteOrder_ShouldTakeTheFilesThenTheStatementsThenTheContextsThenTheSharedOne(
        FortranByteOrder ofFile, string convert, FortranByteOrder ofContext, FortranByteOrder ofShared, bool isBigEndian)
    {
        // Arrange
        var provider = new OrderedFileProvider(ofFile);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(OrderedFileProvider), ByteOrder = ofShared }, providers: [provider])) { ByteOrder = ofContext };
        io.Open(Caller, 11, file: "file"u8, form: "UNFORMATTED"u8, convert: System.Text.Encoding.ASCII.GetBytes(convert)).ShouldBe(0);
        var number = 1;

        // Act
        io.WriteUnformatted(Caller, 11);
        io.Put(&number, 4, 4);
        io.EndWrite().ShouldBe(0);

        // Assert
        provider.Stream.ToArray().ShouldBe(isBigEndian ? [0, 0, 0, 4, 0, 0, 0, 1, 0, 0, 0, 4] : [4, 0, 0, 0, 1, 0, 0, 0, 4, 0, 0, 0]);
        provider.Asked.ShouldBe(convert switch
        {
            "BIG_ENDIAN" or "SWAP" => FortranByteOrder.BigEndian,
            "LITTLE_ENDIAN" or "NATIVE" => FortranByteOrder.LittleEndian,
            _ => FortranByteOrder.Default,
        });
    }

    /// <summary>
    /// The reference compiler stops the program for a value of
    /// <c>CONVERT</c> it does not know, whether or not the statement asks
    /// for its status; the runtime gives the status of any other value it
    /// does not know.
    /// </summary>
    [Fact]
    public void Open_WhenConvertIsNoOrderOrComesTooLate_ShouldRefuseTheOneAndPassOverTheOther()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", stream);
        io.Register("text", new MemoryStream());
        var number = 1;

        // Act
        var unknown = io.Open(Caller, 11, file: "memory"u8, form: "UNFORMATTED"u8, convert: "MIDDLE"u8);
        var opened = io.Open(Caller, 11, file: "memory"u8, form: "UNFORMATTED"u8, convert: "BIG_ENDIAN"u8);
        var again = io.Open(Caller, 11, file: "memory"u8, convert: "LITTLE_ENDIAN"u8);
        io.WriteUnformatted(Caller, 11);
        io.Put(&number, 4, 4);
        io.EndWrite().ShouldBe(0);
        var asText = io.Open(Caller, 12, file: "text"u8, convert: "BIG_ENDIAN"u8);
        io.WriteFormatted(Caller, 12, "(I2)"u8);
        io.Write(42);
        io.EndWrite().ShouldBe(0);

        // Assert: the unit keeps the order it was opened with, as with the
        // reference compiler, and text has none.
        (unknown, opened, again, asText).ShouldBe((5002, 0, 0, 0));
        stream.ToArray().ShouldBe([0, 0, 0, 4, 0, 0, 0, 1, 0, 0, 0, 4]);
    }

    /// <summary>
    /// The reference compiler reads what there is of such a record, and
    /// fails only an item past the file's end; the runtime fetches a record
    /// whole and so fails the first item, with the same number.
    /// </summary>
    [Fact]
    public void ReadUnformatted_WhenAFileOfTheOtherOrderIsReadAsTheMachines_ShouldSayTheFileIsCutShortAndFetchNothing()
    {
        // Arrange: the first count reads as 587,202,560.
        using var io = Open(new MemoryStream(Reference.ToArray()), convert: string.Empty);
        int number = 7;

        // Act
        io.ReadUnformatted(Caller, 11);
        io.Get(&number, 4, 4);
        var status = io.EndRead();

        // Assert
        (status, number).ShouldBe((5017, 7));
        io.LastError!.ShouldContain("other byte order");
    }

    [Fact]
    public void Put_WhenAnItemsPartsAreOfAnUnusualSize_ShouldTurnEachRoundAllTheSame()
    {
        // Arrange
        using var stream = new MemoryStream();
        using var io = Open(stream, convert: "BIG_ENDIAN");
        byte* parts = stackalloc byte[] { 1, 2, 3, 4, 5, 6 };

        // Act
        io.WriteUnformatted(Caller, 11);
        io.Put(parts, 6, 3);
        io.EndWrite().ShouldBe(0);

        // Assert
        stream.ToArray().AsSpan(4, 6).ToArray().ShouldBe([3, 2, 1, 6, 5, 4]);
    }

    [Fact]
    public void ByteOrder_WhenAFileIsPutAroundAnother_ShouldBeTheInnerOnesAndAContextsItsOptions()
    {
        // Arrange
        using var inner = new StreamFile(new MemoryStream()) { ByteOrder = FortranByteOrder.BigEndian };

        // Act
        using var outer = new Wrapper(inner);
        using var context = new FortranContext(new FortranContextOptions { ByteOrder = FortranByteOrder.BigEndian }, FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        outer.ByteOrder.ShouldBe(FortranByteOrder.BigEndian);
        context.IO.ByteOrder.ShouldBe(FortranByteOrder.BigEndian);
        TestFortran.CreateIO().ByteOrder.ShouldBe(FortranByteOrder.Default);
    }

    private static FortranIOContext Open(MemoryStream stream, string convert)
    {
        var io = new FortranIOContext(TestFortran.CreateIO());
        io.Register("memory", stream);
        io.Open(Caller, 11, file: "memory"u8, form: "UNFORMATTED"u8, convert: System.Text.Encoding.ASCII.GetBytes(convert)).ShouldBe(0);
        return io;
    }

    private sealed class Wrapper(FortranFile inner) : DelegatingFortranFile(inner);

    // Gives one file, over a stream a test can look into, that says the
    // byte order it was told to, and remembers the order it was asked for.
    private sealed class OrderedFileProvider(FortranByteOrder order) : IFortranFileProvider
    {
        public MemoryStream Stream { get; } = new();

        public FortranByteOrder Asked { get; private set; }

        public bool Exists(in FortranFileRequest request) => true;

        public string Identify(in FortranFileRequest request) => request.Name;

        public FortranFile Open(in FortranFileRequest request)
        {
            Asked = request.ByteOrder;
            return new StreamFile(Stream, leaveOpen: true) { ByteOrder = order };
        }

        public void Delete(in FortranFileRequest request)
        {
        }
    }
}
