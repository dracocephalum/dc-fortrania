using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A heap that is a host's own from the ground up, with nothing of the
/// runtime's under it: what a context, a file in memory and what a
/// <see cref="FortranIO"/> holds take of it, and that all of it goes
/// back.
/// </summary>
public unsafe class IFortranHeapTests
{
    [Fact]
    public void Rent_WhenAContextIsGivenAHeapOfTheHostsOwn_ShouldTakeItsStateAndItsBuffersThereAndGiveAllBack()
    {
        // Arrange
        var heap = new OwnHeap();
        using var io = TestFortran.CreateIO();
        var sut = new FortranContext(new FortranContextOptions { LocalBufferPlacement = LocalBufferPlacement.Arena }, heap, io);

        // Act
        var state = sut.StateMemory.Allocate(64);
        state[63] = 7;
        sut.StaticLayoutArena.Register("Library", 100, 100, [], LocalBufferPlacement.Balanced, hasLargeBuffers: false);
        sut.StaticLayoutArena.Push();
        sut.StaticLayoutArena.Pop();
        var held = heap.Live;
        sut.Dispose();

        // Assert
        (heap.Rented(FortranHeapUsage.SavedState), heap.Rented(FortranHeapUsage.LocalBuffers), heap.Rented(FortranHeapUsage.Files)).ShouldBe((1, 1, 0));
        (held, heap.Live, heap.DisposedTwice).ShouldBe((2, 0, 0));
    }

    [Theory]
    [InlineData(MemoryFileLayout.Segmented)]
    [InlineData(MemoryFileLayout.Contiguous)]
    public void Rent_WhenAFileIsMadeInMemoryOfTheHostsOwn_ShouldHoldWhatIsWrittenAndGiveAllBack(MemoryFileLayout layout)
    {
        // Arrange: a file long enough to be in several pieces, or to be
        // moved as it grows.
        var heap = new OwnHeap();
        var sut = new MemoryFileProvider(heap) { Layout = layout };
        var written = new byte[100_000];
        Random.Shared.NextBytes(written);

        // Act
        MakeFile(sut, "made.dat", written);
        sut.TryGetContents("made.dat", out var read).ShouldBeTrue();
        var held = heap.Live;
        sut.Dispose();

        // Assert
        read.ShouldBe(written);
        held.ShouldBeGreaterThan(0);
        heap.Rented(FortranHeapUsage.Files).ShouldBeGreaterThan(0);
        (heap.Rented(FortranHeapUsage.SavedState), heap.Live, heap.DisposedTwice).ShouldBe((0, 0, 0));
    }

    [Fact]
    public void Rent_WhenAFortranIOHoldsAFileInMemoryOfTheHostsOwn_ShouldReadItThereAndGiveAllBack()
    {
        // Arrange
        var heap = new OwnHeap();
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "kept.dat", [1, 2, 3, 4]);
        var options = new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider), MemoryMode = FortranFileMemoryMode.Snapshot };
        var shared = new FortranIO(options, heap, [files]);
        var record = stackalloc byte[4];

        // Act
        using (var sut = new FortranIOContext(shared))
        {
            sut.Open(Caller, 11, file: "kept.dat"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
            sut.ReadUnformatted(Caller, 11, 1);
            sut.Get(record, 4, 1);
            sut.EndRead().ShouldBe(0);
        }

        var held = heap.Live;
        shared.Dispose();

        // Assert
        new ReadOnlySpan<byte>(record, 4).ToArray().ShouldBe([1, 2, 3, 4]);
        (heap.Rented(FortranHeapUsage.Files), heap.Live, heap.DisposedTwice).ShouldBe((1, 0, 0));
        held.ShouldBeLessThanOrEqualTo(1);
    }

    // A heap with nothing of the runtime's in it: the system's aligned
    // memory, and a count of what is taken for each use and given back.
    private sealed class OwnHeap : IFortranHeap
    {
        private readonly ConcurrentDictionary<FortranHeapUsage, int> _rented = new();
        private int _live;
        private int _disposedTwice;

        public bool IsManaged => false;

        public int Live => _live;

        public int DisposedTwice => _disposedTwice;

        public int Rented(FortranHeapUsage usage) => _rented.GetValueOrDefault(usage);

        public IFortranHeapBlock Rent(FortranHeapUsage usage, long bytes, int alignment = 16, bool zeroed = false)
        {
            _rented.AddOrUpdate(usage, 1, static (_, count) => count + 1);
            Interlocked.Increment(ref _live);
            return new OwnBlock(this, bytes, alignment, zeroed);
        }

        private sealed class OwnBlock : IFortranHeapBlock
        {
            private readonly OwnHeap _heap;
            private readonly int _alignment;
            private int _isDisposed;

            public OwnBlock(OwnHeap heap, long bytes, int alignment, bool zeroed)
            {
                _heap = heap;
                _alignment = alignment;
                Length = bytes;
                Address = (byte*)NativeMemory.AlignedAlloc((nuint)Math.Max(bytes, 1), (nuint)alignment);
                if (zeroed)
                {
                    NativeMemory.Clear(Address, (nuint)bytes);
                }
            }

            public byte* Address { get; private set; }

            public long Length { get; private set; }

            public void Resize(long bytes)
            {
                Address = (byte*)NativeMemory.AlignedRealloc(Address, (nuint)Math.Max(bytes, 1), (nuint)_alignment);
                Length = bytes;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
                {
                    Interlocked.Increment(ref _heap._disposedTwice);
                    return;
                }

                NativeMemory.AlignedFree(Address);
                Interlocked.Decrement(ref _heap._live);
            }
        }
    }
}
