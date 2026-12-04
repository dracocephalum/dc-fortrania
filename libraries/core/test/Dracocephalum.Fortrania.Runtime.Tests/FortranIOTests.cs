using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranIOTests
{
    [Fact]
    public void Open_WhenARuleGivesAFileToAProviderByName_ShouldGoThereAndTheRestToTheDefault()
    {
        // Arrange
        var logs = new RecordingFileProvider { Name = "logs" };
        var rest = new RecordingFileProvider { Name = "rest" };
        var options = new FortranIOOptions
        {
            DefaultProvider = "rest",
            Rules = [new FortranFileRule { Path = "logs/**", Provider = "logs" }],
        };
        using var io = new FortranIOContext(TestFortran.CreateIO(options, providers: [logs, rest]));

        // Act
        io.Open(Caller, 11, file: "logs/run.log"u8, status: "NEW"u8).ShouldBe(0);
        io.Open(Caller, 12, file: "data"u8, status: "NEW"u8).ShouldBe(0);

        // Assert
        logs.Opened?.Name.ShouldBe("logs/run.log");
        rest.Opened?.Name.ShouldBe("data");
        (logs.Count, rest.Count).ShouldBe((1, 1));
    }

    [Fact]
    public void Open_WhenNoProviderIsGiven_ShouldFailAsForAFileThatIsNotThere()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(providers: []));

        // Act
        var named = io.Open(Caller, 11, file: "a"u8);
        var namedError = io.LastError;
        var scratch = io.Open(Caller, 12, status: "SCRATCH"u8);

        // Assert
        named.ShouldBe(2);
        namedError.ShouldBe("No provider takes the file a.");
        scratch.ShouldBe(2);
    }

    [Fact]
    public void Open_WhenAProviderTakesIt_ShouldHandOverWhatTheStatementSaidAndWhoAsked()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var context = new FortranContext(new FortranContextOptions { Name = "left", RecordLengthUnit = 4 }, FortranHeap.Native, TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]));

        // Act
        context.IO.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "records  "u8, status: "new"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);

        // Assert
        var request = provider.Opened.ShouldNotBeNull();
        request.IO.ShouldBeSameAs(context.IO);
        request.Context.ShouldBeSameAs(context);
        request.Context?.Name.ShouldBe("left");
        request.ProgramUnit.ShouldBeSameAs(TestLibrary.ProgramUnits.OPENER.Value);
        request.Unit.ShouldBe(11);
        request.Name.ShouldBe("records");
        request.Status.ShouldBe(FortranFileStatus.New);
        request.AccessMethod.ShouldBe(FortranFileAccessMethod.Direct);
        request.Form.ShouldBe(FortranFileForm.Unformatted);
        request.RecordLength.ShouldBe(32);
        request.Encoding.ShouldBe(FortranFileEncoding.Default);
        request.StandardUnit.ShouldBe(FortranStandardUnit.None);
    }

    [Fact]
    public void Open_WhenTheFileIsScratchOrHasNoName_ShouldSaySoInTheRequest()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]));

        // Act
        io.Open(Caller, 11, status: "SCRATCH"u8).ShouldBe(0);
        var scratch = provider.Opened.ShouldNotBeNull();
        io.Open(Caller, 12).ShouldBe(0);
        var unnamed = provider.Opened.ShouldNotBeNull();

        // Assert
        scratch.Status.ShouldBe(FortranFileStatus.Scratch);
        scratch.Name.ShouldBeEmpty();
        scratch.AccessMethod.ShouldBe(FortranFileAccessMethod.Sequential);
        scratch.Form.ShouldBe(FortranFileForm.Formatted);
        scratch.RecordLength.ShouldBe(0);
        unnamed.Status.ShouldBe(FortranFileStatus.Unknown);
        unnamed.Name.ShouldBe("fort.12");
    }

    [Fact]
    public void Open_WhenTheContextRegisteredTheName_ShouldAskNoProvider()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]));
        io.Register("kernel", new byte[8]);
        int exist;

        // Act
        io.Open(Caller, 11, file: "kernel"u8, status: "OLD"u8).ShouldBe(0);
        io.InquireFile(Caller, "kernel"u8, exist: &exist).ShouldBe(0);

        // Assert
        exist.ShouldBe(1);
        provider.Asked.ShouldBe(0);
    }

    [Fact]
    public void Open_WhenTwoContextsAreGivenOneFortranIO_ShouldLetTheSecondFindWhatTheFirstWrote()
    {
        // Arrange
        var io = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider()]);
        using var first = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);
        using var second = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);
        var written = 42;
        int read;

        // Act
        first.IO.Open(Caller, 11, file: "shared"u8, status: "NEW"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        first.IO.WriteUnformatted(Caller, 11, 1);
        first.IO.Put(&written, 4, 4);
        first.IO.EndWrite().ShouldBe(0);
        first.IO.Close(Caller, 11).ShouldBe(0);
        second.IO.Open(Caller, 11, file: "shared"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        second.IO.ReadUnformatted(Caller, 11, 1);
        second.IO.Get(&read, 4, 4);
        second.IO.EndRead().ShouldBe(0);

        // Assert
        read.ShouldBe(42);
    }

    [Fact]
    public void Close_WhenItDeletesWhereTheRulesNowSayAnotherProvider_ShouldGoToTheProviderThatOpenedTheFile()
    {
        // Arrange: what the opener opens goes to one provider, and what
        // any other program unit asks for to the other.
        var opener = new RecordingFileProvider { Name = "opener" };
        var other = new RecordingFileProvider { Name = "other" };
        var options = new FortranIOOptions
        {
            DefaultProvider = "other",
            Rules = [new FortranFileRule { ProgramUnit = "opener", Provider = "opener" }],
        };
        using var io = new FortranIOContext(TestFortran.CreateIO(options, providers: [opener, other]));
        io.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "a"u8, status: "NEW"u8).ShouldBe(0);

        // Act
        io.Close(TestLibrary.ProgramUnits.WRITER.Value, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        var request = opener.Deleted.ShouldNotBeNull();
        request.Name.ShouldBe("a");
        request.Unit.ShouldBe(11);
        request.ProgramUnit.ShouldBeSameAs(TestLibrary.ProgramUnits.WRITER.Value);
        opener.Count.ShouldBe(0);
        other.Asked.ShouldBe(0);
    }

    [Fact]
    public void InquireFile_WhenTheNameNowGoesToAnotherProvider_ShouldNotTakeItForTheFileThatIsConnected()
    {
        // Arrange: a condition a test turns off sends the name elsewhere.
        var takes = true;
        var first = new RecordingFileProvider { Name = "first" };
        var second = new RecordingFileProvider { Name = "second" };
        var options = new FortranIOOptions
        {
            DefaultProvider = "second",
            Rules = [new FortranFileRule { Condition = "taken", Provider = "first" }],
        };
        var conditions = new Dictionary<string, FortranFileRequestPredicate> { ["taken"] = (in FortranFileRequest _) => takes };
        using var io = new FortranIOContext(TestFortran.CreateIO(options, providers: [first, second], ruleConditions: conditions));
        io.Open(Caller, 11, file: "a"u8, status: "NEW"u8).ShouldBe(0);
        int connectedBefore;
        int connectedAfter;
        int existsAfter;

        // Act
        io.InquireFile(Caller, "a"u8, opened: &connectedBefore).ShouldBe(0);
        takes = false;
        io.InquireFile(Caller, "a"u8, exist: &existsAfter, opened: &connectedAfter).ShouldBe(0);

        // Assert
        connectedBefore.ShouldBe(1);
        connectedAfter.ShouldBe(0);
        existsAfter.ShouldBe(0);
    }

    [Fact]
    public void InquireFile_WhenNoProviderIsGiven_ShouldSayTheFileIsNotThere()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(providers: []));
        int exist = 1;

        // Act
        var status = io.InquireFile(Caller, "a"u8, exist: &exist);

        // Assert
        status.ShouldBe(0);
        exist.ShouldBe(0);
    }

    [Fact]
    public void Flush_WhenUnitsAreConnected_ShouldReachTheFileOfEach()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]));
        io.Open(Caller, 11, file: "a"u8).ShouldBe(0);
        io.Open(Caller, 500, file: "b"u8).ShouldBe(0);

        // Act
        io.Flush();

        // Assert
        provider.Flushes.ShouldBe(2);
    }

    [Fact]
    public void CurrentUnit_AfterAStatement_ShouldBeItsUnitAndTheRecordItNamed()
    {
        // Arrange
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [new MemoryFileProvider()]));
        var unitBefore = io.CurrentUnit;
        var recordBefore = io.CurrentRecord;
        var value = 7;

        // Act
        io.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        var afterOpen = (io.CurrentUnit, io.CurrentRecord);
        io.WriteUnformatted(Caller, 11, 3);
        io.Put(&value, 4, 4);
        io.EndWrite().ShouldBe(0);
        var afterWrite = (io.CurrentUnit, io.CurrentRecord);
        io.InquireFile(Caller, "records"u8).ShouldBe(0);
        var afterInquire = (io.CurrentUnit, io.CurrentRecord);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert
        unitBefore.ShouldBe(-1);
        recordBefore.ShouldBe(0);
        afterOpen.ShouldBe((11, 0));
        afterWrite.ShouldBe((11, 3));
        afterInquire.ShouldBe((-1, 0));
        io.CurrentUnit.ShouldBe(11);
        io.CurrentRecord.ShouldBe(0);
    }

    [Fact]
    public void Register_WhenGivenACondition_ShouldBeTheFileOnlyToTheRequestsItTakes()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]));
        io.Register(
            "kernel",
            new byte[8],
            (in FortranFileRequest request) => request.ProgramUnit == TestLibrary.ProgramUnits.OPENER.Value);
        int toOpener;
        int toWriter;

        // Act
        io.InquireFile(TestLibrary.ProgramUnits.OPENER.Value, "kernel"u8, exist: &toOpener).ShouldBe(0);
        io.InquireFile(TestLibrary.ProgramUnits.WRITER.Value, "kernel"u8, exist: &toWriter).ShouldBe(0);
        var asNewByOpener = io.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "kernel"u8, status: "NEW"u8);
        var asNewByWriter = io.Open(TestLibrary.ProgramUnits.WRITER.Value, 12, file: "kernel"u8, status: "NEW"u8);

        // Assert: to the one it is the bytes, which are there already; to
        // the other the name is free, and goes to the provider.
        toOpener.ShouldBe(1);
        toWriter.ShouldBe(0);
        asNewByOpener.ShouldBe(17);
        asNewByWriter.ShouldBe(0);
        provider.Opened?.Name.ShouldBe("kernel");
    }

    [Fact]
    public void Constructor_WhenTheOptionsAreAsTheyAreMade_ShouldHaveTheProvidersGivenAndNoDefaultOne()
    {
        // Arrange
        var disk = new DiskFileProvider();

        // Act
        using var sut = new FortranIO(new FortranIOOptions(), FortranHeap.Native, [disk]);

        // Assert
        sut.Providers.ShouldHaveSingleItem().ShouldBeSameAs(disk);
        sut.DefaultProvider.ShouldBeNull();
        sut.Heap.ShouldBeSameAs(FortranHeap.Native);
        sut.Rules.ShouldBeEmpty();
        sut.ByteOrder.ShouldBe(FortranByteOrder.Default);
    }

    [Fact]
    public void Constructor_WhenTheOptionsTheHeapOrTheProvidersAreNotGiven_ShouldThrow()
    {
        // Arrange
        var options = new FortranIOOptions();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new FortranIO(null!, FortranHeap.Native, [])).ParamName.ShouldBe("options");
        Should.Throw<ArgumentNullException>(() => new FortranIO(options, null!, [])).ParamName.ShouldBe("heap");
        Should.Throw<ArgumentNullException>(() => new FortranIO(options, FortranHeap.Native, null!)).ParamName.ShouldBe("providers");
    }

    [Fact]
    public void Constructor_WhenGivenProviders_ShouldTakeTheDefaultFromTheOptionsAloneWhateverWasGivenFirst()
    {
        // Arrange
        var console = new ConsoleFileProvider();
        var memory = new MemoryFileProvider();
        var disk = new DiskFileProvider();

        // Act
        using var sut = TestFortran.CreateIO(providers: [console, memory, disk]);
        using var named = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, providers: [memory, console, disk]);

        // Assert
        sut.Providers.ShouldBe([console, memory, disk]);
        sut.DefaultProvider.ShouldBeNull();
        named.DefaultProvider.ShouldBeSameAs(disk);
    }

    [Fact]
    public void Constructor_WhenTheOptionsAreChangedAfterwards_ShouldKeepWhatTheySaidWhenItWasMade()
    {
        // Arrange
        var rule = new FortranFileRule { Path = "a" };
        var options = new FortranIOOptions { ByteOrder = FortranByteOrder.BigEndian, Rules = [rule] };
        var sut = TestFortran.CreateIO(options);

        // Act
        options.ByteOrder = FortranByteOrder.LittleEndian;
        options.Rules = [];

        // Assert
        sut.ByteOrder.ShouldBe(FortranByteOrder.BigEndian);
        sut.Rules.ShouldHaveSingleItem().ShouldBeSameAs(rule);
    }

    [Fact]
    public void Constructor_WhenANameIsGivenTwiceOrIsNotThere_ShouldRefuseAtOnce()
    {
        // Arrange
        RecordingFileProvider[] twice = [new() { Name = "same" }, new() { Name = "same" }];
        var conditions = new Dictionary<string, FortranFileRequestPredicate> { ["known"] = (in FortranFileRequest _) => true };

        // Act & Assert
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(providers: twice)).ParamName.ShouldBe("providers");
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [new RecordingFileProvider { Name = string.Empty }]));
        Should.Throw<ArgumentNullException>(() => TestFortran.CreateIO(providers: [null!]));
        Refuse(new FortranIOOptions { DefaultProvider = "missing" }).Message.ShouldContain("missing");
        Refuse(new FortranIOOptions { ConsoleProvider = "missing" }).Message.ShouldContain("missing");
        Refuse(new FortranIOOptions { Rules = [new FortranFileRule { Provider = "missing" }] }).Message.ShouldStartWith("Rule 1:");
        Refuse(new FortranIOOptions { Rules = [new FortranFileRule(), new FortranFileRule { Condition = "missing" }] }, conditions).Message.ShouldStartWith("Rule 2:");
        Refuse(new FortranIOOptions { Rules = [new FortranFileRule { Condition = "known" }] }).Message.ShouldContain("known");
        Refuse(new FortranIOOptions { Rules = [new FortranFileRule { Path = string.Empty }] });
        Refuse(new FortranIOOptions { Rules = [new FortranFileRule { BufferSize = -1 }] });
        Refuse(new FortranIOOptions { Rules = [null!] });
        TestFortran.CreateIO(new FortranIOOptions { Rules = [new FortranFileRule { Condition = "known" }] }, ruleConditions: conditions).Rules.Count.ShouldBe(1);
    }

    private static ArgumentException Refuse(FortranIOOptions options, IReadOnlyDictionary<string, FortranFileRequestPredicate>? conditions = null)
    {
        var refusal = Should.Throw<ArgumentException>(() => TestFortran.CreateIO(options, ruleConditions: conditions));
        refusal.ParamName.ShouldBe("options");
        return refusal;
    }
}
