using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class HeapBenchmarksTests
{
    [Fact]
    public void Candidate_WhenItCarvesFromTheHeap_ShouldGiveBlocksAlignedAsTheSystemsAre()
    {
        // Arrange
        var benchmarks = new HeapBenchmarks();

        // Act: each sums what its addresses are past a multiple of 16.
        var system = benchmarks.TakeABlockOfTheSystemsForEachUnit();
        var carved = benchmarks.CarveEachUnitFromTheContextsHeap();

        // Assert
        system.ShouldBe(0);
        carved.ShouldBe(0);
    }
}
