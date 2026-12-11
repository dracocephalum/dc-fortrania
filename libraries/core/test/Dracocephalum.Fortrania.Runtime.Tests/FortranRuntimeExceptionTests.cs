using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What a host catches to catch everything a running program may hand
/// it.
/// </summary>
public class FortranRuntimeExceptionTests
{
    [Fact]
    public void Catch_WhenAStatementFailsAProgramStopsOrCallsRunTooDeep_ShouldTakeEachAsOneKind()
    {
        // Arrange
        Exception[] thrown = [new FortranIOException(17, "The file exists."), new FortranStopException(3), new FortranCallbackDepthException(16)];

        // Act & Assert
        thrown.ShouldAllBe(exception => exception is FortranRuntimeException);
        ((FortranCallbackDepthException)thrown[2]).Limit.ShouldBe(16);
    }

    [Fact]
    public void Push_WhenCallsRunDeeperThanTheContextAllows_ShouldBeCaughtAsTheProgramsOwnAndSayTheLimit()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { CallbackDepth = 1 }, FortranHeap.Native, TestFortran.CreateIO());
        context.StaticLayoutArena.Push();
        context.StaticLayoutArena.Push();

        // Act
        var thrown = Should.Throw<FortranRuntimeException>(context.StaticLayoutArena.Push);

        // Assert
        thrown.ShouldBeOfType<FortranCallbackDepthException>().Limit.ShouldBe(1);
    }
}
