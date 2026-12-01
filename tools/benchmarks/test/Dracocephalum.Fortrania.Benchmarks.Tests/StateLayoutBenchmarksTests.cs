using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class StateLayoutBenchmarksTests
{
    [Fact]
    public void Candidates_WhenStateIsCarvedFromTheHeap_ShouldComputeWhatTheBaselinesDo()
    {
        // Arrange: one of them for each layout, so that neither has been
        // run over when the other is.
        using var system = new StateLayoutBenchmarks();
        using var carved = new StateLayoutBenchmarks();
        system.Allocate();
        carved.Allocate();

        // Act
        var touched = (system.TouchEveryUnitInBlocksOfTheSystems(), carved.TouchEveryUnitCarvedFromTheHeap());
        var run = (system.RunOverTablesInBlocksOfTheSystems(), carved.RunOverTablesOfTheHeap());
        var again = (system.TouchEveryUnitInBlocksOfTheSystemsOnceMore(), system.RunOverTablesInBlocksOfTheSystemsOnceMore());

        // Assert: the same numbers from the same code, whichever memory.
        touched.Item2.ShouldBe(touched.Item1);
        run.Item2.ShouldBe(run.Item1);
        again.Item1.ShouldNotBe(0);
        again.Item2.ShouldNotBe(0);
    }
}
