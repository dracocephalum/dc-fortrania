using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Files kept in memory over those of a disk: a program finds what the
/// disk has, and what it does stays in memory.
/// </summary>
public unsafe class OverlayFileProviderTests
{
    [Fact]
    public void Open_WhenAProgramChangesAFileOfTheDisk_ShouldKeepTheChangesInMemoryAndTheDiskAsItWas()
    {
        // Arrange
        var path = NewFile(Records(4));
        var name = Encoding.UTF8.GetBytes(path);
        var sut = new OverlayFileProvider(new DiskFileProvider());
        using var io = new FortranIOContext(new FortranIO(providers: [sut]));
        using var other = new FortranIOContext(new FortranIO(providers: [sut]));
        using var apart = new FortranIOContext(new FortranIO(providers: [new OverlayFileProvider(new DiskFileProvider())]));
        try
        {
            long changed = -5, appended = 6000, read = 0, seen = 0, pristine = 0;

            // Act: a record is written over and one put after the last.
            io.Open(Caller, 11, file: name, status: "OLD"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 2, &changed).ShouldBe(0);
            Write(io, 6, &appended).ShouldBe(0);
            Read(io, 6, &read).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            other.Open(Caller, 11, file: name, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(other, 2, &seen).ShouldBe(0);
            apart.Open(Caller, 11, file: name, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(apart, 2, &pristine).ShouldBe(0);
            var past = Read(apart, 6, &pristine);

            // Assert: what shares the overlay sees the change, and what has
            // one of its own sees the file as the disk has it.
            (read, seen, pristine, past).ShouldBe((6000L, -5L, 2000L, 5002));
            File.ReadAllBytes(path).ShouldBe(Records(4));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Open_WhenAFileIsMadeReplacedOrDeleted_ShouldDoItInMemoryAndLeaveTheDiskAlone()
    {
        // Arrange
        var there = NewFile(Records(2));
        var made = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        var sut = new OverlayFileProvider(new DiskFileProvider());
        using var io = new FortranIOContext(new FortranIO(providers: [sut]));
        try
        {
            long value = 77, read = 0;
            int exists;

            // Act
            var asNew = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "NEW"u8, access: "DIRECT"u8, recl: 8);
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 1, &value).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            io.Open(Caller, 12, status: "SCRATCH"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);

            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "REPLACE"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var ofReplaced = Read(io, 1, &read);
            io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(there), exist: &exists).ShouldBe(0);
            var asOld = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "OLD"u8, access: "DIRECT"u8, recl: 8);
            var madeAgain = io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(there), status: "NEW"u8, access: "DIRECT"u8, recl: 8);
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            (asNew, ofReplaced, exists, asOld, madeAgain).ShouldBe((17, 5002, 0, 2, 0));
            File.Exists(made).ShouldBeFalse();
            File.ReadAllBytes(there).ShouldBe(Records(2));
            sut.GetNames().Order().ShouldBe(new[] { made, there }.Order());
        }
        finally
        {
            File.Delete(there);
            File.Delete(made);
        }
    }

    [Fact]
    public void TryOpenRead_WhenAProgramHasEnded_ShouldGiveTheHostWhatItLeftToSave()
    {
        // Arrange: a file long enough to lie in several pieces, and to be
        // copied from the disk in more than one part.
        var contents = new byte[3_000_000];
        Random.Shared.NextBytes(contents);
        var path = NewFile(contents);
        var saved = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".out");
        var sut = new OverlayFileProvider(new DiskFileProvider());
        try
        {
            using (var io = new FortranIOContext(new FortranIO(providers: [sut])))
            {
                long value = 42;
                io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
                Write(io, 1, &value).ShouldBe(0);
            }

            // Act
            var name = sut.GetNames().ShouldHaveSingleItem();
            sut.TryOpenRead(name, out var stream).ShouldBeTrue();
            using (stream)
            using (var target = File.Create(saved))
            {
                stream.CopyTo(target);
            }

            var missing = sut.TryOpenRead("nothing", out var none);

            // Assert
            var expected = contents.ToArray();
            BitConverter.TryWriteBytes(expected, 42L).ShouldBeTrue();
            name.ShouldBe(path);
            File.ReadAllBytes(saved).ShouldBe(expected);
            File.ReadAllBytes(path).ShouldBe(contents);
            (missing, none).ShouldBe((false, null));
        }
        finally
        {
            File.Delete(path);
            File.Delete(saved);
        }
    }

    [Fact]
    public void Open_WhenTheProviderBelowHoldsItsFilesInMemoryToo_ShouldCopyFromThere()
    {
        // Arrange
        var lower = new MemoryFileProvider();
        lower.Add("given.dat", Records(3));
        var upper = new MemoryFileProvider { Layout = MemoryFileLayout.Contiguous };
        var sut = new OverlayFileProvider(lower, upper);
        using var io = new FortranIOContext(new FortranIO(providers: [sut]));
        long value = 9, read = 0;

        // Act
        io.Open(Caller, 11, file: "given.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(io, 3, &value).ShouldBe(0);
        Read(io, 3, &read).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert
        read.ShouldBe(9);
        (sut.Lower, sut.Upper).ShouldBe((lower, upper));
        lower.TryGetContents("given.dat", out var below).ShouldBeTrue();
        below.ShouldBe(Records(3));
        upper.TryGetContents("given.dat", out var above).ShouldBeTrue();
        above[16].ShouldBe((byte)9);
    }

    private static string NewFile(byte[] contents)
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, contents);
        return path;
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
