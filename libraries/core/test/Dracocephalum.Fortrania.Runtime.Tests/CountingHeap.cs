namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A heap of native memory that counts the blocks taken and given back,
/// for tests of what a context takes and that it gives all of it back.
/// </summary>
internal sealed unsafe class CountingHeap : FortranHeap
{
    private int _allocated;
    private int _freed;

    public int Allocated => _allocated;

    public int Freed => _freed;

    public override void* Allocate(nuint bytes, nuint alignment, bool zeroed)
    {
        Interlocked.Increment(ref _allocated);
        return Native.Allocate(bytes, alignment, zeroed);
    }

    public override void Free(void* block, nuint bytes)
    {
        Interlocked.Increment(ref _freed);
        Native.Free(block, bytes);
    }
}
