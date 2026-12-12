using Dracocephalum.Fortrania.Syntax;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Syntax;

/// <summary>
/// Procedures that stand inside a unit after its <c>CONTAINS</c>, as
/// Fortran 90 has them: those of a module, those of a procedure, and one
/// inside the other.
/// </summary>
public class SourceParserContainsTests
{
    [Fact]
    public void Parse_WhenAModuleHasProceduresAfterContains_ShouldHoldEachInTheModule()
    {
        // Act
        var file = Parse(
            "module shapes",
            "   integer, parameter :: sides = 4",
            "contains",
            "   subroutine draw ( n )",
            "      integer n",
            "      n = sides",
            "   end subroutine draw",
            "   logical function is_closed ( n )",
            "      integer n",
            "      is_closed = n > 2",
            "   end function is_closed",
            "end module shapes",
            "subroutine after",
            "end subroutine after");

        // Assert: the module is one unit of the file, and its procedures
        // are the module's and no units of the file.
        file.Units.Count.ShouldBe(2);
        var module = file.Units[0];
        module.Header.ShouldNotBeNull().Statement.ShouldBeOfType<Statement.Module>().Name.ShouldBe("SHAPES");
        module.Body.Count.ShouldBe(1);
        module.Contained.Count.ShouldBe(2);
        module.Contained[0].Header.ShouldNotBeNull().Statement.ShouldBeOfType<Statement.Subroutine>().Name.ShouldBe("DRAW");
        var function = module.Contained[1].Header.ShouldNotBeNull().Statement.ShouldBeOfType<Statement.Function>();
        function.Name.ShouldBe("IS_CLOSED");
        function.ReturnType.ShouldNotBeNull().Type.ShouldBe(DataType.Logical);
        module.Contained[0].Body.Count.ShouldBe(2);
        module.Contained[1].Contained.ShouldBeEmpty();
        file.Units[1].Header.ShouldNotBeNull().Statement.ShouldBeOfType<Statement.Subroutine>().Name.ShouldBe("AFTER");
        file.Units[1].Contained.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_WhenAProcedureOfAModuleHasOneOfItsOwn_ShouldHoldItInThatProcedure()
    {
        // Act
        var file = Parse(
            "module outer",
            "contains",
            "   subroutine middle",
            "      call inner",
            "   contains",
            "      subroutine inner",
            "      end subroutine inner",
            "   end subroutine middle",
            "end module outer");

        // Assert
        var middle = file.Units.ShouldHaveSingleItem().Contained.ShouldHaveSingleItem();
        middle.Body.Count.ShouldBe(1);
        middle.Contained.ShouldHaveSingleItem().Header.ShouldNotBeNull().Statement.ShouldBeOfType<Statement.Subroutine>().Name.ShouldBe("INNER");
    }

    [Theory]
    [InlineData("subroutine s|contains|contains|end subroutine s", "CONTAINS stands once in a program unit, after its statements.")]
    [InlineData("contains", "CONTAINS stands once in a program unit, after its statements.")]
    [InlineData("subroutine s|contains|x = 1|end subroutine s", "Only procedures stand after CONTAINS, each from its heading to its END.")]
    [InlineData("subroutine s|if ( x > 0 ) then|contains|end subroutine s", "CONTAINS stands with the block IF on line 2 still open.")]
    [InlineData("subroutine s|subroutine t|end subroutine t|end subroutine s", "A program unit starts before the END of the one before it.")]
    [InlineData("module m|contains|subroutine t", "The file ends before the END of its last program unit.")]
    public void Parse_WhenContainsOrWhatFollowsItIsMisplaced_ShouldSayHow(string text, string expected)
    {
        // Act & Assert
        Should.Throw<FortranSyntaxException>(() => Parse(text.Split('|'))).Message.ShouldContain(expected);
    }

    private static SourceFile Parse(params string[] lines)
    {
        using var reader = new StringReader(string.Join('\n', lines));
        return SourceParser.Parse(FreeFormReader.Read(reader));
    }
}
