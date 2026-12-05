using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a host is told when a unit of a context is closed, and what it
/// can take of the file then.
/// </summary>
public unsafe class FortranIOContextFileClosingTests
{
    [Fact]
    public void FileClosing_WhenAUnitIsClosed_ShouldSayWhichAndGiveItsFileToRead()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]));
        var told = new List<string>();
        io.FileClosing += (in FortranFileClosing closing) =>
        {
            using var stream = closing.OpenRead();
            var bytes = new byte[closing.Length];
            stream.ReadExactly(bytes);
            told.Add($"{closing.Unit} {closing.Name} {closing.ProgramUnit} scratch={closing.IsScratch} deleting={closing.IsDeleting} last={closing.IsLastUnit} [{Encoding.ASCII.GetString(bytes).TrimEnd()}]");
            closing.IO.ShouldBeSameAs(io);
            closing.Context.ShouldBeNull();
        };

        // Act: a file closed, a scratch file, one deleted, and a unit
        // taken over by another file.
        io.NewLine = "\n";
        io.Open(Caller, 11, file: "kept.txt"u8).ShouldBe(0);
        WriteLine(io, 11, "first");
        WriteLine(io, 11, "second");
        io.Rewind(Caller, 11).ShouldBe(0);
        WriteLine(io, 11, "only");
        io.Close(Caller, 11).ShouldBe(0);
        io.Open(Caller, 12, status: "SCRATCH"u8).ShouldBe(0);
        WriteLine(io, 12, "gone");
        io.Close(Caller, 12).ShouldBe(0);
        io.Open(Caller, 13, file: "kept.txt"u8).ShouldBe(0);
        io.Close(Caller, 13, status: "DELETE"u8).ShouldBe(0);
        io.Open(Caller, 14, file: "one.txt"u8).ShouldBe(0);
        io.Open(Caller, 14, file: "other.txt"u8).ShouldBe(0);
        io.Close(Caller, 99).ShouldBe(0);

        // Assert: the file is told of as the program left it, cut off
        // after what was written last.
        told.ShouldBe(
        [
            $"11 kept.txt {Caller} scratch=False deleting=False last=True [only]",
            $"12  {Caller} scratch=True deleting=True last=True [gone]",
            $"13 kept.txt {Caller} scratch=False deleting=True last=True [only]",
            $"14 one.txt {Caller} scratch=False deleting=False last=True []",
        ]);
    }

    [Fact]
    public void FileClosing_WhenAProviderLetsGoOfAFileAtItsClose_ShouldBeTheHostsMomentToSaveIt()
    {
        // Arrange: nothing reaches the disk, and nothing is kept.
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8]);
        var files = new DiskFileProvider();
        var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = FortranFileMemoryMode.Mapped, Access = FortranFileAccess.CopyOnWrite }, providers: [files]);
        using var io = new FortranIOContext(shared);
        using var other = new FortranIOContext(shared);
        var saved = new List<(bool IsLast, byte[] Bytes)>();
        FortranFileClosingHandler save = (in FortranFileClosing closing) =>
        {
            using var stream = closing.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            saved.Add((closing.IsLastUnit, copy.ToArray()));
        };
        io.FileClosing += save;
        other.FileClosing += save;
        try
        {
            long value = -1;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            other.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.WriteUnformatted(Caller, 11, 2);
            io.Put(&value, 8, 8);
            io.EndWrite().ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            other.Close(Caller, 11).ShouldBe(0);

            // Assert: both units are told of, the second as the last on
            // the file, each with the file as it was written.
            byte[] written = [1, 2, 3, 4, 5, 6, 7, 8, 255, 255, 255, 255, 255, 255, 255, 255];
            saved.Count.ShouldBe(2);
            (saved[0].IsLast, saved[1].IsLast).ShouldBe((false, true));
            saved[0].Bytes.ShouldBe(written);
            saved[1].Bytes.ShouldBe(written);
            KeptFiles.GetNames(shared).ShouldBeEmpty();
            File.ReadAllBytes(path).ShouldBe([1, 2, 3, 4, 5, 6, 7, 8]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FileClosing_WhenTheContextIsDisposed_ShouldTellOfEveryUnitAndCloseThemAllWhateverAHandlerDoes()
    {
        // Arrange
        var heap = new CountingHeap();
        var files = new MemoryFileProvider(heap);
        var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [files]));
        var told = new List<string>();
        io.FileClosing += (in FortranFileClosing closing) =>
        {
            told.Add($"{closing.Unit} {closing.Name} {closing.ProgramUnit is null}");
            if (closing.Unit == 11)
            {
                throw new InvalidOperationException("The host's own.");
            }
        };
        io.Open(Caller, 11, status: "SCRATCH"u8).ShouldBe(0);
        io.Open(Caller, 200, status: "SCRATCH"u8).ShouldBe(0);
        WriteLine(io, 11, "x");
        WriteLine(io, 200, "y");

        // Act
        var thrown = Should.Throw<InvalidOperationException>(io.Dispose);
        io.Dispose();

        // Assert: both scratch files are gone, though the first handler
        // threw.
        thrown.Message.ShouldBe("The host's own.");
        told.ShouldBe(["11  True", "200  True"]);
        (heap.Allocated, heap.Freed).ShouldBe((2, 2));
    }

    [Fact]
    public void FileClosing_WhenAHandlerThrowsAtAClose_ShouldCloseTheFileAndLetTheExceptionOut()
    {
        // Arrange
        var heap = new CountingHeap();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(heap)]));
        FortranFileClosingHandler handler = (in FortranFileClosing _) => throw new InvalidOperationException("The host's own.");
        io.FileClosing += handler;
        io.Open(Caller, 11, status: "SCRATCH"u8).ShouldBe(0);
        WriteLine(io, 11, "x");

        // Act
        Should.Throw<InvalidOperationException>(() => io.Close(Caller, 11));
        io.FileClosing -= handler;
        int isOpen;
        io.InquireUnit(Caller, 11, opened: &isOpen).ShouldBe(0);

        // Assert
        isOpen.ShouldBe(0);
        (heap.Allocated, heap.Freed).ShouldBe((1, 1));
    }

    private static void WriteLine(FortranIOContext io, int unit, string line)
    {
        var bytes = Encoding.ASCII.GetBytes(line);
        io.WriteFormatted(Caller, unit, "(A)"u8);
        fixed (byte* text = bytes)
        {
            io.Write(text, bytes.Length);
        }

        io.EndWrite().ShouldBe(0);
    }
}
