using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a file name stands for to a context, as a <see cref="FortranIO"/>
/// gives it: asked whether the file is there, opened, closed and deleted
/// through, and counted only while it has the file.
/// </summary>
public class FortranIOConnectionTests
{
    [Fact]
    public void TryResolve_WhenNoProviderTakesTheFile_ShouldGiveNothing()
    {
        // Arrange: no default provider, and no rule.
        using var sut = new FortranIO(new FortranIOOptions(), FortranHeap.Native, [new MemoryFileProvider(FortranHeap.Native)]);
        using var io = new FortranIOContext(sut);

        // Act
        var isTaken = sut.TryResolve(Request(io, "table.bin"), out var connection);

        // Assert
        (isTaken, connection).ShouldBe((false, null));
    }

    [Fact]
    public void Open_WhenAConnectionIsOpenedAndClosed_ShouldCountTheUnitOnlyWhileItHasTheFile()
    {
        // Arrange: a FortranIO that counts the units on each file.
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "table.bin", [1, 2, 3]);
        using var sut = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), IsSynchronized = true }, FortranHeap.Native, [files]);
        using var io = new FortranIOContext(sut);
        sut.TryResolve(Request(io, "table.bin"), out var connection).ShouldBeTrue();

        // Act
        var beforeOpen = (connection!.Exists(), CountUnits(sut));
        var file = connection.Open();
        var whileOpen = (file.Length, CountUnits(sut));
        file.Dispose();
        connection.Close();
        connection.Close();

        // Assert: asking whether it is there counts nobody, and closing
        // twice takes one unit off and no more.
        beforeOpen.ShouldBe((true, 0));
        whileOpen.ShouldBe((3, 1));
        CountUnits(sut).ShouldBe(0);
    }

    [Fact]
    public void TryResolve_WhenAConnectionWasClosed_ShouldGiveItAgainForTheNextStatement()
    {
        // Arrange
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "first.bin", [1]);
        MakeFile(files, "second.bin", [1]);
        using var sut = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [files]);
        using var io = new FortranIOContext(sut);
        sut.TryResolve(Request(io, "first.bin"), out var first).ShouldBeTrue();
        sut.TryResolve(Request(io, "first.bin"), out var same).ShouldBeTrue();
        var isSame = first!.HasSameIdentityAs(same!);
        first.Close();

        // Act
        sut.TryResolve(Request(io, "second.bin"), out var second).ShouldBeTrue();

        // Assert: nothing is made for a statement after the first, and
        // what stood for one file stands for the next.
        isSame.ShouldBeTrue();
        second.ShouldBeSameAs(first);
        second!.HasSameIdentityAs(same!).ShouldBeFalse();
        second.Identity.ShouldBe(new FortranIO.FileKey(files, "second.bin"));
    }

    [Fact]
    public void Delete_WhenTheFileIsDeletedThroughItsConnection_ShouldLetGoOfItAndTakeItAway()
    {
        // Arrange
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "table.bin", [1, 2, 3]);
        using var sut = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), IsSynchronized = true }, FortranHeap.Native, [files]);
        using var io = new FortranIOContext(sut);
        sut.TryResolve(Request(io, "table.bin"), out var connection).ShouldBeTrue();
        connection!.Open().Dispose();

        // Act
        connection.Delete(Caller);

        // Assert
        (files.Count, CountUnits(sut)).ShouldBe((0, 0));
    }

    private static FortranFileRequest Request(FortranIOContext io, string name) =>
        new() { IO = io, ProgramUnit = Caller, Name = name, Status = FortranFileStatus.Old };

    private static int CountUnits(FortranIO io) => io.FileEntries.Sum(entry => entry.UnitCount);
}
