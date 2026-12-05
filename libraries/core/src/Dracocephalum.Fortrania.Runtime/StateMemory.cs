// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The memory a context's translated libraries keep between calls: what
/// the FORTRAN declares <c>SAVE</c> or initializes with <c>DATA</c>, and
/// local arrays too large for the stack. A context has one, and each
/// program unit's instance in the context takes a block of it when it is
/// made. A block never moves, so an address into it stays good until the
/// context is disposed, and it is zero when handed out.
/// </summary>
/// <remarks>
/// The memory is the context's <see cref="FortranHeapContext"/>'s, which
/// counts it with the rest of what the context holds and gives it back.
/// It is not freed by the garbage collector: one that is dropped without
/// its context being disposed keeps its memory until the process ends.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class StateMemory : IDisposable
{
    // What a block's address is a multiple of, which serves any numeric
    // type and is what the system's own allocator gives.
    private const int Alignment = 16;

    private readonly FortranHeapContext _heap;
    private readonly bool _ownsHeap;
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="StateMemory"/> class that takes its memory from a heap of its own.</summary>
    internal StateMemory()
    {
        _heap = new FortranHeapContext(FortranHeap.Native);
        _ownsHeap = true;
    }

    internal StateMemory(FortranHeapContext heap) => _heap = heap;

    /// <summary>Gets the number of bytes handed out so far.</summary>
    public long Allocated { get; private set; }

    /// <summary>Hands out a block of zeroed memory.</summary>
    /// <param name="size">The number of bytes; at least one is given.</param>
    /// <returns>The address of the block, aligned for any numeric type.</returns>
    /// <exception cref="ObjectDisposedException">The memory has been disposed.</exception>
    public byte* Allocate(int size)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(size);

        var block = _heap.Allocate(FortranHeapUsage.SavedState, size, Alignment);
        Allocated += Math.Max(size, 1);
        return block;
    }

    /// <summary>
    /// Ends the handing out of blocks. The blocks are freed with the heap
    /// they came from: at once where this has a heap of its own, and when
    /// the context is disposed where it is a context's. No address into
    /// them may be used after that.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_ownsHeap)
        {
            _heap.Dispose();
        }
    }
}
