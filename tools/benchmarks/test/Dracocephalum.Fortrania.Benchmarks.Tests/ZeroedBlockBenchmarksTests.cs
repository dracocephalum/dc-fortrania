using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class ZeroedBlockBenchmarksTests
{
    [Fact]
    public void Candidates_WhenABlockIsTakenAsZero_ShouldFindItAsZeroAsOneWrittenOver()
    {
        // Arrange
        var sut = new ZeroedBlockBenchmarks();

        // Act: each gives the sum of what it found where it wrote.
        long[] tables =
        [
            sut.TakeATableAndWriteZerosOverIt(),
            sut.TakeATableAndWriteZerosOverItOnceMore(),
            sut.TakeATableOfTheHeapAsZero(),
            sut.TakeATableAsAUnitsState(),
        ];
        long[] chunks =
        [
            sut.TakeAChunkAndWriteZerosOverIt(),
            sut.TakeAChunkAndWriteZerosOverItOnceMore(),
            sut.TakeAChunkOfTheHeapAsZero(),
        ];
        long[] plain =
        [
            sut.TakeAMegabyteOfTheSystemAtAnAlignment(),
            sut.TakeAMegabyteOfTheSystemAtAnAlignmentOnceMore(),
            sut.TakeAMegabyteOfTheHeap(),
        ];

        // Assert
        tables.ShouldAllBe(found => found == 0);
        chunks.ShouldAllBe(found => found == 0);
        plain.ShouldAllBe(found => found == 0);
    }
}
