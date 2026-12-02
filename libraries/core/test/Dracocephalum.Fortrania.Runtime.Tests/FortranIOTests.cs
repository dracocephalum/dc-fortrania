using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class FortranIOTests
{
    [Fact]
    public void Open_WhenSeveralProvidersAreHeld_ShouldGoToTheFirstThatCanProvide()
    {
        // Arrange
        var first = new RecordingFileProvider { Filter = request => request.Name.StartsWith("first:", StringComparison.Ordinal) };
        var second = new RecordingFileProvider();
        using var io = new FortranIOContext(new FortranIO(first, second));

        // Act
        io.Open(Caller, 11, file: "first:a"u8, status: "NEW"u8).ShouldBe(0);
        io.Open(Caller, 12, file: "b"u8, status: "NEW"u8).ShouldBe(0);

        // Assert
        first.Opened?.Name.ShouldBe("first:a");
        second.Opened?.Name.ShouldBe("b");
        first.Count.ShouldBe(1);
        second.Count.ShouldBe(1);
    }

    [Fact]
    public void Open_WhenNoProviderCanProvide_ShouldFailAsForAFileThatIsNotThere()
    {
        // Arrange
        var provider = new RecordingFileProvider { Filter = _ => false };
        using var io = new FortranIOContext(new FortranIO(provider));

        // Act
        var named = io.Open(Caller, 11, file: "a"u8);
        var namedError = io.LastError;
        var scratch = io.Open(Caller, 12, status: "SCRATCH"u8);

        // Assert
        named.ShouldBe(2);
        namedError.ShouldBe("No provider takes the file a.");
        scratch.ShouldBe(2);
        provider.Opened.ShouldBeNull();
    }

    [Fact]
    public void Open_WhenAProviderTakesIt_ShouldHandOverWhatTheStatementSaidAndWhoAsked()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var context = new FortranContext(new FortranContextOptions { IO = new FortranIO(provider), Name = "left", RecordLengthUnit = 4 });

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
        using var io = new FortranIOContext(new FortranIO(provider));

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
        using var io = new FortranIOContext(new FortranIO(provider));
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
        var io = new FortranIO(new MemoryFileProvider());
        using var first = new FortranContext(io);
        using var second = new FortranContext(io);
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
    public void Close_WhenItDeletesAfterTheProvidersChanged_ShouldGoToTheProviderThatOpenedTheFile()
    {
        // Arrange
        var opener = new RecordingFileProvider();
        var later = new RecordingFileProvider();
        var shared = new FortranIO(opener);
        using var io = new FortranIOContext(shared);
        io.Open(TestLibrary.ProgramUnits.OPENER.Value, 11, file: "a"u8, status: "NEW"u8).ShouldBe(0);
        shared.Providers.Insert(0, later);

        // Act
        io.Close(TestLibrary.ProgramUnits.WRITER.Value, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        var request = opener.Deleted.ShouldNotBeNull();
        request.Name.ShouldBe("a");
        request.Unit.ShouldBe(11);
        request.ProgramUnit.ShouldBeSameAs(TestLibrary.ProgramUnits.WRITER.Value);
        opener.Count.ShouldBe(0);
        later.Deleted.ShouldBeNull();
        later.Asked.ShouldBe(0);
    }

    [Fact]
    public void InquireFile_WhenTheNameNowGoesToAnotherProvider_ShouldNotTakeItForTheFileThatIsConnected()
    {
        // Arrange
        var takes = true;
        var first = new RecordingFileProvider { Filter = _ => takes };
        var second = new RecordingFileProvider();
        using var io = new FortranIOContext(new FortranIO(first, second));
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
    public void InquireFile_WhenNoProviderCanProvide_ShouldSayTheFileIsNotThere()
    {
        // Arrange
        using var io = new FortranIOContext(new FortranIO([]));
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
        using var io = new FortranIOContext(new FortranIO(provider));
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
        using var io = new FortranIOContext(new FortranIO(new MemoryFileProvider()));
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
    public void Providers_WhenChanged_ShouldKeepTheOrderTheyAreAskedIn()
    {
        // Arrange
        var disk = new DiskFileProvider();
        var first = new RecordingFileProvider();
        var last = new RecordingFileProvider();
        var sut = new FortranIO(disk).Providers;

        // Act
        sut.Insert(0, first);
        sut.Insert(100, last);
        var all = sut.ToArray();
        var removed = sut.Remove(disk);
        var removedAgain = sut.Remove(disk);

        // Assert
        all.ShouldBe([first, disk, last]);
        removed.ShouldBeTrue();
        removedAgain.ShouldBeFalse();
        sut.Count.ShouldBe(2);
        sut[0].ShouldBeSameAs(first);
        sut[1].ShouldBeSameAs(last);
    }

    [Fact]
    public void Providers_WhenOneIsAddedWithACondition_ShouldAskItOnlyAboutTheRequestsTheConditionTakes()
    {
        // Arrange
        var logs = new RecordingFileProvider();
        var rest = new RecordingFileProvider();
        var shared = new FortranIO(rest);
        shared.Providers.Insert(0, logs, (in FortranFileRequest request) => request.Name.EndsWith(".log", StringComparison.Ordinal));
        using var io = new FortranIOContext(shared);

        // Act
        io.Open(Caller, 11, file: "run.log"u8, status: "NEW"u8).ShouldBe(0);
        io.Open(Caller, 12, file: "data"u8, status: "NEW"u8).ShouldBe(0);
        var removed = shared.Providers.Remove(logs);

        // Assert
        logs.Opened?.Name.ShouldBe("run.log");
        logs.Asked.ShouldBe(1);
        rest.Opened?.Name.ShouldBe("data");
        removed.ShouldBeTrue();
        shared.Providers.ShouldHaveSingleItem().ShouldBeSameAs(rest);
    }

    [Fact]
    public void Providers_WhenOneIsReplaced_ShouldKeepItsPlaceAndSayWhetherItWasThere()
    {
        // Arrange
        var first = new RecordingFileProvider();
        var second = new RecordingFileProvider();
        var other = new RecordingFileProvider();
        var sut = new FortranIO(first, second).Providers;

        // Act
        var replaced = sut.Replace(second, other);
        var replacedAgain = sut.Replace(second, other);

        // Assert
        replaced.ShouldBeTrue();
        replacedAgain.ShouldBeFalse();
        sut.ToArray().ShouldBe([first, other]);
    }

    [Fact]
    public void Register_WhenGivenACondition_ShouldBeTheFileOnlyToTheRequestsItTakes()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var io = new FortranIOContext(new FortranIO(provider));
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
    public void Providers_WhenAddedToFromManyThreads_ShouldKeepEveryOne()
    {
        // Arrange
        var sut = new FortranIO().Providers;

        // Act
        Parallel.For(0, 200, _ => sut.Add(new MemoryFileProvider()));

        // Assert
        sut.Count.ShouldBe(201);
        sut[0].ShouldBeOfType<DiskFileProvider>();
    }

    [Fact]
    public void Constructor_WhenGivenNoProvider_ShouldBeForFilesOnDisk() =>
        new FortranIO().Providers.ShouldHaveSingleItem().ShouldBeOfType<DiskFileProvider>();
}
