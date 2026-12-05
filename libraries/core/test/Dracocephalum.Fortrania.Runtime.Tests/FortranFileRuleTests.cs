using System.Text;
using Microsoft.Extensions.Configuration;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The rules of a <see cref="FortranIO"/>, by which some files are given
/// by another provider or treated otherwise than the rest, and how long
/// what is held in memory is kept.
/// </summary>
public unsafe class FortranFileRuleTests
{
    [Fact]
    public void Rules_WhenAFolderHasARule_ShouldTreatItsFilesBySomeSpellingAndTheRestAsTheOptionsSay()
    {
        // Arrange: files under a folder are written with nothing reaching
        // the disk, and the rest are written on the disk.
        var folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "data", "deep"));
        var guarded = Path.Combine(folder, "data", "deep", "table.bin");
        var plain = Path.Combine(folder, "results.bin");
        File.WriteAllBytes(guarded, Records(2));
        File.WriteAllBytes(plain, Records(2));
        var options = new FortranIOOptions
        {
            Rules =
            [
                new FortranFileRule
                {
                    Path = Path.Combine(folder, "data", "**"),
                    MemoryMode = FortranFileMemoryMode.Mapped,
                    Access = FortranFileAccess.CopyOnWrite,
                },
            ],
        };
        using var io = new FortranIOContext(TestFortran.CreateIO(options));
        try
        {
            long value = -1, seen = 0;

            // Act: the guarded file by a spelling with a step back in it.
            var spelled = Path.Combine(folder, "data", "deep", "..", "deep", "TABLE.BIN");
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? spelled : guarded), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(plain), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 11, 1, &value).ShouldBe(0);
            Write(io, 12, 1, &value).ShouldBe(0);
            Read(io, 11, 1, &seen).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);

            // Assert
            seen.ShouldBe(-1);
            File.ReadAllBytes(guarded).ShouldBe(Records(2));
            File.ReadAllBytes(plain)[..8].ShouldBe(BitConverter.GetBytes(-1L));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Rules_WhenSeveralTakeAFile_ShouldTreatItAsTheFirstSays()
    {
        // Arrange: unit 12 of this program unit is read and written, and
        // every other only read.
        var path = NewFile(Records(2));
        var options = new FortranIOOptions
        {
            Rules =
            [
                new FortranFileRule { ProgramUnit = "caller", Unit = 12, Access = FortranFileAccess.ReadWrite },
                new FortranFileRule { Access = FortranFileAccess.Read },
            ],
        };
        using var io = new FortranIOContext(TestFortran.CreateIO(options));
        try
        {
            long value = 5;

            // Act
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var refused = Write(io, 11, 1, &value);
            io.Close(Caller, 11).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            var written = Write(io, 12, 1, &value);
            io.Close(Caller, 12).ShouldBe(0);

            // Assert
            (refused, written).ShouldBe((13, 0));
            File.ReadAllBytes(path)[..8].ShouldBe(BitConverter.GetBytes(5L));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Resolve_WhenARuleLeavesASettingOut_ShouldTakeItFromTheOptions()
    {
        // Arrange
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(MemoryFileProvider),
            MemoryMode = FortranFileMemoryMode.Snapshot,
            MemoryRetention = FortranFileMemoryRetention.UntilCleared,
            BufferSize = 64,
            ByteOrder = FortranByteOrder.BigEndian,
            Rules = [new FortranFileRule { Path = "*.log", Access = FortranFileAccess.Read, BufferSize = 0 }],
        };
        var sut = TestFortran.CreateIO(options, providers: [new MemoryFileProvider(FortranHeap.Native)]);
        var log = Request("run.log");
        var other = Request("run.dat");

        // Act
        sut.Resolve(in log, out var ofLog);
        sut.Resolve(in other, out var ofOther);

        // Assert: the options' byte order is the last to be asked, so it
        // is no file's.
        ofLog.ShouldBe(new FortranFileTreatment(FortranFileMemoryMode.Snapshot, FortranFileAccess.Read, FortranFileMemoryRetention.UntilCleared, 0, FortranByteOrder.Default, RuleIndex: 0));
        ofOther.ShouldBe(new FortranFileTreatment(FortranFileMemoryMode.Snapshot, FortranFileAccess.ReadWrite, FortranFileMemoryRetention.UntilCleared, 64, FortranByteOrder.Default));
    }

    [Theory]
    [InlineData(nameof(FortranFileRule.Status))]
    [InlineData(nameof(FortranFileRule.Unit))]
    [InlineData(nameof(FortranFileRule.AccessMethod))]
    [InlineData(nameof(FortranFileRule.Form))]
    [InlineData(nameof(FortranFileRule.ProgramUnit))]
    [InlineData(nameof(FortranFileRule.Condition))]
    public void Resolve_WhenARuleAsksWhatARequestSays_ShouldTakeOnlyTheRequestsThatSayIt(string asked)
    {
        // Arrange: each rule asks one thing of what an OPEN of unit 12 by
        // the caller, new, direct and unformatted, says.
        var rule = asked switch
        {
            nameof(FortranFileRule.Status) => new FortranFileRule { Status = FortranFileStatus.New },
            nameof(FortranFileRule.Unit) => new FortranFileRule { Unit = 12 },
            nameof(FortranFileRule.AccessMethod) => new FortranFileRule { AccessMethod = FortranFileAccessMethod.Direct },
            nameof(FortranFileRule.Form) => new FortranFileRule { Form = FortranFileForm.Unformatted },
            nameof(FortranFileRule.ProgramUnit) => new FortranFileRule { ProgramUnit = "Caller" },
            _ => new FortranFileRule { Condition = "unit 12" },
        };
        var conditions = new Dictionary<string, FortranFileRequestPredicate> { ["unit 12"] = (in FortranFileRequest request) => request.Unit == 12 };
        var taken = new RecordingFileProvider { Name = "taken" };
        var rest = new RecordingFileProvider { Name = "rest" };
        var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = "rest", Rules = [rule with { Provider = "taken" }] }, providers: [taken, rest], ruleConditions: conditions);
        var says = Request("a") with
        {
            Unit = 12,
            Status = FortranFileStatus.New,
            AccessMethod = FortranFileAccessMethod.Direct,
            Form = FortranFileForm.Unformatted,
        };
        var saysOtherwise = Request("a") with
        {
            ProgramUnit = TestLibrary.ProgramUnits.OPENER.Value,
            Unit = 13,
            Status = FortranFileStatus.Old,
            AccessMethod = FortranFileAccessMethod.Sequential,
            Form = FortranFileForm.Formatted,
        };

        // Act & Assert
        sut.Resolve(in says, out _).ShouldBeSameAs(taken);
        sut.Resolve(in saysOtherwise, out _).ShouldBeSameAs(rest);
    }

    [Theory]
    [InlineData(nameof(FortranFileRule.Status), false)]
    [InlineData(nameof(FortranFileRule.AccessMethod), false)]
    [InlineData(nameof(FortranFileRule.Form), false)]
    [InlineData(nameof(FortranFileRule.Unit), false)]
    [InlineData(nameof(FortranFileRule.Path), true)]
    public void Resolve_WhenAnInquireByFileSaysNothingButTheName_ShouldBeTakenOnlyByRulesThatAskNothingElse(string asked, bool isTaken)
    {
        // Arrange: an INQUIRE says the default of everything, unit unknown
        // included; a rule asking for that default is still not its.
        var rule = asked switch
        {
            nameof(FortranFileRule.Status) => new FortranFileRule { Status = default(FortranFileStatus) },
            nameof(FortranFileRule.AccessMethod) => new FortranFileRule { AccessMethod = default(FortranFileAccessMethod) },
            nameof(FortranFileRule.Form) => new FortranFileRule { Form = default(FortranFileForm) },
            nameof(FortranFileRule.Unit) => new FortranFileRule { Unit = 0 },
            _ => new FortranFileRule { Path = "a" },
        };
        var taken = new RecordingFileProvider { Name = "taken" };
        var rest = new RecordingFileProvider { Name = "rest" };
        var sut = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = "rest", Rules = [rule with { Provider = "taken" }] }, providers: [taken, rest]);
        var inquiry = Request("a") with { Unit = null };

        // Act
        var provider = sut.Resolve(in inquiry, out _);

        // Assert
        (provider == taken).ShouldBe(isTaken);
    }

    [Fact]
    public void Options_WhenBoundFromASettingsFile_ShouldGiveAFortranIOAsTheFileSays()
    {
        // Arrange: the settings as a host keeps them, read as a host reads
        // them.
        var json = """
            {
              "FortranIO": {
                "DefaultProvider": "DiskFileProvider",
                "MemoryMode": "Snapshot",
                "BufferSize": 4096,
                "ByteOrder": "BigEndian",
                "Rules": [
                  { "Path": "data/**", "MemoryMode": "Mapped", "Access": "CopyOnWrite", "MemoryRetention": "UntilCleared" },
                  { "Status": "Scratch", "Provider": "MemoryFileProvider" },
                  { "Condition": "LoaderOnly", "AccessMethod": "Direct", "Form": "Unformatted", "Access": "Read" },
                  { "ProgramUnit": "OPENER", "Unit": 12, "ByteOrder": "LittleEndian", "BufferSize": 0 }
                ]
              }
            }
            """;
        var settings = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();
        var conditions = new Dictionary<string, FortranFileRequestPredicate> { ["LoaderOnly"] = (in FortranFileRequest _) => true };

        // Act
        var options = settings.GetSection("FortranIO").Get<FortranIOOptions>().ShouldNotBeNull();
        var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider(), new MemoryFileProvider(FortranHeap.Native)], ruleConditions: conditions);

        // Assert
        (options.MemoryMode, options.BufferSize, options.ByteOrder).ShouldBe((FortranFileMemoryMode.Snapshot, 4096, FortranByteOrder.BigEndian));
        sut.DefaultProvider.ShouldBeOfType<DiskFileProvider>();
        sut.Rules.Count.ShouldBe(4);
        sut.Rules[0].ShouldBe(new FortranFileRule { Path = "data/**", MemoryMode = FortranFileMemoryMode.Mapped, Access = FortranFileAccess.CopyOnWrite, MemoryRetention = FortranFileMemoryRetention.UntilCleared });
        sut.Rules[1].ShouldBe(new FortranFileRule { Status = FortranFileStatus.Scratch, Provider = nameof(MemoryFileProvider) });
        sut.Rules[2].ShouldBe(new FortranFileRule { Condition = "LoaderOnly", AccessMethod = FortranFileAccessMethod.Direct, Form = FortranFileForm.Unformatted, Access = FortranFileAccess.Read });
        sut.Rules[3].ShouldBe(new FortranFileRule { ProgramUnit = "OPENER", Unit = 12, ByteOrder = FortranByteOrder.LittleEndian, BufferSize = 0 });
    }

    [Theory]
    [InlineData(FortranFileMemoryMode.None)]
    [InlineData(FortranFileMemoryMode.Snapshot)]
    [InlineData(FortranFileMemoryMode.Mapped)]
    public void MemoryRetention_WhenNothingIsSaid_ShouldLetGoOfWhatAProgramWroteWhenTheFileIsClosed(FortranFileMemoryMode mode)
    {
        // Arrange
        var path = NewFile(Records(2));
        var made = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var heap = new PoisoningHeap();
        var options = new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider), MemoryMode = mode, Access = FortranFileAccess.CopyOnWrite };
        using var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider()], heap: heap);
        using var io = new FortranIOContext(sut);
        try
        {
            long value = -1, during = 0, after = 0;
            int exists, existsMade;

            // Act: written and read while open, then closed and opened
            // again; a file made, closed, and asked about; and one deleted.
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Write(io, 11, 1, &value).ShouldBe(0);
            Read(io, 11, 1, &during).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            var held = heap.Live;
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 11, 1, &after).ShouldBe(0);
            io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(path), exist: &exists).ShouldBe(0);
            io.Open(Caller, 12, file: Encoding.UTF8.GetBytes(made), status: "NEW"u8).ShouldBe(0);
            io.Close(Caller, 12).ShouldBe(0);
            io.InquireFile(Caller, Encoding.UTF8.GetBytes(made), exist: &existsMade).ShouldBe(0);

            // Assert: what the program did is gone with the file's unit,
            // and the next to ask finds the disk as it is.
            (during, after, exists, existsMade).ShouldBe((-1L, 1000L, 1, 0));
            (held, heap.Live, KeptFiles.GetNames(sut).Count).ShouldBe((0, 0, 0));
            File.ReadAllBytes(path).ShouldBe(Records(2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MemoryRetention_WhenASnapshotThatIsOnlyReadIsKept_ShouldTakeItOnceUntilTheFileChangesOrTheProviderIsCleared()
    {
        // Arrange
        var path = NewFile(Records(2));
        var heap = new CountingHeap();
        var options = new FortranIOOptions
        {
            DefaultProvider = nameof(DiskFileProvider),
            MemoryMode = FortranFileMemoryMode.Snapshot,
            Access = FortranFileAccess.Read,
            MemoryRetention = FortranFileMemoryRetention.UntilCleared,
        };
        using var sut = TestFortran.CreateIO(options, providers: [new DiskFileProvider()], heap: heap);
        using var io = new FortranIOContext(sut);
        try
        {
            long first = 0, changed = 0;

            // Act
            for (var round = 0; round < 3; round++)
            {
                io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
                Read(io, 11, 1, &first).ShouldBe(0);
                io.Close(Caller, 11).ShouldBe(0);
            }

            var afterThree = (heap.Allocated, heap.Freed);
            File.WriteAllBytes(path, Records(3, scale: 7));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
            io.Open(Caller, 11, file: Encoding.UTF8.GetBytes(path), access: "DIRECT"u8, recl: 8).ShouldBe(0);
            Read(io, 11, 1, &changed).ShouldBe(0);
            io.Close(Caller, 11).ShouldBe(0);
            var afterChange = (heap.Allocated, heap.Freed);
            sut.FileEntries.Clear();

            // Assert
            (first, changed).ShouldBe((1000L, 7L));
            afterThree.ShouldBe((1, 0));
            afterChange.ShouldBe((2, 1));
            (heap.Allocated, heap.Freed).ShouldBe((2, 2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static FortranFileRequest Request(string name) => FileRequests.Request(name) with { Unit = 11 };

    private static string NewFile(byte[] contents)
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, contents);
        return path;
    }

    // Records of 8 bytes, each its own number times the scale.
    private static byte[] Records(int count, long scale = 1000)
    {
        var bytes = new byte[count * 8];
        for (var record = 1; record <= count; record++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan((record - 1) * 8), record * scale).ShouldBeTrue();
        }

        return bytes;
    }

    private static int Read(FortranIOContext io, int unit, int record, long* value)
    {
        io.ReadUnformatted(Caller, unit, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static int Write(FortranIOContext io, int unit, int record, long* value)
    {
        io.WriteUnformatted(Caller, unit, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }
}
