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
/// </summary>
internal sealed unsafe class PoisoningHeap : FortranHeap, IDisposable
{
    public const byte Poison = 0xDD;

    private readonly ConcurrentDictionary<nint, nuint> _live = new();
    private readonly ConcurrentBag<nint> _kept = [];
    private volatile bool _isDisposed;

    /// <summary>Gets the number of blocks taken and not given back.</summary>
    public int Live => _live.Count;

    public override void* Allocate(nuint bytes, nuint alignment, bool zeroed)
    {
        var block = Native.Allocate(bytes, alignment, zeroed);
        _live[(nint)block] = bytes;
        return block;
    }

    public override void Free(void* block)
    {
        if (_isDisposed)
        {
            // What a test left to the collector comes here later, and is
            // the system's to take back.
            Native.Free(block);
            return;
        }

        if (!_live.TryRemove((nint)block, out var bytes))
        {
            throw new InvalidOperationException("A block was given back that is not this heap's, or was given back before.");
        }

        NativeMemory.Fill(block, bytes, Poison);
        _kept.Add((nint)block);
    }

    public void Dispose()
    {
        _isDisposed = true;
        while (_kept.TryTake(out var block))
        {
            Native.Free((void*)block);
        }
    }
}
