using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class MemoryFileBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileIsInEitherLayout_ShouldReadAndWriteWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new MemoryFileBenchmarks();
        benchmarks.Open();

        // Act
        var array = benchmarks.ReadRecordsOfAnArray();
        var onceMore = benchmarks.ReadRecordsOfAnArrayOnceMore();
        var pieces = benchmarks.ReadRecordsOfPieces();
        var block = benchmarks.ReadRecordsOfABlock();
        var written = benchmarks.WriteRecordsOfPieces() + benchmarks.WriteRecordsOfPiecesOnceMore() + benchmarks.WriteRecordsOfABlock();
        var afterWriting = (benchmarks.ReadRecordsOfPieces(), benchmarks.ReadRecordsOfABlock());

        // Assert: no statement fails, and every record begins with the
        // last three bits of its number, each of the eight values eight
        // times over the records read.
        array.ShouldBe(8 * (0 + 1 + 2 + 3 + 4 + 5 + 6 + 7));
        onceMore.ShouldBe(array);
        pieces.ShouldBe(array);
        block.ShouldBe(array);
        written.ShouldBe(0);
        afterWriting.ShouldBe((array, array));
    }
}
