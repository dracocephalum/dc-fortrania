using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranProgramUnitTests
{
    [Fact]
    public void Constructor_WhenGivenALibraryAndAName_ShouldKeepBoth()
    {
        // Act
        var unit = new FortranProgramUnit(typeof(FortranProgramUnitTests), "TOP");

        // Assert
        unit.Name.ShouldBe("TOP");
        unit.Library.Type.ShouldBe(typeof(FortranProgramUnitTests));
        unit.Library.Name.ShouldBe(nameof(FortranProgramUnitTests));
        unit.ToString().ShouldBe("FortranProgramUnitTests.TOP");
    }

    [Fact]
    public void Constructor_WhenTwoUnitsAreOfOneLibrary_ShouldGiveThemTheSameLibrary()
    {
        // Act
        var first = new FortranProgramUnit(typeof(FortranProgramUnitTests), "FIRST");
        var second = new FortranProgramUnit(typeof(FortranProgramUnitTests), "SECOND");
        var other = new FortranProgramUnit(typeof(ProgramUnits), "THIRD");

        // Assert
        second.Library.ShouldBeSameAs(first.Library);
        other.Library.ShouldNotBeSameAs(first.Library);
        FortranLibrary.Get(typeof(FortranProgramUnitTests)).ShouldBeSameAs(first.Library);
    }

    [Fact]
    public void Constructor_WhenTheNameIsEmpty_ShouldThrow() =>
        Should.Throw<ArgumentException>(() => new FortranProgramUnit(typeof(FortranProgramUnitTests), string.Empty));

    [Fact]
    public void CurrentProgramUnit_BeforeAnyStatement_ShouldBeNothing()
    {
        // Arrange
        using var io = new FortranIOContext();

        // Assert
        io.CurrentProgramUnit.ShouldBeNull();
    }

    [Fact]
    public void CurrentProgramUnit_AfterAStatementThatNamesAUnit_ShouldBeTheProgramUnitTheStatementWasIn()
    {
        // Arrange
        using var io = new FortranIOContext(new MemoryFileProvider());
        var opener = new FortranProgramUnit(typeof(FortranProgramUnitTests), "OPENER");
        var writer = new FortranProgramUnit(typeof(FortranProgramUnitTests), "WRITER");
        var value = 7;

        // Act
        io.Open(opener, 11, file: "records"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        var afterOpen = io.CurrentProgramUnit;
        io.WriteUnformatted(writer, 11, 1);
        io.Put(&value, 4, 4);
        io.EndWrite().ShouldBe(0);

        // Assert
        afterOpen.ShouldBeSameAs(opener);
        io.CurrentProgramUnit.ShouldBeSameAs(writer);
    }

    [Fact]
    public void CurrentProgramUnit_AfterAStatementOnACharacterVariable_ShouldBeLeftAsItWas()
    {
        // Arrange
        using var io = new FortranIOContext(new MemoryFileProvider());
        io.InquireUnit(Caller, 11).ShouldBe(0);
        var text = stackalloc byte[8];

        // Act
        io.WriteFormatted(text, 8, 1, "(I4)"u8);
        io.Write(12);
        io.EndWrite().ShouldBe(0);

        // Assert
        io.CurrentProgramUnit.ShouldBeSameAs(Caller);
    }
}
