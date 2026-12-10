using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// <c>PAUSE</c>: the context tells whoever listens, and the program goes
/// on only where the answer is to resume; and what the exception that
/// ends a program says of why it ended.
/// </summary>
public unsafe class FortranContextPauseTests
{
    [Fact]
    public void Pause_WhenNobodyIsTold_ShouldEndTheProgramAndSayThatItPaused()
    {
        // Arrange
        using var context = Create(new FortranContextOptions());
        var library = new PausingLibrary(context);

        // Act
        var stop = Should.Throw<FortranStopException>(() => context.Pause(library, Caller, "mount tape 7"u8));

        // Assert: zero is what the reference compiler's program ends with.
        stop.Reason.ShouldBe(FortranStopReason.Pause);
        stop.Text.ShouldBe("mount tape 7");
        stop.ExitCode.ShouldBe(0);
        stop.Library.ShouldBeSameAs(library);
        stop.ProgramUnit.ShouldBeSameAs(Caller);
    }

    [Theory]
    [InlineData(FortranPauseResponse.Resume, false)]
    [InlineData(FortranPauseResponse.Stop, true)]
    public void Pause_WhenSomeoneIsTold_ShouldDoAsTheAnswerSays(FortranPauseResponse response, bool stops)
    {
        // Arrange
        using var context = Create(new FortranContextOptions());
        var library = new PausingLibrary(context);
        var told = new List<string>();
        context.Pausing += (_, pausing) =>
        {
            told.Add($"{pausing.ProgramUnit.Name} of {pausing.Library.GetType().Name}: {pausing.Text}");
            pausing.Response = response;
        };

        // Act
        var thrown = Record.Exception(() =>
        {
            context.Pause(library, Caller);
            context.Pause(library, Caller, "7"u8);
        });

        // Assert
        (thrown is FortranStopException).ShouldBe(stops);
        told.ShouldBe(stops ? ["CALLER of PausingLibrary: "] : ["CALLER of PausingLibrary: ", "CALLER of PausingLibrary: 7"]);
    }

    [Theory]
    [InlineData("go\n", false)]
    [InlineData("  go  \n", false)]
    [InlineData("stop\n", true)]
    [InlineData("\n", true)]
    [InlineData("", true)]
    public void Pause_WhenTheContextUsesTheConsoleAndNobodyIsTold_ShouldAskAtTheKeyboardAsTheReferenceCompilerDoes(string typed, bool stops)
    {
        // Arrange
        using var context = Create(new FortranContextOptions { UsesConsole = true });
        var library = new PausingLibrary(context);
        using var error = new StringWriter { NewLine = "\n" };
        context.IO.Error = error;
        context.IO.Input = new StringReader(typed);

        // Act
        var thrown = Record.Exception(() => context.Pause(library, Caller, "7"u8));

        // Assert
        (thrown is FortranStopException).ShouldBe(stops);
        error.ToString().ShouldBe(
            "PAUSE 7\nTo resume execution, type go.  Other input will terminate the job.\n" + (stops ? string.Empty : "RESUMED\n"));
    }

    [Fact]
    public void Exit_WhenAProgramCallsIt_ShouldSayThatItDidAndWithWhat()
    {
        // Arrange
        using var context = Create(new FortranContextOptions());
        var library = new PausingLibrary(context);
        var status = 3;
        FortranStopException? stop = null;

        // Act
        try
        {
            context.Exit(library, Caller, &status);
        }
        catch (FortranStopException caught)
        {
            stop = caught;
        }

        // Assert
        stop.ShouldNotBeNull().Reason.ShouldBe(FortranStopReason.Exit);
        stop.ExitCode.ShouldBe(3);
        Should.Throw<FortranStopException>(() => context.Exit(library, Caller)).ExitCode.ShouldBe(0);
        new FortranStopException(7).Reason.ShouldBe(FortranStopReason.Stop);
        new FortranStopException(0, "DONE"u8).Text.ShouldBe("DONE");
        stop.Library.ShouldBeSameAs(library);
        stop.ProgramUnit.ShouldBeSameAs(Caller);
        new FortranStopException(7).Library.ShouldBeNull();
        var said = new FortranStopException(library, Caller, 0, "DONE"u8);
        said.Library.ShouldBeSameAs(library);
        said.ProgramUnit.ShouldBeSameAs(Caller);
        said.Text.ShouldBe("DONE");
    }

    private static FortranContext Create(FortranContextOptions options) => new(options, FortranHeap.Native, TestFortran.CreateIO());

    private sealed class PausingLibrary(FortranContext context) : FortranLibrary(context);
}
