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

    protected internal override void* Allocate(nuint bytes, nuint alignment, bool zeroed, FortranHeapUse use)
    {
        Interlocked.Increment(ref _allocated);
        return base.Allocate(bytes, alignment, zeroed, use);
    }

    protected internal override void Free(void* block, nuint bytes, FortranHeapUse use)
    {
        Interlocked.Increment(ref _freed);
        base.Free(block, bytes, use);
    }
}
