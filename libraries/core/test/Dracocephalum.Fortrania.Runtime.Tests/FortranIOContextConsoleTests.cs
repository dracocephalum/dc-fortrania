using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranIOContextConsoleTests
{
    [Fact]
    public void WriteFormatted_WhenAProviderGivesTheScreen_ShouldAskItOnceAndWriteThere()
    {
        // Arrange
        var screen = new StringWriter();
        var provider = new ScreenFileProvider(screen);
        using var context = new FortranContext(new FortranContextOptions { Name = "left", NewLine = "\n" }, FortranHeap.Native, TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider]));

        // Act
        WriteLine(context.IO, 6, "first", TestLibrary.ProgramUnits.WRITER.Value);
        WriteLine(context.IO, 6, "second");

        // Assert
        screen.ToString().ShouldBe("first\nsecond\n");
        var request = provider.Opened.ShouldHaveSingleItem();
        request.StandardUnit.ShouldBe(FortranStandardUnit.Output);
        request.Unit.ShouldBe(6);
        request.Name.ShouldBeEmpty();
        request.ProgramUnit.ShouldBeSameAs(TestLibrary.ProgramUnits.WRITER.Value);
        request.Context?.Name.ShouldBe("left");
    }

    [Fact]
    public void WriteFormatted_WhenAProviderGivesTheErrorOutputAndTheKeyboard_ShouldAskForEachByItsOwnName()
    {
        // Arrange
        var screen = new StringWriter();
        var provider = new ScreenFileProvider(screen, new StringReader("one\ntwo"));
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider])) { NewLine = "\n" };

        // Act
        WriteLine(io, 0, "failed");
        var first = ReadLine(io, 5);
        var second = ReadLine(io, 5);
        var third = ReadLine(io, 5);
        var again = ReadLine(io, 5);

        // Assert
        screen.ToString().ShouldBe("failed\n");
        first.ShouldBe("one");
        second.ShouldBe("two");
        third.ShouldBeNull();
        again.ShouldBeNull();
        provider.Opened.Select(request => request.StandardUnit).ShouldBe([FortranStandardUnit.Error, FortranStandardUnit.Input]);
    }

    [Fact]
    public void WriteFormatted_WhenTheContextHasAWriterOfItsOwn_ShouldAskNoProvider()
    {
        // Arrange
        var own = new StringWriter();
        var provider = new ScreenFileProvider(new StringWriter());
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider])) { Output = own, NewLine = "\n" };

        // Act
        WriteLine(io, 6, "kept here");

        // Assert
        own.ToString().ShouldBe("kept here\n");
        provider.Opened.ShouldBeEmpty();
    }

    [Fact]
    public void Output_WhenSetAfterAProviderGaveTheScreen_ShouldTakeOverAndGiveBackWhenUnset()
    {
        // Arrange
        var shared = new StringWriter();
        var own = new StringWriter();
        var provider = new ScreenFileProvider(shared);
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider])) { NewLine = "\n" };

        // Act
        WriteLine(io, 6, "a");
        io.Output = own;
        WriteLine(io, 6, "b");
        io.Output = null;
        WriteLine(io, 6, "c");

        // Assert
        shared.ToString().ShouldBe("a\nc\n");
        own.ToString().ShouldBe("b\n");
        provider.Opened.Count.ShouldBe(2);
        provider.Disposed.ShouldBe(1);
    }

    [Fact]
    public void WriteFormatted_WhenNothingGivesTheScreen_ShouldDropWhatIsWrittenAndAskNoProvider()
    {
        // Arrange: a provider of files, and none of the console's.
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(providers: [provider]));

        // Act
        WriteLine(io, 6, "dropped");
        WriteLine(io, 6, "dropped");
        var read = ReadLine(io, 5);

        // Assert: the default provider is for files, and is not asked
        // for the screen or the keyboard.
        read.ShouldBeNull();
        provider.Asked.ShouldBe(0);
        provider.Opened.ShouldBeNull();
    }

    [Fact]
    public void WriteFormatted_WhenTheUnitIsNotTheOneItsFileIsFor_ShouldRefuse()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [new ScreenFileProvider(new StringWriter())]));

        // Act
        io.WriteFormatted(Caller, 5, "(A)"u8);
        var written = io.EndWrite();
        io.ReadFormatted(Caller, 6, "(A)"u8);
        var read = io.EndRead();

        // Assert
        written.ShouldBe(5001);
        read.ShouldBe(5001);
    }

    [Fact]
    public void Close_WhenTheUnitIsTheScreen_ShouldLetGoOfItsFileAndLeaveTheUnitUnconnected()
    {
        // Arrange
        var screen = new StringWriter();
        var provider = new ScreenFileProvider(screen);
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider])) { NewLine = "\n" };
        WriteLine(io, 6, "before");

        // Act
        io.Close(Caller, 6).ShouldBe(0);
        io.WriteFormatted(Caller, 6, "(A)"u8);
        var after = io.EndWrite();

        // Assert: the reference compiler would open a file named for the
        // unit here; this runtime refuses, and has since before the screen
        // was a file.
        after.ShouldBe(5005);
        screen.ToString().ShouldBe("before\n");
        provider.Disposed.ShouldBe(1);
    }

    [Fact]
    public void Open_WhenAFileIsOpenedOnTheScreensUnit_ShouldWriteToTheFileAndLetGoOfTheScreen()
    {
        // Arrange
        var screen = new StringWriter();
        var provider = new ScreenFileProvider(screen);
        var files = new MemoryFileProvider(FortranHeap.Native);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { ConsoleProvider = nameof(ScreenFileProvider), DefaultProvider = nameof(MemoryFileProvider) }, providers: [provider, files])) { NewLine = "\n" };
        WriteLine(io, 6, "to the screen");

        // Act
        io.Open(Caller, 6, file: "run.log"u8).ShouldBe(0);
        WriteLine(io, 6, "to the file");
        io.Close(Caller, 6).ShouldBe(0);

        // Assert
        screen.ToString().ShouldBe("to the screen\n");
        files.TryGetContents("run.log", out var bytes).ShouldBeTrue();
        Encoding.ASCII.GetString(bytes).ShouldBe("to the file\n");
        provider.Disposed.ShouldBe(1);
    }

    [Fact]
    public void Flush_WhenAProviderGaveTheScreen_ShouldReachItsFile()
    {
        // Arrange
        var provider = new ScreenFileProvider(new StringWriter());
        using var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider]));
        WriteLine(io, 6, "a");

        // Act
        io.Flush();

        // Assert
        provider.Flushes.ShouldBe(1);
    }

    [Fact]
    public void Dispose_WhenAProviderGaveTheScreen_ShouldLetGoOfItsFile()
    {
        // Arrange
        var provider = new ScreenFileProvider(new StringWriter());
        var io = new FortranIOContext(TestFortran.CreateIO(ScreenFileProvider.Options, providers: [provider]));
        WriteLine(io, 6, "a");

        // Act
        io.Dispose();

        // Assert
        provider.Disposed.ShouldBe(1);
    }

    [Fact]
    public void ReadFormatted_WhenAFileCannotSeek_ShouldTakeItsLinesAsTheyComeAndAskForNoMoreThanTheLineWanted()
    {
        // Arrange: a carriage return ends one piece and its line feed
        // begins the next.
        var file = new ChunkedFile("ab", "c\r", "\nde\n", "last");
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(OneFileProvider) }, providers: [new OneFileProvider(file)]));
        io.Open(Caller, 11, file: "pipe"u8).ShouldBe(0);

        // Act
        var first = ReadLine(io, 11);
        var readsForFirst = file.Reads;
        var second = ReadLine(io, 11);
        var third = ReadLine(io, 11);
        var end = ReadLine(io, 11);

        // Assert
        first.ShouldBe("abc");
        readsForFirst.ShouldBe(2);
        second.ShouldBe("de");
        third.ShouldBe("last");
        end.ShouldBeNull();
    }

    [Fact]
    public void WriteFormatted_WhenAFileCannotSeek_ShouldNeverCutItOffAndRefuseToGoBack()
    {
        // Arrange
        var file = new ChunkedFile();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(OneFileProvider) }, providers: [new OneFileProvider(file)])) { NewLine = "\n" };
        io.Open(Caller, 11, file: "pipe"u8).ShouldBe(0);

        // Act
        WriteLine(io, 11, "one");
        var rewound = io.Rewind(Caller, 11);
        WriteLine(io, 11, "two");
        var backspaced = io.Backspace(Caller, 11);
        var closed = io.Close(Caller, 11);

        // Assert
        rewound.ShouldBe(0);
        backspaced.ShouldBe(5001);
        closed.ShouldBe(0);
        file.Written.ShouldBe("one\ntwo\n");
        file.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void Open_WhenAFileThatCannotSeekIsGivenForDirectAccess_ShouldRefuseAndLetGoOfIt()
    {
        // Arrange
        var file = new ChunkedFile();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(OneFileProvider) }, providers: [new OneFileProvider(file)]));

        // Act
        var status = io.Open(Caller, 11, file: "pipe"u8, access: "DIRECT"u8, recl: 8);

        // Assert
        status.ShouldBe(5001);
        file.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void Output_WhenSeveralContextsWriteToOneSynchronizedWriter_ShouldKeepEveryLineWhole()
    {
        // Arrange: a host's writer, made safe for several threads as the
        // console's are, given to four contexts of one FortranIO.
        const int Lines = 500;
        var output = new StringWriter();
        var writer = TextWriter.Synchronized(output);
        using var shared = TestFortran.CreateIO();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var expected = new List<string>();
        for (var index = 0; index < 4; index++)
        {
            for (var line = 0; line < Lines; line++)
            {
                expected.Add(MakeLine(index, line));
            }
        }

        // Act
        var threads = Enumerable.Range(0, 4).Select(index => new Thread(() =>
        {
            try
            {
                using var io = new FortranIOContext(shared) { Output = writer, NewLine = "\n" };
                for (var line = 0; line < Lines; line++)
                {
                    WriteLine(io, 6, MakeLine(index, line));
                }
            }
            catch (Exception exception)
            {
                failures.Enqueue(exception);
            }
        })).ToArray();
        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        // Assert: every line came out whole, each once.
        failures.ShouldBeEmpty();
        output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)
            .ShouldBe(expected.Order(StringComparer.Ordinal));
    }

    private static string MakeLine(int index, int line) => $"context {index} line {line:D4} {new string((char)('a' + index), 40)}";

    private static void WriteLine(FortranIOContext io, int unit, string text, FortranProgramUnit? from = null)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        io.WriteFormatted(from ?? Caller, unit, "(A)"u8);
        fixed (byte* first = bytes)
        {
            io.Write(first, bytes.Length);
        }

        io.EndWrite().ShouldBe(0);
    }

    // Reads one record into a character value of eight; nothing at the end.
    private static string? ReadLine(FortranIOContext io, int unit)
    {
        var text = stackalloc byte[8];
        io.ReadFormatted(Caller, unit, "(A)"u8);
        io.Read(text, 8);
        var status = io.EndRead();
        if (status != 0)
        {
            status.ShouldBe(-1);
            return null;
        }

        return Encoding.UTF8.GetString(text, 8).TrimEnd(' ');
    }

    // Gives one file for every name.
    private sealed class OneFileProvider(FortranFile file) : IFortranFileProvider
    {
        public bool Exists(in FortranFileRequest request) => true;

        public string Identify(in FortranFileRequest request) => request.Name;

        public FortranFile Open(in FortranFileRequest request) => file;

        public void Delete(in FortranFileRequest request)
        {
        }
    }
}
