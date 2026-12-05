using Shouldly;

namespace Dracocephalum.Fortrania.Benchmarks.Tests;

public class OpenCloseBenchmarksTests
{
    [Fact]
    public void Benchmarks_WhenRunOnce_ShouldOpenCloseAndFindTheFileEveryTime()
    {
        // Arrange
        using var benchmarks = new OpenCloseBenchmarks();
        benchmarks.Open();

        // Act
        var ofTheProviders = benchmarks.OpenAFileOfTheProvidersAndDisposeIt();
        var ofAUnit = benchmarks.OpenAUnitAndCloseIt();
        var inquired = benchmarks.InquireAboutAFile();

        // Assert: a file of no bytes, every status zero, and the file
        // there each time it is asked about.
        (ofTheProviders, ofAUnit, inquired).ShouldBe((0, 0, BenchmarkConfig.Repeats));
    }
}
