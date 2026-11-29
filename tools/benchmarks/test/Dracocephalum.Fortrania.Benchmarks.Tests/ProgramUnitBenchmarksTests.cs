using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class ProgramUnitBenchmarksTests
{
    [Fact]
    public void Candidates_WhenTheyNoteTheProgramUnitOnceMore_ShouldReadWhatTheBaselineReads()
    {
        // Arrange
        using var benchmarks = new ProgramUnitBenchmarks();
        benchmarks.Open();

        // Act
        var read = benchmarks.ReadRecord();
        var stored = benchmarks.ReadRecordAndStoreOnceMore();
        var storedBy = benchmarks.Noted;
        var passed = benchmarks.ReadRecordAndPassOnceMore();
        var numbered = benchmarks.ReadRecordAndStoreUnitAndRecordOnceMore();

        // Assert: every record is filled with its own number, and each
        // of the eight is read eight times.
        read.ShouldBe(8 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8));
        stored.ShouldBe(read);
        passed.ShouldBe(read);
        numbered.ShouldBe(read);
        benchmarks.NotedRecord.ShouldBe(8);
        storedBy.ShouldBeSameAs(ProgramUnitBenchmarks.ProgramUnits.READER.Value);
    }
}
