using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class FortranFileStreamTests
{
    [Fact]
    public void Read_WhenAFileIsReadAsAStream_ShouldGiveItsBytesFromItsStartAndKeepAPositionOfItsOwn()
    {
        // Arrange
        using var file = new MemoryFile(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
        using var sut = new FortranFileStream(file, leaveOpen: true);
        var buffer = new byte[4];

        // Act
        var first = sut.Read(buffer, 0, 4);
        var afterFirst = sut.Position;
        var sought = sut.Seek(-2, SeekOrigin.End);
        var last = sut.Read(buffer);
        var tail = buffer[..2];
        var atEnd = sut.Read(buffer);
        sut.Position = 1;
        sut.Seek(2, SeekOrigin.Current);
        var middle = sut.ReadByte();

        // Assert
        (sut.CanRead, sut.CanSeek, sut.CanWrite, sut.Length).ShouldBe((true, true, false, 10L));
        (first, afterFirst, sought, last, atEnd, middle).ShouldBe((4, 4L, 8L, 2, 0, 4));
        tail.ShouldBe([9, 10]);
        Should.Throw<IOException>(() => sut.Seek(-1, SeekOrigin.Begin));
        Should.Throw<NotSupportedException>(() => sut.Write([1], 0, 1));
        Should.Throw<NotSupportedException>(() => sut.SetLength(1));
        Should.Throw<ArgumentOutOfRangeException>(() => sut.Position = -1);
    }

    [Fact]
    public void Dispose_WhenTheFileIsTheStreams_ShouldDisposeItAndLeaveItWhereToldTo()
    {
        // Arrange
        var heap = new CountingHeap();
        var provider = new MemoryFileProvider(heap);
        MakeFile(provider, "a.dat", [1, 2, 3]);
        provider.TryOpenRead("a.dat", out var owned).ShouldBeTrue();
        using var kept = provider.Open(Request("a.dat", FortranFileStatus.Old));
        var left = new FortranFileStream(kept, leaveOpen: true);

        // Act: the file is deleted while the stream has it.
        provider.Delete(Request("a.dat"));
        var read = new byte[3];
        owned!.ReadExactly(read);
        left.Dispose();
        var stillRead = kept.Read(0, new byte[3]);
        owned.Dispose();
        owned.Dispose();
        var afterStream = heap.Freed;
        kept.Dispose();

        // Assert
        read.ShouldBe([1, 2, 3]);
        (stillRead, afterStream, heap.Freed).ShouldBe((3, 0, 1));
        (owned.CanRead, owned.CanSeek).ShouldBe((false, false));
        Should.Throw<ObjectDisposedException>(() => owned.Read(new byte[1]));
        Should.Throw<ObjectDisposedException>(() => _ = owned.Length);
    }

    [Fact]
    public void Constructor_WhenTheFileTakesBytesOnlyInOrder_ShouldRefuse()
    {
        // Arrange
        using var writer = new StringWriter();
        using var screen = new TextWriterFile(writer);

        // Act & Assert
        Should.Throw<ArgumentException>(() => new FortranFileStream(screen));
        Should.Throw<ArgumentNullException>(() => new FortranFileStream(null!));
    }

    [Fact]
    public void GetNames_WhenFilesAreThere_ShouldNameEachAndNoScratchFile()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        provider.Mount("one.dat", new byte[] { 1 });
        provider.Mount("two.dat", new byte[] { 2 });
        using var scratch = provider.Open(Request(string.Empty, FortranFileStatus.Scratch));

        // Act
        var names = provider.GetNames();
        var missing = provider.TryOpenRead("three.dat", out var none);

        // Assert
        names.Order().ShouldBe(["one.dat", "two.dat"]);
        (missing, none).ShouldBe((false, null));
    }
}
