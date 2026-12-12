using Dracocephalum.Fortrania.Emit;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// What is written going into a class that stands inside others, and a
/// reference to another class that says how its instance is reached: what
/// a module with procedures of its own stands on.
/// </summary>
public class CSharpEmitterContainerTests
{
    private const string Source = "      SUBROUTINE S ( X )\n      DOUBLE PRECISION X\n      X = 1.0D0\n      END\n";

    [Fact]
    public void Emit_WhenTheClassStandsInsideOthers_ShouldWriteTheUnitInsideAPartOfEach()
    {
        // Arrange
        var options = new EmitOptions("N", "LIMITS")
        {
            EnclosingClasses = ["public unsafe partial class C", "public static partial class Modules"],
        };

        // Act
        var lines = TranslatedProgram.Translate(Source, options)[0].ReplaceLineEndings("\n").Split('\n');

        // Assert: each class inside the one before, and closed in turn.
        var opened = Array.FindIndex(lines, line => line == "public unsafe partial class C");
        opened.ShouldBeGreaterThan(0);
        lines[opened + 1].ShouldBe("{");
        lines[opened + 2].ShouldBe("    public static partial class Modules");
        lines[opened + 4].ShouldBe("        public unsafe partial class LIMITS");
        lines.ShouldContain("            public void S(double* x)");
        lines[^4..].ShouldBe(["        }", "    }", "}", string.Empty]);
    }

    [Fact]
    public void Emit_WhenTheClassStandsInItsNamespace_ShouldWriteItAsBefore()
    {
        // Act
        var lines = TranslatedProgram.Translate(Source, new EmitOptions("N", "C"))[0].ReplaceLineEndings("\n").Split('\n');

        // Assert
        lines.ShouldContain("public unsafe partial class C");
        lines.ShouldContain("    public void S(double* x)");
        lines[^2..].ShouldBe(["}", string.Empty]);
    }

    [Fact]
    public void Accessor_WhenAReferenceSaysHowItsInstanceIsReached_ShouldBeThatAndOtherwiseTheFieldNamedForTheClass()
    {
        // Arrange
        var given = new LibraryReference("N", "Other", _ => null);
        var reached = new LibraryReference("N", "Other", _ => null) { AccessPath = "_library" };

        // Act & Assert
        given.Accessor.ShouldBe("_Other");
        reached.Accessor.ShouldBe("_library");
    }
}
