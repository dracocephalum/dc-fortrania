using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class FortranLibraryTests
{
    [Fact]
    public void Constructor_WhenMadeOverAContext_ShouldBeOfThatContext()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        IFortranLibrary sut = new Leaf(context);

        // Assert
        sut.Context.ShouldBeSameAs(context);
    }

    [Fact]
    public void Constructor_WhenMadeOnLibrariesOfOneContext_ShouldBeOfTheirContext()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var sut = new Top(new Leaf(context), new Other(context));

        // Assert
        sut.Context.ShouldBeSameAs(context);
    }

    [Fact]
    public void Constructor_WhenMadeOnLibrariesOfTwoContexts_ShouldRefuseAndNameBoth()
    {
        // Arrange
        using var one = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        using var other = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act & Assert
        Should.Throw<ArgumentException>(() => new Top(new Leaf(one), new Other(other)))
            .Message.ShouldStartWith("The library Other is of another context than Leaf, and the libraries of a program are of one.");
    }

    [Fact]
    public void Constructor_WhenGivenNoContextOrNoLibrary_ShouldRefuse()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new Leaf(null!));
        Should.Throw<ArgumentNullException>(() => new Top(null!, new Other(context)));
        Should.Throw<ArgumentNullException>(() => new Top(new Leaf(context), null!));
    }

    private sealed class Leaf(FortranContext context) : FortranLibrary(context);

    private sealed class Other(FortranContext context) : FortranLibrary(context);

    private sealed class Top(Leaf leaf, Other other) : FortranLibrary(leaf, other);
}
