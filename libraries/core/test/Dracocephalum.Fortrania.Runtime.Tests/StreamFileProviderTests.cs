using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Streams a host mounts under names: what a program may do to them, who
/// disposes them, and streams that take bytes only in order, sockets among
/// them.
/// </summary>
public class StreamFileProviderTests
{
    [Fact]
    public unsafe void Open_WhenAProgramMakesReplacesOrDeletesFiles_ShouldDoOnlyWhatAMountedStreamLets()
    {
        // Arrange
        var table = new MemoryStream(Records(2));
        var pipe = new InOrderStream(new MemoryStream());
        var sut = new StreamFileProvider();
        sut.Mount("table.dat", table);
        sut.Mount("pipe", pipe);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]));
        int exists;

        // Act
        var missing = io.Open(Caller, 11, file: "none.dat"u8, status: "OLD"u8);
        var made = io.Open(Caller, 11, file: "none.dat"u8, status: "NEW"u8);
        var unknown = io.Open(Caller, 11, file: "none.dat"u8);
        var scratch = io.Open(Caller, 11, status: "SCRATCH"u8);
        var asNew = io.Open(Caller, 11, file: "table.dat"u8, status: "NEW"u8);
        var pipeReplaced = io.Open(Caller, 11, file: "pipe"u8, status: "REPLACE"u8);
        io.InquireFile(Caller, "table.dat"u8, exist: &exists).ShouldBe(0);
        io.Open(Caller, 11, file: "table.dat"u8, status: "REPLACE"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var deleted = io.Close(Caller, 11, status: "DELETE"u8);

        // Assert: only what was mounted is there, and a replaced stream is
        // the same stream emptied.
        (missing, made, unknown, scratch, asNew, pipeReplaced, exists, deleted).ShouldBe((2, 13, 13, 13, 17, 13, 1, 13));
        table.Length.ShouldBe(0);
        sut.Exists(FileRequests.Request("table.dat")).ShouldBeTrue();
    }

    [Fact]
    public unsafe void Open_WhenTwoContextsShareOneStream_ShouldReadWhatTheOtherWrote()
    {
        // Arrange
        var sut = new StreamFileProvider();
        sut.Mount("table.dat", new MemoryStream(Records(3)));
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]);
        using var first = new FortranIOContext(shared);
        using var second = new FortranIOContext(shared);
        long value = -2, read = 0, other = 0;

        // Act
        first.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        second.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(first, 2, &value).ShouldBe(0);
        Read(second, 2, &read).ShouldBe(0);
        Read(second, 3, &other).ShouldBe(0);

        // Assert
        (read, other).ShouldBe((-2L, 3000L));
    }

    [Fact]
    public void Unmount_WhenAStreamIsTheProvidersToDispose_ShouldDisposeItWithItsLastUnitAndOnlyThen()
    {
        // Arrange
        var owned = new MemoryStream(Records(1));
        var left = new MemoryStream(Records(1));
        var sut = new StreamFileProvider();
        sut.Mount("owned", owned);
        sut.Mount("left", left, leaveOpen: true);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]));

        // Act
        io.Open(Caller, 11, file: "owned"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var unmounted = sut.Unmount("owned");
        var whileOpen = owned.CanRead;
        var again = io.Open(Caller, 12, file: "owned"u8, status: "OLD"u8);
        io.Close(Caller, 11).ShouldBe(0);
        var afterClose = owned.CanRead;
        sut.Dispose();

        // Assert
        (unmounted, whileOpen, again, afterClose).ShouldBe((true, true, 2, false));
        left.CanRead.ShouldBeTrue();
        sut.Unmount("left").ShouldBeFalse();
    }

    [Fact]
    public unsafe void Open_WhenWhatMakesAStreamIsMounted_ShouldGiveEachOpenOneOfItsOwnAndDisposeItWithItsUnit()
    {
        // Arrange
        var made = new List<MemoryStream>();
        var sut = new StreamFileProvider();
        sut.Mount("table.dat", () =>
        {
            var stream = new MemoryStream();
            stream.Write(Records(2));
            made.Add(stream);
            return stream;
        });
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]);
        using var first = new FortranIOContext(shared);
        using var second = new FortranIOContext(shared);
        long value = -2, read = 0;

        // Act
        first.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        second.Open(Caller, 11, file: "table.dat"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(first, 1, &value).ShouldBe(0);
        Read(second, 1, &read).ShouldBe(0);
        first.Close(Caller, 11).ShouldBe(0);

        // Assert: what one wrote the other's stream has not.
        read.ShouldBe(1000L);
        made.Count.ShouldBe(2);
        (made[0].CanRead, made[1].CanRead).ShouldBe((false, true));
    }

    [Fact]
    public void Read_WhenTheStreamTakesBytesInOrder_ShouldGiveItsLinesInSequenceAndRefuseDirectAccess()
    {
        // Arrange
        var sut = new StreamFileProvider();
        sut.Mount("pipe", new InOrderStream(new MemoryStream("FIRST\nSECOND\n"u8.ToArray())));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]));

        // Act
        var direct = io.Open(Caller, 11, file: "pipe"u8, access: "DIRECT"u8, recl: 8);
        io.Open(Caller, 11, file: "pipe"u8).ShouldBe(0);
        var lines = (ReadLine(io, 11), ReadLine(io, 11), ReadLine(io, 11));

        // Assert
        direct.ShouldBe(5001);
        lines.ShouldBe(((0, "FIRST"), (0, "SECOND"), (-1, null)));
    }

    [Fact]
    public unsafe void Open_WhenAStreamThatTakesBytesInOrderIsHeldInMemory_ShouldBeReadToItsEndAndThenAtAnyPosition()
    {
        // Arrange: longer than the block it is first read into, and held
        // as a snapshot by one FortranIO and copied on write by another.
        var sut = new StreamFileProvider();
        sut.Mount("records", () => new InOrderStream(new MemoryStream(Records(20_000))));
        var snapshot = new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read };
        var copied = new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider), Access = FortranFileAccess.CopyOnWrite };
        using var reader = new FortranIOContext(TestFortran.CreateIO(snapshot, providers: [sut]));
        using var writer = new FortranIOContext(TestFortran.CreateIO(copied, providers: [sut]));
        long last = 0, first = 0, written = -7, back = 0;

        // Act
        reader.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Read(reader, 20_000, &last).ShouldBe(0);
        Read(reader, 1, &first).ShouldBe(0);
        writer.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        Write(writer, 19_999, &written).ShouldBe(0);
        Read(writer, 19_999, &back).ShouldBe(0);

        // Assert
        (last, first, back).ShouldBe((20_000_000L, 1000L, -7L));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public unsafe void Open_WhenAStreamIsHeldAsASnapshot_ShouldMakeOneStreamForEachSnapshotTaken(bool canSeek)
    {
        // Arrange: a stream for each OPEN, counted, and a snapshot that is
        // let go of when its unit is closed.
        var made = 0;
        var sut = new StreamFileProvider();
        sut.Mount("records", () =>
        {
            made++;
            var stream = new MemoryStream(Records(2));
            return canSeek ? stream : new InOrderStream(stream);
        });
        var options = new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot, Access = FortranFileAccess.Read };
        using var io = new FortranIOContext(TestFortran.CreateIO(options, providers: [sut]));
        long read = 0;

        // Act
        io.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);
        var first = made;
        Read(io, 2, &read).ShouldBe(0);
        io.Close(Caller, 11).ShouldBe(0);
        io.Open(Caller, 11, file: "records"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);

        // Assert: one stream asked how long it is and read, each time.
        (first, made, read).ShouldBe((1, 2, 2000L));
    }

    [Fact]
    public async Task Open_WhenWhatMakesAStreamConnectsASocket_ShouldWriteARequestAndReadTheReplyOnOneUnit()
    {
        // Arrange: a server that answers one line and hangs up.
        var token = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = AnswerOnce(listener, token);
        var sut = new StreamFileProvider();
        sut.Mount("server", () => Connect(port));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]));

        // Act
        io.Open(Caller, 11, file: "server"u8).ShouldBe(0);
        var asked = WriteLine(io, 11, "PING");
        var reply = ReadLine(io, 11);
        var after = ReadLine(io, 11);
        io.Close(Caller, 11).ShouldBe(0);
        await server;

        // Assert: the server's hanging up is the end of the file.
        (asked, reply, after).ShouldBe((0, (0, "PONG PING"), (-1, null)));
    }

    [Fact]
    public async Task Read_WhenOneContextWaitsOnASocketAnotherShares_ShouldLetTheOtherWriteMeanwhile()
    {
        // Arrange: one socket, mounted once and shared by two contexts.
        var token = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = AnswerOnce(listener, token);
        var socket = new InOrderStream(Connect(port));
        var sut = new StreamFileProvider();
        sut.Mount("server", socket);
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]);
        using var waiting = new FortranIOContext(shared);
        using var asking = new FortranIOContext(shared);
        waiting.Open(Caller, 11, file: "server"u8).ShouldBe(0);
        asking.Open(Caller, 11, file: "server"u8).ShouldBe(0);

        // Act: the read waits for a reply to what has not been sent yet.
        var reply = Task.Factory.StartNew(() => ReadLine(waiting, 11), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        socket.Reading.Wait(token);
        var asked = WriteLine(asking, 11, "PING");
        var (status, text) = await reply;
        await server;

        // Assert
        (asked, status, text).ShouldBe((0, 0, "PONG PING"));
    }

    [Fact]
    public async Task Open_WhenTheNameIsMountedAndUnmountedMeanwhile_ShouldGiveTheStreamOrNoneAndDisposeEachOnceAfterItsLastUnit()
    {
        // Arrange
        var sut = new StreamFileProvider();
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(StreamFileProvider) }, providers: [sut]);
        var mounted = new ConcurrentQueue<CountedStream>();
        var opened = 0;
        using var stop = new CancellationTokenSource();
        var token = TestContext.Current.CancellationToken;

        // Act: a stream is mounted under the name and taken away again, over
        // and over, while other contexts open it, read it and close it.
        var openers = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(
            () => CountWrongOpens(shared, ref opened, stop.Token),
            token,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)).ToArray();
        for (var time = 0; time < 3_000 || Volatile.Read(ref opened) == 0; time++)
        {
            var stream = new CountedStream(Records(1));
            mounted.Enqueue(stream);
            sut.Mount("churn", stream);
            Thread.Yield();
            sut.Unmount("churn").ShouldBeTrue();
        }

        await stop.CancelAsync();
        var wrong = (await Task.WhenAll(openers)).Sum();
        sut.Dispose();

        // Assert
        wrong.ShouldBe(0);
        mounted.ShouldAllBe(stream => stream.Disposals == 1);
    }

    // Opens the name over and over, and gives how many times it was opened
    // and then not read or closed, or not opened for any reason but that
    // nothing was mounted under it.
    private static unsafe int CountWrongOpens(FortranIO shared, ref int opened, CancellationToken stop)
    {
        using var io = new FortranIOContext(shared);
        long value = 0;
        var wrong = 0;
        while (!stop.IsCancellationRequested)
        {
            var status = io.Open(Caller, 11, file: "churn"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 8);
            if (status == 2)
            {
                continue;
            }

            if (status != 0)
            {
                wrong++;
                continue;
            }

            Interlocked.Increment(ref opened);
            wrong += Read(io, 1, &value) == 0 && value == 1000 ? 0 : 1;
            wrong += io.Close(Caller, 11) == 0 ? 0 : 1;
        }

        return wrong;
    }

    private static async Task AnswerOnce(TcpListener listener, CancellationToken token)
    {
        using var client = await listener.AcceptTcpClientAsync(token);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var line = await reader.ReadLineAsync(token);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"PONG {line}\n"), token);
    }

    private static NetworkStream Connect(int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Connect(IPAddress.Loopback, port);
        return new NetworkStream(socket, ownsSocket: true);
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

    private static unsafe (int Status, string? Text) ReadLine(FortranIOContext io, int unit)
    {
        byte* text = stackalloc byte[40];
        io.ReadFormatted(Caller, unit, "(A)"u8);
        io.Read(text, 40);
        var status = io.EndRead();
        return (status, status == 0 ? Encoding.ASCII.GetString(text, 40).TrimEnd() : null);
    }

    private static unsafe int WriteLine(FortranIOContext io, int unit, string line)
    {
        var bytes = Encoding.ASCII.GetBytes(line);
        io.WriteFormatted(Caller, unit, "(A)"u8);
        fixed (byte* text = bytes)
        {
            io.Write(text, bytes.Length);
        }

        return io.EndWrite();
    }

    private static unsafe int Read(FortranIOContext io, int record, long* value)
    {
        io.ReadUnformatted(Caller, 11, record);
        io.Get(value, 8, 1);
        return io.EndRead();
    }

    private static unsafe int Write(FortranIOContext io, int record, long* value)
    {
        io.WriteUnformatted(Caller, 11, record);
        io.Put(value, 8, 1);
        return io.EndWrite();
    }

    // A stream that counts the times it is disposed.
    private sealed class CountedStream(byte[] bytes) : MemoryStream(bytes)
    {
        private int _disposals;

        public int Disposals => Volatile.Read(ref _disposals);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _disposals);
            }

            base.Dispose(disposing);
        }
    }
}
