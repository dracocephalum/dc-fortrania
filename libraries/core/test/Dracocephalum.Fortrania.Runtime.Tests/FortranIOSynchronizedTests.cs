using System.Runtime.InteropServices;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A <see cref="FortranIO"/> that is synchronized: a read of a file sees
/// each write to it whole, of whichever context, and two writes come one
/// after the other.
/// </summary>
public class FortranIOSynchronizedTests
{
    // Long enough that a write takes a while, and a read that overlaps it
    // finds some of the record old and some new where nothing orders them.
    private const int RecordLength = 1 << 16;
    private const int Times = 2_000;

    public static TheoryData<string> Holdings => ["memory", "held", "disk"];

    [Theory]
    [MemberData(nameof(Holdings))]
    public async Task Read_WhenAnotherContextWritesTheRecordMeanwhile_ShouldGiveItWholeEveryTime(string holding)
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var io = Make(holding, path, isSynchronized: true, out var name);
        var token = TestContext.Current.CancellationToken;
        try
        {
            // Act: one writes the record over and over, each time all of
            // one byte, while the other reads it.
            var writing = Task.Factory.StartNew(() => WriteOver(io, name, 0x11, 0x22), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var reading = Task.Factory.StartNew(() => CountTorn(io, name), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var written = await writing;
            var torn = await reading;

            // Assert
            (written, torn).ShouldBe((0, 0));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [MemberData(nameof(Holdings))]
    public async Task Write_WhenTwoContextsWriteOneRecordAtOnce_ShouldLeaveOneOrTheOtherWhole(string holding)
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        using var io = Make(holding, path, isSynchronized: true, out var name);
        var token = TestContext.Current.CancellationToken;
        try
        {
            // Act
            var first = Task.Factory.StartNew(() => WriteOver(io, name, 0x11, 0x11), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var second = Task.Factory.StartNew(() => WriteOver(io, name, 0x22, 0x22), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var reading = Task.Factory.StartNew(() => CountTorn(io, name), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var written = await first + await second;
            var torn = await reading;

            // Assert
            (written, torn).ShouldBe((0, 0));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Options_WhenNotSet_ShouldLeaveTheFilesAsTheyAre()
    {
        // Act
        using var plain = TestFortran.CreateIO();
        using var synchronized = TestFortran.CreateIO(new FortranIOOptions { IsSynchronized = true });

        // Assert
        (plain.IsSynchronized, synchronized.IsSynchronized).ShouldBe((false, true));
        new FortranIOOptions().IsSynchronized.ShouldBeFalse();
    }

    [Fact]
    public void IsSynchronized_WhenAFileSaysNothing_ShouldBeFalseAndAStreamsUnitSaysItIs()
    {
        // Arrange
        var streams = new StreamFileProvider();
        streams.Mount("a.dat", new MemoryStream());
        var memory = new MemoryFileProvider(FortranHeap.Native);

        // Act
        using var stream = streams.Open(Request("a.dat", FortranFileStatus.Old));
        using var made = memory.Open(Request("b.dat"));

        // Assert
        (stream.IsSynchronized, made.IsSynchronized, FortranFile.Null.IsSynchronized).ShouldBe((true, false, false));
    }

    private static FortranIO Make(string holding, string path, bool isSynchronized, out string name)
    {
        var record = new byte[RecordLength];
        name = holding == "disk" ? path : "record.bin";
        return holding switch
        {
            "memory" => WithFile(new MemoryFileProvider(FortranHeap.Native), record, new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), IsSynchronized = isSynchronized }),
            "held" => WithFile(new MemoryFileProvider(FortranHeap.Native), record, new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, IsSynchronized = isSynchronized }),
            _ => OnDisk(path, record, isSynchronized),
        };
    }

    private static FortranIO WithFile(MemoryFileProvider memory, byte[] record, FortranIOOptions options)
    {
        MakeFile(memory, "record.bin", record);
        return TestFortran.CreateIO(options, providers: [memory]);
    }

    private static FortranIO OnDisk(string path, byte[] record, bool isSynchronized)
    {
        File.WriteAllBytes(path, record);
        return TestFortran.CreateIO(new FortranIOOptions { IsSynchronized = isSynchronized });
    }

    // A context's own unit on the record.
    private static FortranIOContext OpenRecord(FortranIO shared, string name)
    {
        var io = new FortranIOContext(shared);
        io.Require(io.Open(Caller, 11, file: System.Text.Encoding.UTF8.GetBytes(name), access: "DIRECT"u8, recl: RecordLength));
        return io;
    }

    // Writes the record over, all of one byte and then all of the other,
    // and gives how many writes failed.
    private static unsafe int WriteOver(FortranIO shared, string name, byte first, byte second)
    {
        using var io = OpenRecord(shared, name);
        var record = (byte*)NativeMemory.Alloc(RecordLength);
        try
        {
            var failed = 0;
            for (var time = 0; time < Times; time++)
            {
                new Span<byte>(record, RecordLength).Fill((time & 1) == 0 ? first : second);
                io.WriteUnformatted(Caller, 11, 1);
                io.Put(record, RecordLength, 1);
                failed += io.EndWrite() == 0 ? 0 : 1;
            }

            return failed;
        }
        finally
        {
            NativeMemory.Free(record);
        }
    }

    // Reads the record over, and gives how many times it was not all of
    // one byte.
    private static unsafe int CountTorn(FortranIO shared, string name)
    {
        using var io = OpenRecord(shared, name);
        var record = (byte*)NativeMemory.Alloc(RecordLength);
        try
        {
            var torn = 0;
            for (var time = 0; time < Times; time++)
            {
                io.ReadUnformatted(Caller, 11, 1);
                io.Get(record, RecordLength, 1);
                if (io.EndRead() != 0)
                {
                    torn++;
                    continue;
                }

                var bytes = new ReadOnlySpan<byte>(record, RecordLength);
                if (bytes.IndexOfAnyExcept(bytes[0]) >= 0)
                {
                    torn++;
                }
            }

            return torn;
        }
        finally
        {
            NativeMemory.Free(record);
        }
    }
}
