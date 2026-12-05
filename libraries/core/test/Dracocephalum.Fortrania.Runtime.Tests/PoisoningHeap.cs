using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A heap for tests of what several threads do to memory that may be given
/// back under them. A block given back is filled with a byte no test
/// writes and then kept, never handed out again, so that a read of memory
/// that is no longer its reader's finds that byte every time, where the
/// system's heap would let it find what it expected often enough to pass.
/// A block made longer is always moved, which is the worst a heap can do.
/// A block given back with another length than it was taken with is
/// refused.
/// </summary>
internal sealed unsafe class PoisoningHeap : DelegatingFortranHeap, IDisposable
{
    public const byte Poison = 0xDD;

    private readonly ConcurrentDictionary<nint, nuint> _live = new();
    private readonly ConcurrentBag<(nint Block, nuint Bytes)> _kept = [];
    private volatile bool _isDisposed;

    public PoisoningHeap()
        : base(Native)
    {
    }

    /// <summary>Gets the number of blocks taken and not given back.</summary>
    public int Live => _live.Count;

    protected internal override void* Allocate(FortranHeapUsage usage, nuint bytes, nuint alignment, bool zeroed)
    {
        var block = base.Allocate(usage, bytes, alignment, zeroed);
        _live[(nint)block] = bytes;
        return block;
    }

    protected internal override void Free(FortranHeapUsage usage, void* block, nuint bytes)
    {
        if (_isDisposed)
        {
            // What a test left to the collector comes here later, and is
            // the system's to take back.
            base.Free(usage, block, bytes);
            return;
        }

        if (!_live.TryRemove((nint)block, out var taken))
        {
            throw new InvalidOperationException("A block was given back that is not this heap's, or was given back before.");
        }

        if (taken != bytes)
        {
            throw new InvalidOperationException($"A block of {taken} bytes was given back as one of {bytes}.");
        }

        NativeMemory.Fill(block, bytes, Poison);
        _kept.Add(((nint)block, bytes));
    }

    public void Dispose()
    {
        _isDisposed = true;
        while (_kept.TryTake(out var kept))
        {
            base.Free(FortranHeapUsage.Files, (void*)kept.Block, kept.Bytes);
        }
    }
}
