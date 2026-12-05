using System.Text;
using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class TextFileTests
{
    [Fact]
    public void Write_WhenACharactersBytesComeInTwoCalls_ShouldWriteItWhenTheSecondHasCome()
    {
        // Arrange
        var writer = new StringWriter();
        using var sut = new TextWriterFile(writer);
        var bytes = Encoding.UTF8.GetBytes("café au lait");

        // Act
        sut.Write(0, bytes.AsSpan(0, 4));
        var afterFirst = writer.ToString();
        sut.Write(4, bytes.AsSpan(4));
        sut.Write(0, "!"u8);

        // Assert
        afterFirst.ShouldBe("caf");
        writer.ToString().ShouldBe("café au lait!");
    }

    [Fact]
    public void Write_WhenGivenAnEncoding_ShouldTakeTheBytesForCharactersOfIt()
    {
        // Arrange
        var writer = new StringWriter();
        using var sut = new TextWriterFile(writer, Encoding.Latin1);

        // Act
        sut.Write(0, [(byte)'c', (byte)'a', (byte)'f', 0xE9]);
        sut.Write(0, "s"u8);

        // Assert
        writer.ToString().ShouldBe("cafés");
    }

    [Fact]
    public void TextWriterFile_WhenAskedWhatItIs_ShouldBeAFileToWriteInSequenceThatLeavesItsWriterAlone()
    {
        // Arrange
        var writer = new FlushCountingWriter();
        var sut = new TextWriterFile(writer);

        // Act
        sut.Flush();
        sut.Truncate(0);
        sut.Dispose();
        writer.Write('x');

        // Assert
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeTrue();
        sut.Read(0, new byte[4]).ShouldBe(0);
        writer.Flushes.ShouldBe(1);
        writer.ToString().ShouldBe("x");
    }

    [Fact]
    public void Read_WhenTheReaderHasLines_ShouldGiveOneAtARead_EachWithALineFeed()
    {
        // Arrange
        using var sut = new TextReaderFile(new StringReader("one\r\ntwo\n\nlast"));
        var buffer = new byte[16];

        // Act
        var lines = new List<string>();
        int read;
        while ((read = sut.Read(0, buffer)) > 0)
        {
            lines.Add(Encoding.ASCII.GetString(buffer, 0, read));
        }

        // Assert
        lines.ShouldBe(["one\n", "two\n", "\n", "last\n"]);
        sut.Read(0, buffer).ShouldBe(0);
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeFalse();
    }

    [Fact]
    public void Read_WhenALineIsLongerThanTheBuffer_ShouldGiveItInPieces()
    {
        // Arrange
        using var sut = new TextReaderFile(new StringReader("abcdefgh\nij"));
        var buffer = new byte[5];

        // Act
        var pieces = new List<string>();
        int read;
        while ((read = sut.Read(0, buffer)) > 0)
        {
            pieces.Add(Encoding.ASCII.GetString(buffer, 0, read));
        }

        // Assert
        pieces.ShouldBe(["abcde", "fgh\n", "ij\n"]);
    }

    [Fact]
    public void Write_WhenTheFileIsAReaders_ShouldBeRefused()
    {
        // Arrange
        using var sut = new TextReaderFile(new StringReader(string.Empty));

        // Act & Assert
        Should.Throw<NotSupportedException>(() => sut.Write(0, [1]));
        Should.Throw<NotSupportedException>(() => sut.Truncate(0));
    }

    [Fact]
    public void Null_WhenWrittenAndRead_ShouldDropTheOneAndBeAtItsEndForTheOtherAtAnyPosition()
    {
        // Arrange
        var sut = FortranFile.Null;

        // Act
        sut.Write(4096, [1, 2, 3]);
        sut.Truncate(0);
        sut.Flush();
        sut.Dispose();

        // Assert
        sut.Read(4096, new byte[4]).ShouldBe(0);
        sut.Length.ShouldBe(0);
        sut.CanSeek.ShouldBeTrue();
        sut.CanWrite.ShouldBeTrue();
        FortranFile.Null.ShouldBeSameAs(sut);
    }

    [Fact]
    public void NullConsole_WhenWrittenAndRead_ShouldDropTheOneAndBeAtItsEndForTheOtherInOrderAlone()
    {
        // Arrange
        var sut = FortranFile.NullConsole;

        // Act
        sut.Write(0, [1, 2, 3]);
        sut.Flush();
        sut.Dispose();

        // Assert
        sut.Read(0, new byte[4]).ShouldBe(0);
        sut.Length.ShouldBe(0);
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeTrue();
        FortranFile.NullConsole.ShouldBeSameAs(sut);
        sut.ShouldNotBeSameAs(FortranFile.Null);
    }

    [Theory]
    [InlineData(FortranStandardUnit.None, false, true)]
    [InlineData(FortranStandardUnit.Input, true, false)]
    [InlineData(FortranStandardUnit.Output, true, false)]
    [InlineData(FortranStandardUnit.Error, true, false)]
    public void Resolve_WhenARequestIsForTheScreenOrKeyboard_ShouldBeTheConsolesWhateverTheRulesSay(
        FortranStandardUnit unit, bool console, bool files)
    {
        // Arrange: a rule that takes every file, to the files' provider.
        var consoles = new ConsoleFileProvider();
        var memory = new MemoryFileProvider(FortranHeap.Native);
        var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Rules = [new FortranFileRule { Provider = nameof(MemoryFileProvider) }] }, providers: [consoles, memory]);
        var request = FileRequests.Request("a") with { StandardUnit = unit, Unit = 6 };

        // Act
        var provider = sut.Resolve(in request, out _);

        // Assert
        (provider == consoles).ShouldBe(console);
        (provider == memory).ShouldBe(files);
        sut.DefaultProvider.ShouldBeSameAs(memory);
    }

    [Fact]
    public void Open_WhenTheConsoleIsAskedForEachOfTheThree_ShouldGiveAFileOfTheRightKind()
    {
        // Arrange
        var sut = new ConsoleFileProvider { Encoding = Encoding.Latin1 };
        var request = FileRequests.Request(string.Empty);

        // Act
        using var input = sut.Open(request with { StandardUnit = FortranStandardUnit.Input });
        using var output = sut.Open(request with { StandardUnit = FortranStandardUnit.Output });
        using var error = sut.Open(request with { StandardUnit = FortranStandardUnit.Error });

        // Assert
        input.ShouldBeOfType<TextReaderFile>();
        output.ShouldBeOfType<TextWriterFile>();
        error.ShouldBeOfType<TextWriterFile>();
        Should.Throw<NotSupportedException>(() => sut.Open(in request));
    }

    private sealed class FlushCountingWriter : StringWriter
    {
        public int Flushes { get; private set; }

        public override void Flush() => Flushes++;
    }
}
