using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What becomes of a unit whose file throws as it is closed: the unit is
/// closed all the same, and so is every other.
/// </summary>
public class FortranIOContextFailingCloseTests
{
    [Fact]
    public void Close_WhenTheFileThrowsAsItIsClosed_ShouldGiveAStatusAndCountTheUnitNoLonger()
    {
        // Arrange: a FortranIO that counts the units on each file, which
        // being synchronized makes it do.
        var files = new FailingProvider(new MemoryFileProvider(FortranHeap.Native));
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(FailingProvider), IsSynchronized = true }, providers: [files]);
        using var sut = new FortranIOContext(shared);
        sut.Open(Caller, 11, file: "a"u8).ShouldBe(0);

        // Act
        var status = sut.Close(Caller, 11);

        // Assert
        status.ShouldNotBe(0);
        (files.Closed, shared.FileEntries.Sum(entry => entry.UnitCount)).ShouldBe((1, 0));
    }

    [Fact]
    public void Dispose_WhenAFileThrowsAsItIsClosed_ShouldCloseEveryUnitAndLetTheExceptionOut()
    {
        // Arrange
        var files = new FailingProvider(new MemoryFileProvider(FortranHeap.Native));
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(FailingProvider), IsSynchronized = true }, providers: [files]);
        var sut = new FortranIOContext(shared);
        sut.Open(Caller, 11, file: "a"u8).ShouldBe(0);
        sut.Open(Caller, 200, file: "b"u8).ShouldBe(0);

        // Act
        var thrown = Should.Throw<IOException>(sut.Dispose);

        // Assert
        thrown.Message.ShouldBe("The disk is full.");
        (files.Closed, shared.FileEntries.Sum(entry => entry.UnitCount)).ShouldBe((2, 0));
    }

    // Gives the files of another provider, each of which closes and then
    // says it could not, as a file does whose last bytes found no room.
    private sealed class FailingProvider(IFortranFileProvider inner) : DelegatingFortranFileProvider(inner)
    {
        public int Closed { get; private set; }

        public override FortranFile Open(in FortranFileRequest request) => new FailingFile(this, base.Open(in request));

        private sealed class FailingFile(FailingProvider owner, FortranFile inner) : DelegatingFortranFile(inner)
        {
            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                owner.Closed++;
                throw new IOException("The disk is full.");
            }
        }
    }
}
