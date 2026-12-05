// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A block of memory taken from a <see cref="FortranHeap"/> that knows
/// where it came from and gives itself back: an address, a length, and
/// the heap, returned to it when the block is disposed. It is for memory
/// that lives by itself, a file's or a host's own, where a bare address
/// would have to be carried with its heap and its length and freed once
/// by hand.
/// </summary>
/// <remarks>
/// The memory stays where it is unless the block is made longer or
/// shorter, <see cref="Resize"/>, which may move it. Disposing it a
/// second time does nothing, and may be done from any thread; what the
/// block holds is not guarded, and nobody may be reading it when it is
/// resized or disposed. A heap that keeps blocks
/// to hand out again is given the length with the block, which a bare
/// address does not carry.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class FortranHeapBlock : IFortranHeapBlock
{
    private byte* _address;
    private int _isDisposed;

    internal FortranHeapBlock(FortranHeap heap, FortranHeapUsage usage, byte* address, long length, int alignment)
    {
        Heap = heap;
        Usage = usage;
        _address = address;
        Length = length;
        Alignment = alignment;
    }

    /// <summary>Gets the heap the block was taken from, and goes back to.</summary>
    public FortranHeap Heap { get; }

    /// <summary>Gets the bytes in the block.</summary>
    public long Length { get; private set; }

    /// <summary>Gets the power of two the block's address is a multiple of.</summary>
    public int Alignment { get; }

    /// <summary>Gets what the memory is for, as it was taken.</summary>
    public FortranHeapUsage Usage { get; }

    /// <summary>Gets a value indicating whether the block has been given back.</summary>
    public bool IsDisposed => Volatile.Read(ref _isDisposed) != 0;

    /// <summary>
    /// Gets a value indicating whether the block is cleared before it is
    /// given back, so that whoever is handed the memory next finds nothing
    /// of what it held. It is not unless this is set, which may be done at
    /// any time before.
    /// </summary>
    public bool ClearsOnDispose { get; set; }

    /// <summary>Gets the first byte of the block.</summary>
    public byte* Address
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _address;
        }
    }

    /// <summary>
    /// Makes the block longer or shorter. It may move: what it held is
    /// kept, as far as the new length reaches, and
    /// <see cref="Address"/> says where it is from then on. What it
    /// gained is not cleared.
    /// </summary>
    /// <param name="bytes">The bytes the block is to have.</param>
    public void Resize(long bytes)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        _address = (byte*)Heap.Reallocate(Usage, _address, (nuint)Math.Max(Length, 1), (nuint)Math.Max(bytes, 1), (nuint)Alignment);
        Length = bytes;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
        {
            return;
        }

        if (ClearsOnDispose)
        {
            NativeMemory.Clear(_address, (nuint)Length);
        }

        Heap.Free(Usage, _address, (nuint)Math.Max(Length, 1));
    }
}
