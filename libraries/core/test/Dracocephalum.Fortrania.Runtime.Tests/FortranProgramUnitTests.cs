using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranProgramUnitTests
{
    [Fact]
    public void Get_WhenGivenTheClassOfAProgramUnit_ShouldReadItsNameAndItsLibrary()
    {
        // Act
        var unit = FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.OPENER));

        // Assert
        unit.Name.ShouldBe("OPENER");
        unit.Type.ShouldBe(typeof(TestLibrary.ProgramUnits.OPENER));
        unit.Library.Type.ShouldBe(typeof(TestLibrary));
        unit.Library.Name.ShouldBe(nameof(TestLibrary));
        unit.ToString().ShouldBe("TestLibrary.OPENER");
    }

    [Fact]
    public void Get_WhenAskedTwice_ShouldGiveTheSameObjectAndTheSameLibraryForItsUnits()
    {
        // Act
        var first = FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.OPENER));
        var again = FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.OPENER));
        var second = FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.WRITER));

        // Assert
        again.ShouldBeSameAs(first);
        second.ShouldNotBeSameAs(first);
        second.Library.ShouldBeSameAs(first.Library);
        FortranLibrary.Get(typeof(TestLibrary)).ShouldBeSameAs(first.Library);
    }

    [Theory]
    [InlineData(typeof(TestLibrary.ProgramUnits.Other))]
    [InlineData(typeof(TestLibrary))]
    [InlineData(typeof(string))]
    public void Get_WhenTheClassStandsForNoProgramUnit_ShouldThrow(Type type) =>
        Should.Throw<ArgumentException>(() => FortranProgramUnit.Get(type));

    [Fact]
    public void ProgramUnits_WhenALibraryHasClassesForThem_ShouldListThemByName()
    {
        // Act
        var units = FortranLibrary.Get(typeof(TestLibrary)).ProgramUnits;

        // Assert
        units.Select(unit => unit.Name).ShouldBe(["CALLER", "OPENER", "WRITER"]);
        units[1].ShouldBeSameAs(FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.OPENER)));
    }

    [Fact]
    public void ProgramUnits_WhenAClassIsNoTranslatedLibrary_ShouldBeEmpty() =>
        FortranLibrary.Get(typeof(FortranProgramUnitTests)).ProgramUnits.ShouldBeEmpty();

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
        var value = 7;

        // Act
        io.Open(typeof(TestLibrary.ProgramUnits.OPENER), 11, file: "records"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        var afterOpen = io.CurrentProgramUnit;
        io.WriteUnformatted(typeof(TestLibrary.ProgramUnits.WRITER), 11, 1);
        io.Put(&value, 4, 4);
        io.EndWrite().ShouldBe(0);

        // Assert
        afterOpen.ShouldNotBeNull().Name.ShouldBe("OPENER");
        io.CurrentProgramUnit.ShouldBeSameAs(FortranProgramUnit.Get(typeof(TestLibrary.ProgramUnits.WRITER)));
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
        io.CurrentProgramUnit.ShouldBeSameAs(FortranProgramUnit.Get(Caller));
    }
}
