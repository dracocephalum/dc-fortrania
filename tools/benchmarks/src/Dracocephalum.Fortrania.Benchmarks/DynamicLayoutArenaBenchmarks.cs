using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Dracocephalum.Fortrania.Runtime;

namespace Dracocephalum.Fortrania.Benchmarks;

/// <summary>
/// Where a procedure that calls itself keeps a working buffer for each
/// call: on the thread's stack, which is what such a procedure did; as a
/// frame of the context's <see cref="DynamicLayoutArena"/>; or as a block of the
/// heap taken as the call begins and given back as it ends, which is the
/// safe way and what the reference compiler does for an array whose size
/// it learns on entry.
/// </summary>
/// <remarks>
/// One operation is a procedure three calls deep, each call with a buffer
/// of its own that it stores to at both ends. The buffer is 8 KB or 128
/// KB: three of the larger are most of what a thread's stack of 1 MB has,
/// which is why the stack is no place for them. An arena that keeps the
/// smallest chunk while it is empty takes a second for the larger buffers
/// at every operation and gives it back; one that a library told what its
/// calls need keeps a chunk that holds them.
/// </remarks>
[SkipLocalsInit]
public unsafe class DynamicLayoutArenaBenchmarks : IDisposable
{
    private const int Depth = 3;

    private FortranHeapContext? _heap;
    private DynamicLayoutArena? _frames;
    private DynamicLayoutArena? _told;

    [Params(8 * 1024, 128 * 1024)]
    public int BufferBytes { get; set; }

    [GlobalSetup]
    public void Open()
    {
        _heap = new FortranHeapContext(FortranHeap.Native);
        _frames = new DynamicLayoutArena(_heap);

        // What a library whose calls take such buffers would say of them.
        _told = new DynamicLayoutArena(_heap);
        _told.Hold((long)Depth * BufferBytes);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _frames?.Dispose();
        _told?.Dispose();
        _heap?.Dispose();
        GC.SuppressFinalize(this);
    }

    [Benchmark(Baseline = true)]
    public long KeepEachCallsBufferOnTheStack() => CallOnStack(Depth, BufferBytes);

    [Benchmark]
    public long TakeAFrameForEachCall() => CallInFrame(_frames!, Depth, BufferBytes);

    [Benchmark]
    public long TakeAFrameForEachCallFromAnArenaToldWhatItsLibraryNeeds() => CallInFrame(_told!, Depth, BufferBytes);

    [Benchmark]
    public long TakeABlockOfTheHeapForEachCall() => CallInBlock(_heap!, Depth, BufferBytes);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long CallOnStack(int depth, int bytes)
    {
        var buffer = stackalloc byte[bytes];
        return Work(buffer, bytes, depth) + (depth > 1 ? CallOnStack(depth - 1, bytes) : 0);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long CallInFrame(DynamicLayoutArena frames, int depth, int bytes)
    {
        var mark = frames.GetMark();
        var buffer = frames.Take(bytes);
        var sum = Work(buffer, bytes, depth) + (depth > 1 ? CallInFrame(frames, depth - 1, bytes) : 0);
        frames.Release(mark);
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long CallInBlock(FortranHeapContext heap, int depth, int bytes)
    {
        var buffer = heap.AllocateBlock(FortranHeapUsage.CallFrames, bytes, 64, zeroed: false);
        try
        {
            return Work(buffer, bytes, depth) + (depth > 1 ? CallInBlock(heap, depth - 1, bytes) : 0);
        }
        finally
        {
            heap.FreeBlock(buffer);
        }
    }

    // What a call does with its buffer: little, so that where the buffer
    // came from is what is measured.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long Work(byte* buffer, int bytes, int depth)
    {
        buffer[0] = (byte)depth;
        buffer[bytes - 1] = (byte)(depth + 1);
        return buffer[0] + buffer[bytes - 1];
    }
}
