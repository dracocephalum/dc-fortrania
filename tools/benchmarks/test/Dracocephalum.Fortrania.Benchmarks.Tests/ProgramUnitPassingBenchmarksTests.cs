using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class ProgramUnitPassingBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheyPassTheProgramUnitAnotherWay_ShouldDoTheSameStatements()
    {
        // Arrange
        var asObject = new ProgramUnitPassingBenchmarks();
        var asType = new ProgramUnitPassingBenchmarks();
        var asTypeArgument = new ProgramUnitPassingBenchmarks();

        // Act
        var expected = asObject.PassAnObject();

        // Assert
        expected.ShouldBe(BenchmarkConfig.Repeats / 2);
        asType.PassAType().ShouldBe(expected);
        asTypeArgument.PassATypeArgument().ShouldBe(expected);
        new ProgramUnitPassingBenchmarks().PassATypeArgumentWrittenInLine().ShouldBe(expected);
        new ProgramUnitPassingBenchmarks().PassAnInstanceOfItsClass().ShouldBe(expected);
    }
}
