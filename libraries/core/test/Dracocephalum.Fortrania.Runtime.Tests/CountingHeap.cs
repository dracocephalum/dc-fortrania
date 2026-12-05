namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A heap of native memory that counts the blocks taken and given back,
/// for tests of what a context takes and that it gives all of it back.
/// </summary>
internal sealed unsafe class CountingHeap : DelegatingFortranHeap
{
    private int _allocated;
    private int _freed;

    public CountingHeap()
        : base(Native)
    {
    }

    public int Allocated => _allocated;

    public int Freed => _freed;

    protected internal override void* Allocate(FortranHeapUse use, nuint bytes, nuint alignment, bool zeroed)
    {
        Interlocked.Increment(ref _allocated);
        return base.Allocate(use, bytes, alignment, zeroed);
    }

    protected internal override void Free(FortranHeapUse use, void* block, nuint bytes)
    {
        Interlocked.Increment(ref _freed);
        base.Free(use, block, bytes);
    }
}
