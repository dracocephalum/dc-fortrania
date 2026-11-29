using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class SequentialRecordBenchmarksTests
{
    [Fact]
    public void Candidates_WhenRecordsAreInSequence_ShouldWriteAndReadWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new SequentialRecordBenchmarks();
        benchmarks.Open();

        // Act
        var written = benchmarks.WriteRecordsByNumber();
        var writtenInSequence = benchmarks.WriteRecordsInSequence();
        var read = benchmarks.ReadRecordsByNumber();
        var readOnceMore = benchmarks.ReadRecordsByNumberOnceMore();
        var readInSequence = benchmarks.ReadRecordsInSequence();

        // Assert: no statement fails, and every record begins with its
        // number's last three bits, each of the eight values eight times.
        written.ShouldBe(0);
        writtenInSequence.ShouldBe(0);
        read.ShouldBe(8 * (0 + 1 + 2 + 3 + 4 + 5 + 6 + 7));
        readOnceMore.ShouldBe(read);
        readInSequence.ShouldBe(read);
    }
}
