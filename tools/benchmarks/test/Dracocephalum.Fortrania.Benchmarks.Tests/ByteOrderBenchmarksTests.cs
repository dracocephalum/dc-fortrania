using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class ByteOrderBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileIsOfTheOtherOrder_ShouldWriteAndReadWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new ByteOrderBenchmarks();
        benchmarks.Open();

        // Act
        var written = benchmarks.WriteRecords();
        var writtenOther = benchmarks.WriteRecordsOfTheOtherOrder();
        var read = benchmarks.ReadRecords();
        var readOnceMore = benchmarks.ReadRecordsOnceMore();
        var readOther = benchmarks.ReadRecordsOfTheOtherOrder();

        // Assert: no statement fails, and every record begins with the
        // last three bits of its number, each of the eight values eight
        // times.
        written.ShouldBe(0);
        writtenOther.ShouldBe(0);
        read.ShouldBe(8 * (0 + 1 + 2 + 3 + 4 + 5 + 6 + 7));
        readOnceMore.ShouldBe(read);
        readOther.ShouldBe(read);
    }
}
