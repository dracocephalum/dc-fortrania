using System.Text;
using Microsoft.Extensions.Configuration;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Contexts given one <see cref="FortranIO"/> treated as groups by their
/// tags, and a file two rules take held by each of them on its own.
/// </summary>
public unsafe class FortranFileTagTests
{
    [Fact]
    public void Rules_WhenOneNamesTags_ShouldTakeOnlyTheContextsOfThemAndOneThatNamesNoneEvery()
    {
        // Arrange: files are only read by the sandbox's contexts, and logs
        // by every context.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "table.dat", Records(1));
        memory.Mount("run.log", Records(1));
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            Rules =
            [
                new FortranFileRule { Tags = ["sandbox"], Access = FortranFileAccess.Read },
                new FortranFileRule { Path = "*.log", Access = FortranFileAccess.Read },
            ],
        };
        using var shared = TestFortran.CreateIO(options, providers: [memory]);
        using var sandbox = new FortranContext(new FortranContextOptions { Tag = "sandbox" }, FortranHeap.Native, shared);
        using var other = new FortranContext(new FortranContextOptions { Tag = "other" }, FortranHeap.Native, shared);
        using var untagged = new FortranContext(new FortranContextOptions(), FortranHeap.Native, shared);

        // Act
        var written = (Write(sandbox.IO, "table.dat"), Write(other.IO, "table.dat"), Write(untagged.IO, "table.dat"));
        var logs = (Write(other.IO, "run.log"), Write(untagged.IO, "run.log"));

