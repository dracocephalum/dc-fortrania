using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class DiskStoreBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileIsInMemory_ShouldReadWhatTheBaselineDoes()
    {
        // Arrange
        using var benchmarks = new DiskStoreBenchmarks();
        benchmarks.Open();

        // Act
        var fromDisk = benchmarks.ReadRecordsFromDisk();
        var loaded = benchmarks.ReadRecordsOfAFileLoaded();
        var mapped = benchmarks.ReadRecordsOfAFileMapped();

        // Assert: no statement fails, and every record begins with its
        // own number, each of the eight read eight times.
        fromDisk.ShouldBe(8 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8));
        loaded.ShouldBe(fromDisk);
        mapped.ShouldBe(fromDisk);
    }
}
