using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class DiskBufferBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileHasABuffer_ShouldWriteAndReadWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new DiskBufferBenchmarks();
        benchmarks.Open();

        // Act
        var written = benchmarks.WriteLines();
        var writtenWithBuffer = benchmarks.WriteLinesWithBuffer();
        var read = benchmarks.ReadRecords();
        var readWithBuffer = benchmarks.ReadRecordsWithBuffer();

        // Assert: no statement fails, and every record begins with its
        // own number, each of the eight read eight times.
        written.ShouldBe(0);
        writtenWithBuffer.ShouldBe(0);
        read.ShouldBe(8 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8));
        readWithBuffer.ShouldBe(read);
    }
}