        // Assert
        written.ShouldBe((13, 0, 0));
        logs.ShouldBe((13, 13));
        (sandbox.IO.Tag, untagged.IO.Tag).ShouldBe(("sandbox", null));
    }

    [Fact]
    public void CopyOnWrite_WhenTwoRulesTakeAFile_ShouldGiveEachACopyAndEachOneCopyForAllItsContexts()
    {
        // Arrange: two groups kept from changes, each by a rule of its own,
        // and one context of neither.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        memory.Mount("table.dat", Records(1));
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            Rules =
            [
                new FortranFileRule { Tags = ["first"], Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared },
                new FortranFileRule { Tags = ["second"], Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared },
            ],
        };
        using var shared = TestFortran.CreateIO(options, providers: [memory]);
        using var first = new FortranContext(new FortranContextOptions { Tag = "first" }, FortranHeap.Native, shared);
        using var firstAgain = new FortranContext(new FortranContextOptions { Tag = "first" }, FortranHeap.Native, shared);
        using var second = new FortranContext(new FortranContextOptions { Tag = "second" }, FortranHeap.Native, shared);
        using var untagged = new FortranContext(new FortranContextOptions(), FortranHeap.Native, shared);

        // Act: the first group writes, and the others read; then the
        // second writes its own.
        Write(first.IO, "table.dat", -1).ShouldBe(0);
        var read = (Read(firstAgain.IO, "table.dat"), Read(second.IO, "table.dat"), Read(untagged.IO, "table.dat"));
        Write(second.IO, "table.dat", -2).ShouldBe(0);
        var after = (Read(first.IO, "table.dat"), Read(second.IO, "table.dat"));
        var entries = shared.FileEntries.ToList();

        // Assert
        read.ShouldBe((-1L, 1000L, 1000L));
        after.ShouldBe((-1L, -2L));
        entries.Count.ShouldBe(2);
        entries.Select(entry => entry.Rule).ShouldBe([options.Rules[0], options.Rules[1]], ignoreOrder: true);
        entries.ShouldAllBe(entry => entry.Name == "table.dat" && entry.Change == FortranFileChange.Written);
        memory.TryGetContents("table.dat", out var contents).ShouldBeTrue();
        contents.ShouldBe(Records(1));
    }

    [Fact]
    public void InquireFile_WhenAFileIsMadeUnderOneRule_ShouldBeThereOnlyToTheContextsOfIt()
    {
        // Arrange
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            Rules = [new FortranFileRule { Tags = ["sandbox"], Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared }],
        };
        using var shared = TestFortran.CreateIO(options, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        using var maker = new FortranContext(new FortranContextOptions { Tag = "sandbox" }, FortranHeap.Native, shared);
        using var another = new FortranContext(new FortranContextOptions { Tag = "sandbox" }, FortranHeap.Native, shared);
        using var outside = new FortranContext(new FortranContextOptions(), FortranHeap.Native, shared);
        maker.IO.Open(Caller, 11, file: "made.dat"u8, status: "NEW"u8).ShouldBe(0);
        maker.IO.Close(Caller, 11).ShouldBe(0);
        int inGroup = 0, outOfIt = 1;

        // Act
        another.IO.InquireFile(Caller, "made.dat"u8, exist: &inGroup).ShouldBe(0);
        outside.IO.InquireFile(Caller, "made.dat"u8, exist: &outOfIt).ShouldBe(0);

        // Assert
        (inGroup, outOfIt).ShouldBe((1, 0));
    }

    [Fact]
    public void Open_WhenAContextHasATag_ShouldSayItToTheProviderAndToAHandler()
    {
        // Arrange
        var provider = new RecordingFileProvider();
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(RecordingFileProvider) }, providers: [provider]);
        using var context = new FortranContext(new FortranContextOptions { Tag = "batch" }, FortranHeap.Native, shared);
        string? toldOnClosing = null;
        context.IO.FileClosing += (in FortranFileClosing closing) => toldOnClosing = closing.IO.Tag;

        // Act
        context.IO.Open(Caller, 11, file: "a"u8).ShouldBe(0);
        context.IO.Close(Caller, 11).ShouldBe(0);

        // Assert
        provider.Opened.ShouldNotBeNull().Tag.ShouldBe("batch");
        toldOnClosing.ShouldBe("batch");
    }

    [Fact]
    public void Rules_WhenTheirTagsAreBoundOrAreNone_ShouldBeTakenOrRefused()
    {
        // Arrange
        var json = """{ "FortranIO": { "Rules": [ { "Tags": [ "first", "second" ], "Access": "Read" } ] } }""";
        var settings = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        // Act
        var options = settings.GetSection("FortranIO").Get<FortranIOOptions>().ShouldNotBeNull();

        // Assert
        options.Rules.ShouldHaveSingleItem().Tags.ShouldBe(["first", "second"]);
        TestFortran.CreateIO(options).Rules.Count.ShouldBe(1);
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(new FortranIOOptions { Rules = [new FortranFileRule { Tags = [] }] }));
        Should.Throw<ArgumentException>(() => TestFortran.CreateIO(new FortranIOOptions { Rules = [new FortranFileRule { Tags = ["first", string.Empty] }] }));
    }

    // Writes a record at the first place of a file and closes it.
    private static int Write(FortranIOContext io, string name, long value = -1)
    {
        var status = io.Open(Caller, 11, file: Encoding.ASCII.GetBytes(name), access: "DIRECT"u8, recl: 8);
        if (status != 0)
        {
            return status;
        }

        io.WriteUnformatted(Caller, 11, 1);
        io.Put(&value, 8, 1);
        status = io.EndWrite();
        io.Close(Caller, 11).ShouldBe(0);
        return status;
    }

    // Reads the first record of a file and closes it.
    private static long Read(FortranIOContext io, string name)
    {
        long value = 0;
        io.Open(Caller, 11, file: Encoding.ASCII.GetBytes(name), access: "DIRECT"u8, recl: 8).ShouldBe(0);
        io.ReadUnformatted(Caller, 11, 1);
        io.Get(&value, 8, 1);
        io.EndRead().ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        return value;
    }

    // Records of 8 bytes, each its own number times a thousand.
    private static byte[] Records(int count)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * 1000L).ShouldBeTrue();
        }

        return bytes;
    }
}
