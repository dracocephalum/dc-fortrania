using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The common blocks of a context: declared by each library when it is
/// made, given their storage on the first use, and of a fixed size after.
/// </summary>
public unsafe class FortranCommonBlockTests
{
    [Fact]
    public void Allocate_WhenLibrariesDeclaredDifferentSizes_ShouldGiveTheBlockTheLargestAndZeroIt()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var first = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 16, "First");
        var second = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 4096, "Second");

        // Act
        (first.Address == null).ShouldBeTrue();
        var address = first.Allocate();

        // Assert
        second.ShouldBeSameAs(first);
        first.Size.ShouldBe(4096);
        ((nint)first.Address).ShouldBe((nint)address);
        ((nint)first.Allocate()).ShouldBe((nint)address);
        new ReadOnlySpan<byte>(address, 4096).IndexOfAnyExcept((byte)0).ShouldBe(-1);
        context.Heap.GetBytes(FortranHeapUsage.CommonBlocks).ShouldBeGreaterThanOrEqualTo(4096);
    }

    [Fact]
    public void DeclareCommonBlock_WhenTheBlockHasItsStorage_ShouldTakeALibraryThatFitsAndRefuseOneThatDoesNot()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var block = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 64, "First");
        var address = block.Allocate();

        // Act
        var joined = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 32, "Smaller");
        var refused = Should.Throw<InvalidOperationException>(() => context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 65, "Larger"));

        // Assert
        joined.ShouldBeSameAs(block);
        ((nint)joined.Address).ShouldBe((nint)address);
        block.Size.ShouldBe(64);
        refused.Message.ShouldBe(
            "The common block BLK of Contoso.Numerics has its storage, 64 bytes as First declares it, and the library Larger declares it with 65. "
            + "Storage that is in use cannot grow: make the library before any procedure that uses the block runs.");
    }

    [Fact]
    public void Allocate_WhenTheBlockWasGivenWhatStoresItsFirstValues_ShouldRunItOnceOnStorageThatIsZero()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var block = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "BLK", 8, "First");
        var runs = 0;
        var wasZero = false;
        block.SetInitialValues("First.DATA", () =>
        {
            runs++;
            wasZero = *(long*)block.Address == 0;
            *(int*)block.Address = 41;
        });

        // Act: a second library of the class brings the same values.
        block.SetInitialValues("First.DATA", () => runs += 10);
        var address = block.Allocate();
        block.Allocate();

        // Assert
        runs.ShouldBe(1);
        wasZero.ShouldBeTrue();
        (*(int*)address).ShouldBe(41);
    }

    [Fact]
    public void SetInitialValues_WhenAnotherGivesThemOrTheBlockHasItsStorage_ShouldRefuse()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var given = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "GIVEN", 8, "First");
        var taken = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "TAKEN", 8, "First");
        given.SetInitialValues("First.ONE", () => { });
        taken.Allocate();

        // Act
        var twice = Should.Throw<InvalidOperationException>(() => given.SetInitialValues("Second.TWO", () => { }));
        var late = Should.Throw<InvalidOperationException>(() => taken.SetInitialValues("Second.TWO", () => { }));

        // Assert
        twice.Message.ShouldBe(
            "The common block GIVEN of Contoso.Numerics is given its first values by First.ONE, and Second.TWO would give them too. A block has them from one block data subprogram.");
        late.Message.ShouldBe(
            "The common block TAKEN of Contoso.Numerics has its storage, and Second.TWO comes with its first values, which it would never be given. "
            + "Make the library before any procedure that uses the block runs.");
    }

    [Fact]
    public void DeclareCommonBlock_WhenTwoScopesUseOneName_ShouldGiveEachItsOwnBlock()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var first = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", "WORK", 8, "First");
        var other = context.SharedMemory.DeclareCommonBlock("Contoso.Geometry", "WORK", 8, "Other");
        var blank = context.SharedMemory.DeclareCommonBlock("Contoso.Numerics", string.Empty, 8, "First");

        // Assert
        other.ShouldNotBeSameAs(first);
        blank.ShouldNotBeSameAs(first);
        ((nint)other.Allocate()).ShouldNotBe((nint)first.Allocate());
        other.Scope.ShouldBe("Contoso.Geometry");
        blank.Name.ShouldBeEmpty();
    }
}
