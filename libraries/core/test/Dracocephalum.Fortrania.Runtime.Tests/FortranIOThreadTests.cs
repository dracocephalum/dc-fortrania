using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What several contexts may do at once to one file of a shared
/// <see cref="FortranIO"/>, each on a thread of its own, however the file
/// is given and held: the first three rules of <c>DESIGN.md</c>, <i>What
/// several threads may do at once is one boundary</i>.
/// </summary>
public class FortranIOThreadTests
{
    private const int RecordLength = 256;
    private const int RecordCount = 48;
    private const int Writers = 3;
    private const int Readers = 3;
    private const int Times = 600;

    public static TheoryData<string> Holdings =>
        ["memory", "held", "copy on write in memory", "mount", "stream", "disk", "mapped", "copy on write on disk"];

    public static TheoryData<string> ReadHoldings =>
        ["memory", "held", "copy on write in memory", "mount", "stream", "disk", "mapped", "copy on write on disk", "buffered disk"];

    [Theory]
    [MemberData(nameof(ReadHoldings))]
    public async Task Read_WhenManyContextsReadOneFileAtOnce_ShouldGiveEveryRecordAsItWasWritten(string holding)
    {
        // Arrange: every byte of a record is its number.
        using var file = SharedFile.Make(holding, record => (byte)(record + 1));

        // Act
        var readers = Enumerable.Range(0, Readers + Writers).Select(seed => Run(() => CountWrong(file, seed))).ToArray();
        var wrong = (await Task.WhenAll(readers)).Sum();

        // Assert
        wrong.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(Holdings))]
    public async Task Write_WhenEachContextWritesRecordsOfItsOwnWhileOthersReadThemAll_ShouldLoseNoWriteAndReadNoByteNotWritten(string holding)
    {
        // Arrange: a context that stays on the file throughout, so that
        // what a FortranIO holds of it is still held when it is looked at.
        using var file = SharedFile.Make(holding, _ => 0);
        using var watcher = file.OpenRecords();

        // Act: each writer has every third record, and writes them over
        // and over while the readers read any.
        var writers = Enumerable.Range(0, Writers).Select(writer => Run(() => WriteOwn(file, writer))).ToArray();
        var readers = Enumerable.Range(0, Readers).Select(seed => Run(() => CountForeign(file, seed))).ToArray();
        var failed = (await Task.WhenAll(writers)).Sum();
        var foreign = (await Task.WhenAll(readers)).Sum();

        // Assert: what readers found was the file's, and each record holds
        // its writer's last write.
        (failed, foreign, CountLost(watcher)).ShouldBe((0, 0, 0));
    }

    [Fact]
    public async Task FileEntries_WhenContextsOpenAndCloseAFileWhileTheHostListsThem_ShouldCountNoUnitThatIsNotThere()
    {
        // Arrange: a FortranIO that counts the units on each file, which
        // being synchronized makes it do.
        var memory = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(memory, "records", new byte[RecordLength]);
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), IsSynchronized = true }, providers: [memory]);
        using var stop = new CancellationTokenSource();

        // Act
        var openers = Enumerable.Range(0, Writers).Select(_ => Run(() => OpenAndClose(shared))).ToArray();
        var lister = Run(() => CountMiscounted(shared, Writers, stop.Token));
        var failed = (await Task.WhenAll(openers)).Sum();
        await stop.CancelAsync();
        var miscounted = await lister;

        // Assert
        (failed, miscounted, shared.FileEntries.Sum(entry => entry.UnitCount)).ShouldBe((0, 0, 0));
    }

    private static Task<int> Run(Func<int> work) =>
        Task.Factory.StartNew(work, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    // What the writer of a record writes the time it does: a byte of its
    // own, never zero, and never another writer's.
    private static byte GetValue(int writer, int time) => (byte)((0x10 * (writer + 1)) + (time & 7));

    private static bool IsWriters(byte value, int writer) => value == 0 || (value & 0xF8) == 0x10 * (writer + 1);

    private static int OpenAndClose(FortranIO shared)
    {
        using var io = new FortranIOContext(shared);
        var failed = 0;
        for (var time = 0; time < Times * 4; time++)
        {
            failed += io.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: RecordLength) == 0 ? 0 : 1;
            failed += io.Close(Caller, 11) == 0 ? 0 : 1;
        }

        return failed;
    }

    // Lists the files over and over, and gives how many times a file had
    // fewer units than none or more than there are contexts.
    private static int CountMiscounted(FortranIO shared, int most, CancellationToken stop)
    {
        var miscounted = 0;
        while (!stop.IsCancellationRequested)
        {
            foreach (var entry in shared.FileEntries)
            {
                miscounted += entry.UnitCount is < 0 || entry.UnitCount > most ? 1 : 0;
            }
        }

        return miscounted;
    }

    private static unsafe int CountWrong(SharedFile file, int seed)
    {
        using var io = file.OpenRecords();
        var record = stackalloc byte[RecordLength];
        var random = new Random(seed);
        var wrong = 0;
        for (var time = 0; time < Times; time++)
        {
            var number = random.Next(RecordCount);
            var status = Read(io, number, record);
            var bytes = new ReadOnlySpan<byte>(record, RecordLength);
            if (status != 0 || bytes.IndexOfAnyExcept((byte)(number + 1)) >= 0)
            {
                wrong++;
            }
        }

        return wrong;
    }

    private static unsafe int WriteOwn(SharedFile file, int writer)
    {
        using var io = file.OpenRecords();
        var record = stackalloc byte[RecordLength];
        var failed = 0;
        for (var time = 0; time < Times; time++)
        {
            new Span<byte>(record, RecordLength).Fill(GetValue(writer, time));
            for (var number = writer; number < RecordCount; number += Writers)
            {
                io.WriteUnformatted(Caller, 11, number + 1);
                io.Put(record, RecordLength, 1);
                failed += io.EndWrite() == 0 ? 0 : 1;
            }
        }

        return failed;
    }

    // Reads any record, and gives how many times one held a byte its
    // writer never wrote, or could not be read.
    private static unsafe int CountForeign(SharedFile file, int seed)
    {
        using var io = file.OpenRecords();
        var record = stackalloc byte[RecordLength];
        var random = new Random(seed);
        var foreign = 0;
        for (var time = 0; time < Times * RecordCount / Writers; time++)
        {
            var number = random.Next(RecordCount);
            if (Read(io, number, record) != 0)
            {
                foreign++;
                continue;
            }

            foreach (var value in new ReadOnlySpan<byte>(record, RecordLength))
            {
                if (!IsWriters(value, number % Writers))
                {
                    foreign++;
                    break;
                }
            }
        }

        return foreign;
    }

    private static unsafe int CountLost(FortranIOContext io)
    {
        var record = stackalloc byte[RecordLength];
        var lost = 0;
        for (var number = 0; number < RecordCount; number++)
        {
            var last = GetValue(number % Writers, Times - 1);
            if (Read(io, number, record) != 0 || new ReadOnlySpan<byte>(record, RecordLength).IndexOfAnyExcept(last) >= 0)
            {
                lost++;
            }
        }

        return lost;
    }

    private static unsafe int Read(FortranIOContext io, int number, byte* record)
    {
        io.ReadUnformatted(Caller, 11, number + 1);
        io.Get(record, RecordLength, 1);
        return io.EndRead();
    }

    // One file of records shared through one FortranIO, given and held as
    // a holding says.
    private sealed class SharedFile : IDisposable
    {
        private readonly FortranIO _io;
        private readonly byte[] _name;
        private readonly string? _path;
        private readonly StreamFileProvider? _streams;

        private SharedFile(FortranIO io, string name, string? path = null, StreamFileProvider? streams = null)
        {
            _io = io;
            _name = Encoding.UTF8.GetBytes(name);
            _path = path;
            _streams = streams;
        }

        public static SharedFile Make(string holding, Func<int, byte> fill)
        {
            var bytes = new byte[RecordLength * RecordCount];
            for (var number = 0; number < RecordCount; number++)
            {
                bytes.AsSpan(number * RecordLength, RecordLength).Fill(fill(number));
            }

            return holding switch
            {
                "memory" => InMemory(bytes, new FortranIOOptions()),
                "held" => InMemory(bytes, new FortranIOOptions { MemoryMode = FortranFileMemoryMode.Snapshot }),
                "copy on write in memory" => InMemory(bytes, new FortranIOOptions { Access = FortranFileAccess.CopyOnWrite }),
                "mount" => Mounted(bytes),
                "stream" => Streamed(bytes),
                "disk" => OnDisk(bytes, new FortranIOOptions()),
                "mapped" => OnDisk(bytes, new FortranIOOptions { MemoryMode = FortranFileMemoryMode.Mapped }),
                "copy on write on disk" => OnDisk(bytes, new FortranIOOptions { Access = FortranFileAccess.CopyOnWrite }),
                "buffered disk" => OnDisk(bytes, new FortranIOOptions { BufferSize = 4096 }),
                _ => throw new ArgumentOutOfRangeException(nameof(holding), holding, "No such holding."),
            };
        }

        // A context's own unit 11 on the file.
        public FortranIOContext OpenRecords()
        {
            var io = new FortranIOContext(_io);
            io.Require(io.Open(Caller, 11, file: _name, access: "DIRECT"u8, recl: RecordLength));
            return io;
        }

        public void Dispose()
        {
            _io.Dispose();
            _streams?.Dispose();
            if (_path is not null)
            {
                File.Delete(_path);
            }
        }

        private static SharedFile InMemory(byte[] bytes, FortranIOOptions options)
        {
            var memory = new MemoryFileProvider(FortranHeap.Native);
            MakeFile(memory, "records", bytes);
            options.DefaultProvider = nameof(MemoryFileProvider);
            return new SharedFile(TestFortran.CreateIO(options, providers: [memory]), "records");
        }

        private static SharedFile Mounted(byte[] bytes)
        {
            var memory = new MemoryFileProvider(FortranHeap.Native);
            memory.Mount("records", new Memory<byte>(bytes));
            return new SharedFile(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, providers: [memory]), "records");
        }

        private static SharedFile Streamed(byte[] bytes)
        {
            var streams = new StreamFileProvider();
            streams.Mount("records", new MemoryStream(bytes, writable: true));
            return new SharedFile(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [streams]), "records", streams: streams);
        }

        private static SharedFile OnDisk(byte[] bytes, FortranIOOptions options)
        {
            var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllBytes(path, bytes);
            return new SharedFile(TestFortran.CreateIO(options), path, path);
        }
    }
}
