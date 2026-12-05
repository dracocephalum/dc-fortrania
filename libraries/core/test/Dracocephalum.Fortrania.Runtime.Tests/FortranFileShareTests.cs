using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Who else may have a file while a unit has it, asked of every unit of
/// every context given one <see cref="FortranIO"/>.
/// </summary>
public class FortranFileShareTests
{
    [Theory]
    [InlineData(FortranFileShare.None, "first")]
    [InlineData(FortranFileShare.None, "second")]
    [InlineData(FortranFileShare.Read, "first")]
    [InlineData(FortranFileShare.Read, "second")]
    public void Open_WhenEitherUnitForbidsTheOther_ShouldRefuseTheSecondUntilTheFirstIsClosed(FortranFileShare share, string whose)
    {
        // Arrange: the rule is for one of two program units; both read and
        // write, which Read forbids as None does.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("ledger.dat", new byte[8]);
        FortranProgramUnit opener = whose == "first" ? TestLibrary.ProgramUnits.OPENER.Value : TestLibrary.ProgramUnits.WRITER.Value;
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Rules = [new FortranFileRule { ProgramUnit = opener.Name, Share = share }] };
        using var shared = TestFortran.CreateIO(options, providers: [memory]);
        using var first = new FortranIOContext(shared);
        using var second = new FortranIOContext(shared);

        // Act
        first.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "ledger.dat"u8).ShouldBe(0);
        var refused = second.Open(TestLibrary.ProgramUnits.WRITER.Value, 12, file: "ledger.dat"u8);
        var error = second.LastError;
        first.Close(TestLibrary.ProgramUnits.OPENER.Value, 11).ShouldBe(0);
        var afterClose = second.Open(TestLibrary.ProgramUnits.WRITER.Value, 12, file: "ledger.dat"u8);

        // Assert
        (refused, afterClose).ShouldBe((13, 0));
        error.ShouldNotBeNull().ShouldContain("open to another unit");
    }

    [Fact]
    public void Open_WhenTheFileIsSharedForReading_ShouldLetReadersInAndKeepWritersOut()
    {
        // Arrange: those who only read say Read, and a third unit would
        // write.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", new byte[8]);
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            Rules =
            [
                new FortranFileRule { ProgramUnit = TestLibrary.ProgramUnits.OPENER.Value.Name, Access = FortranFileAccess.Read, Share = FortranFileShare.Read },
                new FortranFileRule { ProgramUnit = Caller.Name, Access = FortranFileAccess.CopyOnWrite },
            ],
        };
        using var shared = TestFortran.CreateIO(options, providers: [memory]);
        using var io = new FortranIOContext(shared);

        // Act: two readers; one kept from changes, whose writes reach
        // nothing; and one that writes.
        var reader = io.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "table.dat"u8);
        var another = io.Open(TestLibrary.ProgramUnits.OPENER.Value, 12, file: "table.dat"u8);
        var kept = io.Open(Caller, 13, file: "table.dat"u8);
        var writer = io.Open(TestLibrary.ProgramUnits.WRITER.Value, 14, file: "table.dat"u8);

        // Assert
        (reader, another, kept, writer).ShouldBe((0, 0, 0, 13));
    }

    [Fact]
    public void Open_WhenAUnitWritesTheFile_ShouldRefuseOneThatOnlyReadsIfItForbidsWriters()
    {
        // Arrange
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", new byte[8]);
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Rules = [new FortranFileRule { ProgramUnit = TestLibrary.ProgramUnits.OPENER.Value.Name, Access = FortranFileAccess.Read, Share = FortranFileShare.Read }] };
        using var shared = TestFortran.CreateIO(options, providers: [memory]);
        using var io = new FortranIOContext(shared);

        // Act
        io.Open(TestLibrary.ProgramUnits.WRITER.Value, 11, file: "table.dat"u8).ShouldBe(0);
        var reader = io.Open(TestLibrary.ProgramUnits.OPENER.Value, 12, file: "table.dat"u8);

        // Assert
        reader.ShouldBe(13);
    }

    [Fact]
    public void Open_WhenFilesAreScratchOrAnOpenFails_ShouldHoldNothingAgainstAnother()
    {
        // Arrange: nobody shares anything.
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), Share = FortranFileShare.None }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var io = new FortranIOContext(shared);

        // Act: two scratch files, an OPEN of a file that is not there, and
        // one that makes it.
        var scratch = (io.Open(Caller, 11, status: "SCRATCH"u8), io.Open(Caller, 12, status: "SCRATCH"u8));
        var missing = io.Open(Caller, 13, file: "made.dat"u8, status: "OLD"u8);
        var made = io.Open(Caller, 14, file: "made.dat"u8, status: "NEW"u8);

        // Assert
        (scratch, missing, made).ShouldBe(((0, 0), 2, 0));
    }

    [Fact]
    public void Open_WhenAFileOnTheDiskIsNotShared_ShouldBeHeldSoAgainstOtherProgramsToo()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".dat");
        File.WriteAllBytes(path, new byte[8]);
        using var shared = TestFortran.CreateIO(new FortranIOOptions { Share = FortranFileShare.None });
        using var io = new FortranIOContext(shared);
        try
        {
            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path)).ShouldBe(0);
            var whileOpen = Should.Throw<IOException>(() => File.ReadAllBytes(path));
            io.Close(Caller, 11).ShouldBe(0);

            // Assert
            whileOpen.ShouldNotBeNull();
            File.ReadAllBytes(path).Length.ShouldBe(8);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
