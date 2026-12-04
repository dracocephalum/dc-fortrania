using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class SynchronizedFileBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheFileIsSynchronized_ShouldReadAndWriteWhatTheBaselinesDo()
    {
        // Arrange
        using var benchmarks = new SynchronizedFileBenchmarks();
        benchmarks.Open();

        // Act
        int[] written =
        [
            benchmarks.WriteRecordsOfAFileInMemory(),
            benchmarks.WriteRecordsOfAFileInMemoryOnceMore(),
            benchmarks.WriteRecordsOfAFileInMemorySynchronized(),
            benchmarks.WriteRecordsOfAFileHeld(),
            benchmarks.WriteRecordsOfAFileHeldOnceMore(),
            benchmarks.WriteRecordsOfAFileHeldSynchronized(),
        ];
        int[] read =
        [
            benchmarks.ReadRecordsOfAFileInMemory(),
            benchmarks.ReadRecordsOfAFileInMemoryOnceMore(),
            benchmarks.ReadRecordsOfAFileInMemorySynchronized(),
            benchmarks.ReadRecordsOfAFileHeld(),
            benchmarks.ReadRecordsOfAFileHeldOnceMore(),
            benchmarks.ReadRecordsOfAFileHeldSynchronized(),
        ];

        // Assert: no statement fails, and every file reads alike.
        written.ShouldAllBe(sum => sum == 0);
        read.ShouldAllBe(sum => sum == read[0]);
    }
}
