using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Memory of the host's mounted under a name: read where it lies, and the
/// host's alone to take away, so that a program changes nothing of it.
/// </summary>
public unsafe class MemoryFileProviderMountTests
{
    [Fact]
    public void Mount_WhenAProgramWritesReplacesDeletesOrMakesTheFile_ShouldRefuseEachAndLeaveTheHostsBytes()
    {
        // Arrange
        var bytes = Records(2);
        var sut = new MemoryFileProvider();
        sut.Mount("table.dat", bytes);
        using var io = new FortranIOContext(new FortranIO(providers: [sut]));
        long value = -1, read = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(io, 2, &read).ShouldBe(0);
        var written = Write(io, 1, &value);
        var deleted = io.Close(Caller, 11, status: "DELETE"u8);
        var replaced = io.Open(Caller, 11, file: "table.dat"u8, status: "REPLACE"u8, access: "DIRECT"u8, recl: 8);
        var made = io.Open(Caller, 11, file: "table.dat"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 8);

        // Assert
        read.ShouldBe(2000L);
        (written, deleted, replaced, made).ShouldBe((13, 13, 13, 17));
        bytes.ShouldBe(Records(2));
        sut.Exists(Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public void Mount_WhenTheFileIsCopiedOnWrite_ShouldLetAProgramChangeItAndLeaveTheHostsBytes()
    {
        // Arrange: one mount, read where it lies by two FortranIOs.
        var bytes = Records(2);
        var sut = new MemoryFileProvider();
        sut.Mount("table.dat", bytes);
        var options = new FortranIOOptions { Access = FortranFileAccess.CopyOnWrite };
        using var shared = new FortranIO(options, providers: [sut]);
        using var io = new FortranIOContext(shared);
        using var plain = new FortranIO(providers: [sut]);
        using var other = new FortranIOContext(plain);
        long value = -1, read = 0, seen = 0;

        // Act
        io.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 1, &value).ShouldBe(0);
        Write(io, 3, &value).ShouldBe(0);
        Read(io, 1, &read).ShouldBe(0);
        other.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(other, 1, &seen).ShouldBe(0);
        io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        (read, seen).ShouldBe((-1L, 1000L));
        bytes.ShouldBe(Records(2));
        sut.Exists(Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public void Mount_WhenTheHostsMemoryChanges_ShouldBeReadWhereItLies()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3 };
        var sut = new MemoryFileProvider();
        sut.Mount("a.dat", bytes);
        using var file = sut.Open(Request("a.dat", FortranFileStatus.Old));
        var buffer = new byte[3];

        // Act
        bytes[1] = 9;
        var read = file.Read(0, buffer);

        // Assert
        (read, file.Length, file.CanWrite).ShouldBe((3, 3L, false));
        buffer.ShouldBe(new byte[] { 1, 9, 3 });
        Should.Throw<UnauthorizedAccessException>(() => file.Write(0, [7]));
        Should.Throw<UnauthorizedAccessException>(() => file.Truncate(0));
    }

    [Fact]
    public void Unmount_WhenAUnitHasTheFile_ShouldTakeTheNameAndLeaveTheUnitItsFile()
    {
        // Arrange
        var sut = new MemoryFileProvider();
        sut.Mount("a.dat", new byte[] { 1, 2 });
        MakeFile(sut, "made.dat", [3]);
        using var held = sut.Open(Request("a.dat", FortranFileStatus.Old));

        // Act
        var unmounted = sut.Unmount("a.dat");
        var again = sut.Unmount("a.dat");
        var made = sut.Unmount("made.dat");

        // Assert: a file a program made is not the host's to unmount.
        (unmounted, again, made).ShouldBe((true, false, false));
        sut.Exists(Request("a.dat")).ShouldBeFalse();
        sut.GetNames().ShouldBe(["made.dat"]);
        held.Length.ShouldBe(2);
    }

    [Fact]
    public void Mount_WhenAFileOfTheNameIsThere_ShouldTakeItsPlace()
    {
        // Arrange
        var sut = new MemoryFileProvider();
        MakeFile(sut, "a.dat", [1, 2, 3]);

        // Act
        sut.Mount("a.dat", new byte[] { 4 });

        // Assert
        sut.TryGetContents("a.dat", out var contents).ShouldBeTrue();
        contents.ShouldBe(new byte[] { 4 });
        Should.Throw<UnauthorizedAccessException>(() => sut.Delete(Request("a.dat")));
    }

    // Records of 8 bytes, each its own number times a thousand.
    private static byte[] Records(int count)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * 1000L).ShouldBeTrue();
        }

        return bytes;
    }

    private static int Read(FortranIOContext io, int record, long* value)
    {
        io.ReadUnformatted(Caller, 11, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int Write(FortranIOContext io, int record, long* value)
    {
        io.WriteUnformatted(Caller, 11, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
