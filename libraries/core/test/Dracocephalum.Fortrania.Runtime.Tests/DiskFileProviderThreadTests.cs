using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// What several threads may do at once to a file of the disk that is held
/// in memory and written.
/// </summary>
public class DiskFileProviderThreadTests
{
    [Fact]
    public async Task Read_WhenAnotherThreadMakesASnapshotLonger_ShouldSeeOnlyWhatWasWritten()
    {
        // Arrange: every record of 8 bytes holds its own number, and a
        // block given back is filled with a byte no record holds.
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, new byte[8]);
        using var heap = new PoisoningHeap();
        var provider = new DiskFileProvider();
        using var shared = TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, providers: [provider], heap: heap);
        var snapshot = new FortranFileTreatment(FortranFileMemoryMode.Snapshot, FortranFileAccess.ReadWrite, FortranFileMemoryRetention.UntilClosed, 0, FortranByteOrder.Default);
        const int Count = 60_000;
        var failures = 0;
        var reads = 0L;
        using var stop = new CancellationTokenSource();
        try
        {
            using var writer = shared.Open(provider, Request(path, FortranFileStatus.Old) with { Treatment = snapshot }, path, shared.MakeUnitList(), out _);

            // Act
            var readers = Enumerable.Range(0, 3).Select(index => Task.Factory.StartNew(
                () =>
                {
                    using var reader = shared.Open(provider, Request(path, FortranFileStatus.Old) with { Treatment = snapshot }, path, shared.MakeUnitList(), out _);
                    Span<byte> record = stackalloc byte[8];
                    var random = new Random(index);
                    while (!stop.IsCancellationRequested)
                    {
                        var number = random.NextInt64(reader.Length / 8);
                        if (reader.Read(number * 8, record) != 8 || BitConverter.ToInt64(record) != number)
                        {
                            Interlocked.Increment(ref failures);
                        }

                        Interlocked.Increment(ref reads);
                    }
                },
                TestContext.Current.CancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default)).ToArray();

            for (long number = 1; number < Count; number++)
            {
                writer.Write(number * 8, BitConverter.GetBytes(number));
                if (number % 2000 == 0)
                {
                    var seen = Volatile.Read(ref reads);
                    SpinWait.SpinUntil(() => Volatile.Read(ref reads) > seen, TimeSpan.FromSeconds(30)).ShouldBeTrue();
                }
            }

            await stop.CancelAsync();
            await Task.WhenAll(readers);
            writer.Dispose();

            // Assert
            failures.ShouldBe(0);
            heap.Live.ShouldBe(0);
            new FileInfo(path).Length.ShouldBe(Count * 8L);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
