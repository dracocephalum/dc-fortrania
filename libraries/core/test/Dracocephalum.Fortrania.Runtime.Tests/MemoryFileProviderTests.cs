using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class MemoryFileProviderTests
{
    [Fact]
    public void Open_WhenAFileWasWrittenAndClosed_ShouldGiveItBackAsItWasLeft()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using (var written = provider.Open(Request("a.dat", FortranFileStatus.New)))
        {
            written.Write(0, [1, 2, 3]);
        }

        // Act
        using var file = provider.Open(Request("a.dat", FortranFileStatus.Old));
        var buffer = new byte[8];
        var read = file.Read(0, buffer);

        // Assert
        read.ShouldBe(3);
        buffer[..3].ShouldBe([1, 2, 3]);
        file.Length.ShouldBe(3);
        file.CanWrite.ShouldBeTrue();
    }

    [Fact]
    public void Open_WhenTheFileIsToBeThereAndIsNot_ShouldSayItIsNotFound()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);

        // Act & Assert
        Should.Throw<FileNotFoundException>(() => provider.Open(Request("a.dat", FortranFileStatus.Old)));
        provider.Exists(Request("a.dat")).ShouldBeFalse();
    }

    [Fact]
    public void Open_WhenTheFileIsToBeNewAndIsThere_ShouldRefuse()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        provider.Mount("a.dat", new byte[] { 1 });

        // Act & Assert
        Should.Throw<IOException>(() => provider.Open(Request("a.dat", FortranFileStatus.New)));
    }

    [Fact]
    public void Open_WhenTheFileIsReplacedWhileAnotherConnectionHoldsIt_ShouldEmptyTheSameFile()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(provider, "a.dat", [1, 2, 3]);
        using var held = provider.Open(Request("a.dat", FortranFileStatus.Old));

        // Act
        using var replaced = provider.Open(Request("a.dat", FortranFileStatus.Replace));
        replaced.Write(0, [9]);

        // Assert
        held.Length.ShouldBe(1);
        var buffer = new byte[1];
        held.Read(0, buffer).ShouldBe(1);
        buffer[0].ShouldBe((byte)9);
    }

    [Fact]
    public void Write_WhenItStartsPastTheEnd_ShouldFillWhatLiesBetweenWithZeros()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using var file = provider.Open(Request("a.dat"));
        file.Write(0, [7, 7, 7, 7]);
        file.Truncate(1);

        // Act
        file.Write(3, [5]);

        // Assert
        provider.TryGetContents("a.dat", out var bytes).ShouldBeTrue();
        bytes.ShouldBe([7, 0, 0, 5]);
    }

    [Fact]
    public void Write_WhenTheFileGrowsARecordAtATime_ShouldKeepEveryRecord()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using var file = provider.Open(Request("a.dat"));
        var record = new byte[100];

        // Act
        for (var index = 0; index < 50; index++)
        {
            record.AsSpan().Fill((byte)index);
            file.Write(index * 100, record);
        }

        // Assert
        file.Length.ShouldBe(5000);
        var last = new byte[100];
        file.Read(4900, last).ShouldBe(100);
        last.ShouldAllBe(value => value == 49);
        file.Read(5000, last).ShouldBe(0);
    }

    [Fact]
    public void Delete_WhenAConnectionStillHoldsTheFile_ShouldTakeTheNameAndLeaveTheConnection()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(provider, "a.dat", [4]);
        using var held = provider.Open(Request("a.dat", FortranFileStatus.Old));

        // Act
        provider.Delete(Request("a.dat"));

        // Assert
        provider.Exists(Request("a.dat")).ShouldBeFalse();
        provider.Count.ShouldBe(0);
        held.Length.ShouldBe(1);
    }

    [Fact]
    public void Open_WhenTheFileIsScratch_ShouldGiveAFileWithNoName()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);

        // Act
        using var scratch = provider.Open(Request(string.Empty, FortranFileStatus.Scratch));
        scratch.Write(0, [1]);

        // Assert
        provider.Count.ShouldBe(0);
        scratch.Length.ShouldBe(1);
    }

    [Fact]
    public void Open_WhenManyThreadsMakeFilesAtOnce_ShouldKeepEveryOne()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);

        // Act
        Parallel.For(0, 500, index =>
        {
            using var file = provider.Open(Request($"file-{index}", FortranFileStatus.New));
            file.Write(0, [(byte)index]);
        });

        // Assert
        provider.Count.ShouldBe(500);
        provider.Exists(Request("file-499")).ShouldBeTrue();
    }

    [Fact]
    public void Open_WhenAProgramWritesAFileAndReadsItBack_ShouldNeverTouchADisk()
    {
        // Arrange
        var provider = new MemoryFileProvider(FortranHeap.Native);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [provider]));
        var name = "only-in-memory.txt"u8;

        // Act
        io.Open(Caller, 11, file: name, status: "NEW"u8).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        var again = io.Open(Caller, 11, file: name, status: "NEW"u8);
        var old = io.Open(Caller, 12, file: name, status: "OLD"u8);
        io.Close(Caller, 12, status: "DELETE"u8).ShouldBe(0);

        // Assert
        again.ShouldBe(17);
        old.ShouldBe(0);
        provider.Exists(Request("only-in-memory.txt")).ShouldBeFalse();
        File.Exists("only-in-memory.txt").ShouldBeFalse();
    }
}
