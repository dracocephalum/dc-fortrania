using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class DiskMemoryBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileIsInMemory_ShouldReadAndWriteWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new DiskMemoryBenchmarks();
        benchmarks.Open();

        // Act
        var written = benchmarks.WriteRecordsToDisk() + benchmarks.WriteRecordsToASnapshot() + benchmarks.WriteRecordsToAFileMapped();
        int[] read =
        [
            benchmarks.ReadRecordsFromDisk(),
            benchmarks.ReadRecordsOfASnapshot(),
            benchmarks.ReadRecordsOfAFileMapped(),
            benchmarks.ReadRecordsOfASnapshotOnlyRead(),
            benchmarks.ReadRecordsOfASnapshotOnlyReadOnceMore(),
            benchmarks.ReadRecordsOfASnapshotThatMayBeWritten(),
            benchmarks.ReadRecordsOfAFileMappedOnlyRead(),
            benchmarks.ReadRecordsOfAFileMappedThatMayBeWritten(),
            benchmarks.ReadRecordsFromDiskOfAFileCopiedWhenWritten(),
            benchmarks.ReadRecordsOfAFileCopiedSinceItWasWritten(),
        ];

        // Assert: no statement fails, and every record begins with its
        // own number, each of the eight read eight times.
        written.ShouldBe(0);
        read.ShouldAllBe(sum => sum == 8 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8));
    }
}
