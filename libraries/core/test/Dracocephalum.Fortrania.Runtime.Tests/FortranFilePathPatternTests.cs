using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class FortranFilePathPatternTests
{
    [Theory]
    [InlineData("data/*.bsp", "data/de440.bsp", true)]
    [InlineData("data/*.bsp", "data/deep/de440.bsp", false)]
    [InlineData("data/*.bsp", "data/de440.tpc", false)]
    [InlineData("data/**", "data/de440.bsp", true)]
    [InlineData("data/**", "data/deep/deeper/de440.bsp", true)]
    [InlineData("data/**", "data", true)]
    [InlineData("data/**", "other/de440.bsp", false)]
    [InlineData("**/*.log", "run.log", true)]
    [InlineData("**/*.log", "logs/day/run.log", true)]
    [InlineData("**/*.log", "logs/run.dat", false)]
    [InlineData("data/**/k?.tpc", "data/a/b/k1.tpc", true)]
    [InlineData("data/**/k?.tpc", "data/k12.tpc", false)]
    [InlineData("*", "fort.12", true)]
    [InlineData("*", "deep/fort.12", false)]
    [InlineData("a*b*c", "aXXbYYc", true)]
    [InlineData("a*b*c", "aXXbYY", false)]
    [InlineData("data/x.bsp", "./data//x.bsp", true)]
    [InlineData("data\\x.bsp", "data/x.bsp", true)]
    [InlineData("data/x.bsp", "data\\x.bsp", true)]
    [InlineData("data/x.bsp", "../data/x.bsp", false)]
    [InlineData("data/x.bsp", "", false)]
    public void IsMatch_WhenANameIsAskedAbout_ShouldTakeItAsThePatternSays(string pattern, string name, bool isMatch)
    {
        // Arrange
        var sut = new FortranFilePathPattern(pattern);

        // Act & Assert
        sut.IsMatch(name).ShouldBe(isMatch);
    }

    [Fact]
    public void IsMatch_WhenThePatternIsFromTheRoot_ShouldMatchTheNameMadeFull()
    {
        // Arrange: a folder from the root, and names of a file in it given
        // from the working directory and with a step back.
        var folder = Path.Combine(Environment.CurrentDirectory, "rooted");
        var sut = new FortranFilePathPattern(Path.Combine(folder, "**"));

        // Act & Assert
        sut.IsMatch(Path.Combine("rooted", "x.bsp")).ShouldBeTrue();
        sut.IsMatch(Path.Combine("rooted", "..", "rooted", "deep", "x.bsp")).ShouldBeTrue();
        sut.IsMatch(Path.Combine("elsewhere", "x.bsp")).ShouldBeFalse();
    }

    [Fact]
    public void IsMatch_WhenTheCaseDiffers_ShouldTakeItAsTheFileSystemOfTheMachineDoes()
    {
        // Arrange
        var sut = new FortranFilePathPattern("Data/*.BSP");

        // Act & Assert
        sut.IsMatch("data/de440.bsp").ShouldBe(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS());
        sut.IsMatch("Data/de440.BSP").ShouldBeTrue();
    }
}
