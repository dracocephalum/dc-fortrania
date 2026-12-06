using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranProgramUnitTests
{
    [Fact]
    public void Value_WhenItIsOfAClassNestedAsTheTranslatorNestsIt_ShouldSayItsNameAndItsLibrary()
    {
        // Act
        FortranProgramUnit unit = TestLibrary.ProgramUnits.OPENER.Value;

        // Assert
        unit.Name.ShouldBe("OPENER");
        unit.Library.Type.ShouldBe(typeof(TestLibrary));
        unit.Library.Name.ShouldBe(nameof(TestLibrary));
        unit.ToString().ShouldBe("TestLibrary.OPENER");
    }

    [Fact]
    public void Library_WhenTwoUnitsAreOfOneLibrary_ShouldBeTheSameObject()
    {
        // Act
        var first = TestLibrary.ProgramUnits.OPENER.Value.Library;
        var second = TestLibrary.ProgramUnits.WRITER.Value.Library;

        // Assert
        second.ShouldBeSameAs(first);
        FortranLibraryInfo.Get(typeof(TestLibrary)).ShouldBeSameAs(first);
    }

    [Fact]
    public void Library_WhenTheClassIsNotNestedAsAProgramUnitsIs_ShouldThrow() =>
        Should.Throw<InvalidOperationException>(() => new TestLibrary.Stray().Library);

    [Fact]
    public void ProgramUnits_WhenALibraryHasClassesForThem_ShouldListThemByName()
    {
        // Act
        var units = FortranLibraryInfo.Get(typeof(TestLibrary)).ProgramUnits;

        // Assert
        units.Select(unit => unit.Name).ShouldBe(["CALLER", "OPENER", "WRITER"]);
        units[1].ShouldBeSameAs(TestLibrary.ProgramUnits.OPENER.Value);
    }

    [Fact]
    public void ProgramUnits_WhenAClassIsNoTranslatedLibrary_ShouldBeEmpty() =>
        FortranLibraryInfo.Get(typeof(FortranProgramUnitTests)).ProgramUnits.ShouldBeEmpty();

    [Fact]
    public void CurrentProgramUnit_BeforeAnyStatement_ShouldBeNothing()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO());

        // Assert
        io.CurrentProgramUnit.ShouldBeNull();
    }

    [Fact]
    public void CurrentProgramUnit_AfterAStatementThatNamesAUnit_ShouldBeTheProgramUnitTheStatementWasIn()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]));
        var value = 7;

        // Act
        io.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "records"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        var afterOpen = io.CurrentProgramUnit;
        io.WriteUnformatted(TestLibrary.ProgramUnits.WRITER.Value, 11, 1);
        io.Put(&value, 4, 4);
        io.EndWrite().ShouldBe(0);

        // Assert
        afterOpen.ShouldBeSameAs(TestLibrary.ProgramUnits.OPENER.Value);
        io.CurrentProgramUnit.ShouldBeSameAs(TestLibrary.ProgramUnits.WRITER.Value);
    }

    [Fact]
    public void CurrentProgramUnit_AfterAStatementOnACharacterVariable_ShouldBeLeftAsItWas()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]));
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
