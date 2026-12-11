using Shouldly;

namespace Dracocephalum.Fortrania.Conformance.Tests;

public class ConformanceCommandTests
{
    [Fact]
    public void TryReadSuiteOptions_WhenOnlyWhatIsNeededIsGiven_ShouldTakeTheRestAsItIsUnlessSaid()
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), "conformance");

        // Act
        var options = ConformanceCommand.TryReadSuiteOptions(["suite", "--sources", "suite", "--work", "made"], root, out var mistake);

        // Assert
        mistake.ShouldBeEmpty();
        options.ShouldNotBeNull();
        options.Sources.ShouldBe(Path.Combine(root, "suite"));
        options.Work.ShouldBe(Path.Combine(root, "made"));
        options.Pattern.ShouldBe("*.f");
        options.Compiler.ShouldBe("gfortran");
        options.ProgramTimeout.ShouldBe(SuiteOptions.DefaultProgramTimeout);
    }

    [Fact]
    public void TryReadSuiteOptions_WhenEverythingIsGiven_ShouldTakeEach()
    {
        // Act
        var options = ConformanceCommand.TryReadSuiteOptions(
            ["suite", "--work", "made", "--sources", "suite", "--pattern", "*.for", "--compiler", "another", "--timeout", "5"],
            Path.GetTempPath(),
            out _);

        // Assert
        options.ShouldNotBeNull();
        options.Pattern.ShouldBe("*.for");
        options.Compiler.ShouldBe("another");
        options.ProgramTimeout.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("suite --sources a", "suite needs --sources, the folder of the suite's programs, and --work, a folder to make everything under.")]
    [InlineData("suite --sources a --work b --fast yes", "'--fast' is not an option of suite.")]
    [InlineData("suite --sources a --work", "--work is given nothing.")]
    [InlineData("suite --sources a --work b --timeout soon", "--timeout is soon; it is a number of seconds, more than none.")]
    [InlineData("suite --sources a --work b --timeout 0", "--timeout is 0; it is a number of seconds, more than none.")]
    public void TryReadSuiteOptions_WhenTheCommandLineCannotBeFollowed_ShouldSayWhy(string commandLine, string expected)
    {
        // Act
        var options = ConformanceCommand.TryReadSuiteOptions(commandLine.Split(' '), Path.GetTempPath(), out var mistake);

        // Assert
        options.ShouldBeNull();
        mistake.ShouldBe(expected);
    }

    [Theory]
    [InlineData("", ConformanceCommand.Misused, "conformance suite --sources")]
    [InlineData("--help", ConformanceCommand.Agreed, "conformance suite --sources")]
    public async Task RunAsync_WhenAskedNothingOrForHelp_ShouldSayHowItIsUsed(string commandLine, int expected, string said)
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();

        // Act
        var status = await ConformanceCommand.RunAsync(
            commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries), output, error, Path.GetTempPath(), TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        status.ShouldBe(expected);
        output.ToString().ShouldContain(said);
        error.ToString().ShouldBeEmpty();
    }

    [Fact]
    public void TryReadVerifyOptions_WhenBothFoldersAreGiven_ShouldTakeThemFromTheWorkingFolder()
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), "conformance");

        // Act
        var options = ConformanceCommand.TryReadVerifyOptions(["verify", "--work", "made", "--suite", "kept"], root, out var mistake);

        // Assert
        mistake.ShouldBeEmpty();
        options.ShouldNotBeNull();
        options.Suite.ShouldBe(Path.Combine(root, "kept"));
        options.Work.ShouldBe(Path.Combine(root, "made"));
    }

    [Theory]
    [InlineData("verify --suite a", "verify needs --suite, the folder of a suite kept with the tool, and --work, a folder to fetch its archive under.")]
    [InlineData("verify --suite a --work b --sources c", "'--sources' is not an option of verify.")]
    [InlineData("verify --suite", "--suite is given nothing.")]
    public void TryReadVerifyOptions_WhenTheCommandLineCannotBeFollowed_ShouldSayWhy(string commandLine, string expected)
    {
        // Act
        var options = ConformanceCommand.TryReadVerifyOptions(commandLine.Split(' '), Path.GetTempPath(), out var mistake);

        // Assert
        options.ShouldBeNull();
        mistake.ShouldBe(expected);
    }

    [Fact]
    public async Task RunAsync_WhenTheCommandIsNotOne_ShouldSaySo()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();

        // Act
        var status = await ConformanceCommand.RunAsync(["cases"], output, error, Path.GetTempPath(), TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        status.ShouldBe(ConformanceCommand.Misused);
        error.ToString().ShouldStartWith("'cases' is not a command; the commands are suite and verify.");
    }

    [Fact]
    public async Task RunAsync_WhenTheFolderHasNoProgram_ShouldSaySoAndStartNothing()
    {
        // Arrange: a folder that is not there, so no compiler is asked for.
        using var output = new StringWriter();
        using var error = new StringWriter();
        var missing = Path.Combine(AppContext.BaseDirectory, "no-such-suite-" + Guid.NewGuid().ToString("N"));

        // Act
        var status = await ConformanceCommand.RunAsync(
            ["suite", "--sources", missing, "--work", missing + "-work"], output, error, Path.GetTempPath(), TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        status.ShouldBe(ConformanceCommand.Differed);
        error.ToString().ShouldStartWith($"The folder {missing} has no file named *.f.");
        Directory.Exists(missing + "-work").ShouldBeFalse();
    }
}
