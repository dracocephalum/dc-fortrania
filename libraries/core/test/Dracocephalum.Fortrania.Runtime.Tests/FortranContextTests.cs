using System.Runtime.InteropServices;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class FortranContextTests
{
    [Fact]
    public void GetOrCreate_WhenALibraryIsAskedForTheFirstTime_ShouldMakeItAndGiveTheSameOneFromThenOn()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var first = context.GetOrCreate<FirstLibrary>();
        var second = context.GetOrCreate<SecondLibrary>();

        // Assert
        first.Context.ShouldBeSameAs(context);
        context.GetOrCreate<FirstLibrary>().ShouldBeSameAs(first);
        context.GetOrCreate<SecondLibrary>().ShouldBeSameAs(second);
    }

    [Fact]
    public void GetOrCreate_WhenALibraryWasMadeByItsConstructor_ShouldNotKnowItAndMakeAnother()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var made = new FirstLibrary(context);

        // Act
        var wasKnown = context.TryGet<FirstLibrary>(out _);
        var own = context.GetOrCreate<FirstLibrary>();

        // Assert
        wasKnown.ShouldBeFalse();
        own.ShouldNotBeSameAs(made);
        own.Context.ShouldBeSameAs(made.Context);
    }

    [Fact]
    public void GetOrCreate_WhenALibraryCallsIntoAnother_ShouldMakeItOnTheContextsOwnOfThatClass()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var dependent = context.GetOrCreate<Dependent>();

        // Assert
        dependent.First.ShouldBeSameAs(context.GetOrCreate<FirstLibrary>());
        context.GetOrCreate<Dependent>().ShouldBeSameAs(dependent);
    }

    [Fact]
    public void TryGet_WhenTheContextMadeNoLibraryOfTheClass_ShouldGiveNoneAndMakeNone()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        context.GetOrCreate<FirstLibrary>();

        // Act
        var found = context.TryGet<SecondLibrary>(out var library);

        // Assert
        (found, library).ShouldBe((false, null));
        context.TryGet<SecondLibrary>(out _).ShouldBeFalse();
    }

    [Fact]
    public void TryGet_WhenTheContextMadeALibraryOfTheClass_ShouldGiveIt()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var made = context.GetOrCreate<Wrapped<double>>();

        // Act
        var found = context.TryGet<Wrapped<double>>(out var library);

        // Assert
        found.ShouldBeTrue();
        library.ShouldBeSameAs(made);
    }

    [Fact]
    public unsafe void Dispose_WhenAHandlerOfAClosingFileThrows_ShouldGiveTheMemoryBackAllTheSame()
    {
        // Arrange
        var heap = new CountingHeap();
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        var sut = new FortranContext(new FortranContextOptions(), heap, shared);
        sut.StateMemory.Allocate(16);
        sut.IO.FileClosing += (in FortranFileClosing _) => throw new InvalidOperationException("The host's own.");
        sut.IO.Open(Caller, 11, status: "SCRATCH"u8).ShouldBe(0);

        // Act
        var thrown = Should.Throw<InvalidOperationException>(sut.Dispose);

        // Assert
        (thrown.Message, heap.Allocated, heap.Freed).ShouldBe(("The host's own.", 1, 1));
    }

    [Fact]
    public void GetOrCreate_WhenThereAreTwoPrograms_ShouldGiveEachItsOwnLibrary()
    {
        // Arrange
        using var one = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        using var other = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var first = one.GetOrCreate<FirstLibrary>();
        var second = other.GetOrCreate<FirstLibrary>();

        // Assert
        first.ShouldNotBeSameAs(second);
        one.IO.ShouldNotBeSameAs(other.IO);
        one.StateMemory.ShouldNotBeSameAs(other.StateMemory);
    }

    [Fact]
    public void GetOrCreate_WhenManyClassesOfLibraryAreAskedFor_ShouldFindRoomForAll()
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        context.GetOrCreate<FirstLibrary>();
        context.GetOrCreate<SecondLibrary>();
        context.GetOrCreate<Wrapped<int>>();
        context.GetOrCreate<Wrapped<long>>();
        context.GetOrCreate<Wrapped<byte>>();
        context.GetOrCreate<Wrapped<char>>();
        var last = context.GetOrCreate<Wrapped<double>>();

        // Assert
        context.GetOrCreate<Wrapped<double>>().ShouldBeSameAs(last);
    }

    [Fact]
    public void Handle_WhenAskedFor_ShouldStandForTheContextUntilItIsDisposed()
    {
        // Arrange
        var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        using var other = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act
        var handle = context.Handle;

        // Assert
        handle.ShouldNotBe(0);
        context.Handle.ShouldBe(handle);
        other.Handle.ShouldNotBe(handle);
        FortranContext.FromHandle(handle).ShouldBeSameAs(context);
        FortranContext.FromHandle(other.Handle).ShouldBeSameAs(other);

        context.Dispose();
        Should.Throw<ArgumentException>(() => FortranContext.FromHandle(handle));
    }

    [Fact]
    public void FromHandle_WhenAnotherContextHasTakenThePlaceOfOneThatIsGone_ShouldStillRefuseTheOldHandle()
    {
        // Arrange
        var gone = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        var old = gone.Handle;
        gone.Dispose();

        // Act
        var handles = new List<nint>();
        var contexts = new List<FortranContext>();
        for (var index = 0; index < 40; index++)
        {
            contexts.Add(new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO()));
            handles.Add(contexts[^1].Handle);
        }

        // Assert
        handles.ShouldNotContain(old);
        handles.Distinct().Count().ShouldBe(40);
        Should.Throw<ArgumentException>(() => FortranContext.FromHandle(old));
        contexts.ForEach(context => context.Dispose());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(123456789)]
    public void FromHandle_WhenTheValueIsNoHandle_ShouldThrow(int value)
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => FortranContext.FromHandle(value));
    }

    [Fact]
    public void Constructor_WhenGivenWhatAProgramRunOnItsOwnHas_ShouldGiveItTheConsoleItsCommandLineAndLeaveToRunCommands()
    {
        // Act
        using var context = new FortranContext(FortranContextOptions.Standalone, FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        context.IO.Output.ShouldBeSameAs(Console.Out);
        context.IO.Error.ShouldBeSameAs(Console.Error);
        context.IO.Input.ShouldBeSameAs(Console.In);
        context.CommandLine.ShouldBe(Environment.GetCommandLineArgs());
        context.AllowsCommands.ShouldBeTrue();
    }

    [Fact]
    public void Constructor_WhenGivenOptions_ShouldGiveTheProgramWhatTheySay()
    {
        // Arrange
        var clock = new FakeClock();
        var options = new FortranContextOptions
        {
            CommandLine = ["tool", "argument"],
            AllowsCommands = true,
            Clock = clock,
            RecordLengthUnit = 4,
            NewLine = "\n",
        };

        // Act
        using var context = new FortranContext(options, FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        context.CommandLine.ShouldBe(["tool", "argument"]);
        context.AllowsCommands.ShouldBeTrue();
        context.Clock.ShouldBeSameAs(clock);
        context.IO.RecordLengthUnit.ShouldBe(4);
        context.IO.NewLine.ShouldBe("\n");
        context.IO.Output.ShouldBeNull();
    }

    [Fact]
    public void Constructor_WhenTheOptionsNameTheContext_ShouldKeepTheNameAndACopyOfWhatElseTheyGive()
    {
        // Arrange
        var tenant = new object();
        var options = new FortranContextOptions { Name = "left", Properties = { ["tenant"] = tenant } };

        // Act
        using var context = new FortranContext(options, FortranHeap.Native, TestFortran.CreateIO());
        options.Properties["later"] = 1;
        options.Name = "right";

        // Assert
        context.Name.ShouldBe("left");
        context.Properties.Count.ShouldBe(1);
        context.Properties["tenant"].ShouldBeSameAs(tenant);
    }

    [Fact]
    public void Constructor_WhenTheOptionsNameNothing_ShouldLeaveTheContextWithoutANameOrProperties()
    {
        // Act
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        context.Name.ShouldBeEmpty();
        context.Properties.ShouldBeEmpty();
    }

    [Fact]
    public void IO_WhenItIsAContexts_ShouldSayWhichContextItIsOf()
    {
        // Act
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        using var alone = new FortranIOContext(TestFortran.CreateIO());

        // Assert
        context.IO.Context.ShouldBeSameAs(context);
        alone.Context.ShouldBeNull();
    }

    [Fact]
    public void Constructor_WhenTheOptionsTheHeapOrTheFortranIOAreNotGiven_ShouldThrow()
    {
        // Arrange
        var options = new FortranContextOptions();
        using var io = TestFortran.CreateIO();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new FortranContext(null!, FortranHeap.Native, io)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentNullException>(() => new FortranContext(options, null!, io)).ParamName.ShouldBe("heap");
        Should.Throw<ArgumentNullException>(() => new FortranContext(options, FortranHeap.Native, null!)).ParamName.ShouldBe("io");
    }

    [Fact]
    public void Constructor_WhenTheOptionsAreLeftAsMade_ShouldGiveTheProgramNothingButFilesOnDisk()
    {
        // Act
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        context.CommandLine.ShouldBeEmpty();
        context.AllowsCommands.ShouldBeFalse();
        context.Clock.ShouldBeSameAs(TimeProvider.System);
        context.IO.RecordLengthUnit.ShouldBe(1);
        context.IO.NewLine.ShouldBe(Environment.NewLine);
        context.IO.Output.ShouldBeNull();
        context.IO.Input.ShouldBeNull();
        context.OSPlatform.ShouldBeNull();
        context.ProcessArchitecture.ShouldBe(RuntimeInformation.ProcessArchitecture);
    }

    [Theory]
    [InlineData("windows")]
    [InlineData("linux")]
    [InlineData("macos")]
    [InlineData("osx")]
    [InlineData("freebsd")]
    [InlineData("xyz")]
    public void IsOSPlatform_WhenNoSystemIsGiven_ShouldAnswerAsTheMachineDoes(string name)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());

        // Act & Assert
        context.IsOSPlatform(name).ShouldBe(OperatingSystem.IsOSPlatform(name));
    }

    [Theory]
    [InlineData("windows", "windows", true)]
    [InlineData("Windows", "WINDOWS", true)]
    [InlineData("xyz", "XYZ", true)]
    [InlineData("macos", "osx", true)]
    [InlineData("OSX", "macOS", true)]
    [InlineData("macos", "ios", false)]
    [InlineData("linux", "windows", false)]
    [InlineData("xyz", "linux", false)]
    public void IsOSPlatform_WhenASystemIsGiven_ShouldAnswerByItsNameAlone(string given, string asked, bool expected)
    {
        // Arrange
        using var context = new FortranContext(new FortranContextOptions { OSPlatform = OSPlatform.Create(given) }, FortranHeap.Native, TestFortran.CreateIO());

        // Act & Assert
        context.IsOSPlatform(asked).ShouldBe(expected);
        context.OSPlatform.ShouldBe(OSPlatform.Create(given));
    }

    [Theory]
    [InlineData("windows", null, "\r\n")]
    [InlineData("WINDOWS", null, "\r\n")]
    [InlineData("linux", null, "\n")]
    [InlineData("xyz", null, "\n")]
    [InlineData("windows", "\n", "\n")]
    [InlineData("linux", "\r", "\r")]
    public void Constructor_WhenASystemIsGiven_ShouldEndRecordsAsItsLinesEndUnlessTheOptionsSayOtherwise(string system, string? newLine, string expected)
    {
        // Act
        using var context = new FortranContext(new FortranContextOptions { OSPlatform = OSPlatform.Create(system), NewLine = newLine }, FortranHeap.Native, TestFortran.CreateIO());

        // Assert
        context.IO.NewLine.ShouldBe(expected);
    }

    [Fact]
    public unsafe void Dispose_WhenCalled_ShouldCloseTheFilesFreeTheMemoryAndRefuseWhatComesAfter()
    {
        // Arrange
        var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, TestFortran.CreateIO());
        context.GetOrCreate<FirstLibrary>();
        context.StateMemory.Allocate(16);

        // Act
        context.Dispose();
        context.Dispose();

        // Assert
        Should.Throw<ObjectDisposedException>(() => context.StateMemory.Allocate(16));
        Should.Throw<ObjectDisposedException>(() => context.IO.Open(Caller, 11));
        Should.Throw<ObjectDisposedException>(() => context.GetOrCreate<SecondLibrary>());
        Should.Throw<ObjectDisposedException>(() => context.Handle);
    }

    private sealed class FakeClock : TimeProvider;

    private sealed class FirstLibrary(FortranContext context) : FortranLibrary(context), IFortranLibrary<FirstLibrary>
    {
        public static FirstLibrary Create(FortranContext context) => new(context);
    }

    private sealed class SecondLibrary : FortranLibrary, IFortranLibrary<SecondLibrary>
    {
        private SecondLibrary(FortranContext context)
            : base(context)
        {
        }

        public static SecondLibrary Create(FortranContext context) => new(context);
    }

    private sealed class Wrapped<T> : FortranLibrary, IFortranLibrary<Wrapped<T>>
    {
        private Wrapped(FortranContext context)
            : base(context)
        {
        }

        public static Wrapped<T> Create(FortranContext context) => new(context);
    }

    [Fact]
    public async Task Handle_WhenContextsAreMadeAndDisposedOnManyThreadsAtOnce_ShouldStandEachForItsOwnUntilItIsDisposed()
    {
        // Arrange
        using var io = TestFortran.CreateIO();

        // Act: each thread holds a few contexts at a time, so that the
        // table of handles grows while others look in it.
        var threads = Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(
            () => CountMistaken(io),
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)).ToArray();
        var mistaken = (await Task.WhenAll(threads)).Sum();

        // Assert
        mistaken.ShouldBe(0);
    }

    // Makes contexts, takes their handles, and gives how many times a
    // handle gave another context, or still gave one after it was disposed.
    private static int CountMistaken(FortranIO io)
    {
        var mistaken = 0;
        var held = new (FortranContext Context, nint Handle)[16];
        for (var round = 0; round < 50; round++)
        {
            for (var index = 0; index < held.Length; index++)
            {
                var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);
                held[index] = (context, context.Handle);
            }

            foreach (var (context, handle) in held)
            {
                mistaken += ReferenceEquals(FortranContext.FromHandle(handle), context) ? 0 : 1;
                context.Dispose();
                mistaken += IsRefused(handle) ? 0 : 1;
            }
        }

        return mistaken;
    }

    private static bool IsRefused(nint handle)
    {
        try
        {
            FortranContext.FromHandle(handle);
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    // A library that calls into another, as the translator writes one: it
    // is given the other, and its context is the other's.
    private sealed class Dependent(FirstLibrary first) : FortranLibrary(first), IFortranLibrary<Dependent>
    {
        public FirstLibrary First { get; } = first;

        public static Dependent Create(FortranContext context) => new(context.GetOrCreate<FirstLibrary>());
    }
}
