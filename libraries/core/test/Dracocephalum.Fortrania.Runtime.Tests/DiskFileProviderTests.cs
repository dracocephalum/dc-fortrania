using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class DiskFileProviderTests
{
    [Fact]
    public void BufferSize_WhenSet_ShouldHoldWhatIsWrittenUntilItIsFlushedOrTheUnitIsClosed()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".txt");
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), BufferSize = 4096 }, providers: [new DiskFileProvider()])) { NewLine = "\n" };
        try
        {
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), status: "NEW"u8).ShouldBe(0);

            // Act
            WriteLine(io, "first");
            var held = new FileInfo(path).Length;
            io.Flush();
            var flushed = new FileInfo(path).Length;
            WriteLine(io, "second");
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            held.ShouldBe(0);
            flushed.ShouldBe(6);
            File.ReadAllText(path).ShouldBe("first\nsecond\n");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BufferSize_WhenSet_ShouldReadBackARecordWrittenAtAnyNumber()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), BufferSize = 64 }, providers: [new DiskFileProvider()]));
        try
        {
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            long read;

            // Act
            for (var record = 40; record >= 1; record--)
            {
                long value = record * 1000;
                io.WriteUnformatted(Caller, 11, record);
                io.Put(&value, 8, 8);
                io.EndWrite().ShouldBe(0);
            }

            io.ReadUnformatted(Caller, 11, 17);
            io.Get(&read, 8, 8);
            io.EndRead().ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            read.ShouldBe(17000);
            new FileInfo(path).Length.ShouldBe(320);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BufferSize_WhenLeftAlone_ShouldBeNoneAndLetEveryRecordReachTheFileAtOnce()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".txt");
        var sut = new DiskFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, providers: [sut])) { NewLine = "\n" };
        try
        {
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), status: "NEW"u8).ShouldBe(0);

            // Act
            WriteLine(io, "first");
            var written = new FileInfo(path).Length;
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            written.ShouldBe(6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BufferSize_WhenNegative_ShouldBeRefusedWhenTheFortranIOIsMade() =>
        Should.Throw<ArgumentOutOfRangeException>(() => TestFortran.CreateIO(new FortranIOOptions { BufferSize = -1 }));

    private static void WriteLine(FortranIOContext io, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        io.WriteFormatted(Caller, 11, "(A)"u8);
        fixed (byte* first = bytes)
        {
            io.Write(first, bytes.Length);
        }

        io.EndWrite().ShouldBe(0);
    }
}
