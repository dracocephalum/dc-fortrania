using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a file name stands for to a context, as a <see cref="FortranIO"/>
/// gives it: asked whether the file is there, opened, disposed and
/// deleted through, and counted only while it has the file.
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
    public void Open_WhenAConnectionIsOpenedAndDisposed_ShouldCountTheUnitOnlyWhileItHasTheFileAndDisposeTheFile()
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
        connection.Dispose();
        connection.Dispose();

        // Assert: asking whether it is there counts nobody; disposing
        // twice takes one unit off and no more; and one that is disposed
        // opens nothing.
        beforeOpen.ShouldBe((true, 0));
        whileOpen.ShouldBe((3, 1));
        CountUnits(sut).ShouldBe(0);
        Should.Throw<ObjectDisposedException>(() => connection.Open());
    }

    [Fact]
    public void IsEquivalentTo_WhenTwoConnectionsAreOfOneFileOrOfTwo_ShouldSayWhich()
    {
        // Arrange
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "first.bin", [1]);
        MakeFile(files, "second.bin", [1]);
        using var sut = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [files]);
        using var io = new FortranIOContext(sut);

        // Act
        sut.TryResolve(Request(io, "first.bin"), out var first).ShouldBeTrue();
        sut.TryResolve(Request(io, "first.bin"), out var same).ShouldBeTrue();
        sut.TryResolve(Request(io, "second.bin"), out var second).ShouldBeTrue();
        sut.TryResolve(Request(io, string.Empty) with { Status = FortranFileStatus.Scratch }, out var scratch).ShouldBeTrue();

        // Assert: each statement is given a connection of its own; two
        // of one file are equivalent and are two; a scratch file's is
        // like no other, itself among them.
        same.ShouldNotBeSameAs(first);
        (first!.IsEquivalentTo(same!), first.IsEquivalentTo(second!), scratch!.IsEquivalentTo(scratch)).ShouldBe((true, false, false));
        second!.Identity.ShouldBe("second.bin");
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
        connection!.Open();

        // Act
        connection.Delete(Caller);

        // Assert
        (files.Count, CountUnits(sut)).ShouldBe((0, 0));
    }

    private static FortranFileRequest Request(FortranIOContext io, string name) =>
        new() { IO = io, ProgramUnit = Caller, Name = name, Status = FortranFileStatus.Old };

    private static int CountUnits(FortranIO io) => io.FileEntries.Sum(entry => entry.UnitCount);
}
