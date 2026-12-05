// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The memory one context holds, taken from a <see cref="FortranHeap"/>:
/// what its program units keep between calls and the copies of its arena.
/// It is the one place that says how much a context holds and of what, and
/// that gives all of it back when the context is disposed.
/// </summary>
/// <remarks>
/// <para>
/// Memory is handed out in two ways. What stays for as long as the context
/// does, and is small, is carved one piece after another from chunks, so
/// that a context of a thousand program units takes a few chunks from the
/// heap and not a thousand blocks: <see cref="Allocate"/>. What is large,
/// or is given back before the context ends, is a block of the heap's by
/// itself: <see cref="AllocateBlock"/> and <see cref="FreeBlock"/>.
/// </para>
/// <para>
/// Nothing it hands out ever moves. Like the context it serves one caller
/// at a time and takes no lock; the heap behind it is the one that several
/// contexts share.
/// </para>
/// <para>
/// It is not freed by the garbage collector over native memory. One that
/// is dropped without being disposed keeps its memory until the process
/// ends.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class FortranHeapContext : IDisposable
{
    /// <summary>The bytes of a chunk, which pieces are carved from.</summary>
    public const int ChunkBytes = 64 * 1024;

    // A piece this large is not carved: it would leave most of a chunk
    // behind it unused, and is a block of its own.
    private const int LargestPiece = ChunkBytes / 4;

    // A chunk begins on a line of cache, which is the most any piece asks.
    private const nuint ChunkAlignment = 64;

    private readonly FortranHeap _heap;
    private readonly List<nint> _chunks = [];

    // Every block taken by itself that has not been given back, with its
    // bytes and what it is for.
    private readonly Dictionary<nint, (long Bytes, FortranHeapUse Use)> _blocks = [];

    private readonly long[] _bytesByUse = new long[Enum.GetValues<FortranHeapUse>().Length];

    // The chunk being carved, and how much of it is taken.
    private byte* _chunk;
    private int _taken = ChunkBytes;
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranHeapContext"/> class.</summary>
    /// <param name="heap">Where its memory comes from; the system's own is <see cref="FortranHeap.Native"/>.</param>
    internal FortranHeapContext(FortranHeap heap)
    {
        ArgumentNullException.ThrowIfNull(heap);
        _heap = heap;
    }

    /// <summary>
    /// Gets the bytes taken from the heap and not given back: every chunk
    /// whole, whatever is carved from it so far, and every block held.
    /// </summary>
    public long ReservedBytes { get; private set; }

    /// <summary>Gives the bytes handed out for a use and not given back.</summary>
    /// <param name="use">What the memory is for.</param>
    /// <returns>The bytes, as they were asked for: what alignment leaves unused between pieces is not among them.</returns>
    public long GetBytes(FortranHeapUse use) => _bytesByUse[(int)use];

    /// <summary>Hands out memory that is the context's for as long as it lives. It is zero.</summary>
    /// <param name="bytes">The bytes wanted; at least one is given.</param>
    /// <param name="alignment">What the address is to be a multiple of: a power of two, 64 at most.</param>
    /// <param name="use">What the memory is for.</param>
    /// <returns>The address, which never changes.</returns>
    /// <exception cref="ObjectDisposedException">The context's memory has been disposed.</exception>
    public byte* Allocate(long bytes, int alignment, FortranHeapUse use)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (!BitOperations.IsPow2(alignment) || alignment > (int)ChunkAlignment)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two, 64 at most.");
        }

        bytes = Math.Max(bytes, 1);
        if (bytes > LargestPiece)
        {
            return AllocateBlock(bytes, alignment, zeroed: true, use);
        }

        var start = (_taken + alignment - 1) & -alignment;
        if (start + bytes > ChunkBytes)
        {
            // What is left of the chunk before is left: under a quarter
            // of it, since no piece is larger.
            _chunk = (byte*)_heap.Allocate(ChunkBytes, ChunkAlignment, zeroed: true);
            _chunks.Add((nint)_chunk);
            ReservedBytes += ChunkBytes;
            start = 0;
        }

        _taken = start + (int)bytes;
        _bytesByUse[(int)use] += bytes;
        return _chunk + start;
    }

    /// <summary>Takes a block of the heap by itself, which <see cref="FreeBlock"/> gives back, or disposing the context.</summary>
    /// <param name="bytes">The bytes wanted; at least one is given.</param>
    /// <param name="alignment">What the address is to be a multiple of: a power of two.</param>
    /// <param name="zeroed">Whether its bytes are to be zero.</param>
    /// <param name="use">What the memory is for.</param>
    /// <returns>The address, which never changes.</returns>
    /// <exception cref="ObjectDisposedException">The context's memory has been disposed.</exception>
    public byte* AllocateBlock(long bytes, int alignment, bool zeroed, FortranHeapUse use)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (!BitOperations.IsPow2(alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two.");
        }

        bytes = Math.Max(bytes, 1);
        var block = (byte*)_heap.Allocate(checked((nuint)bytes), (nuint)alignment, zeroed);
        _blocks.Add((nint)block, (bytes, use));
        ReservedBytes += bytes;
        _bytesByUse[(int)use] += bytes;
        return block;
    }

    /// <summary>Gives a block back to the heap. No address into it may be used afterwards.</summary>
    /// <param name="block">An address <see cref="AllocateBlock"/> gave, and that was not given back since.</param>
    /// <exception cref="ArgumentException">The address is not that of a block the context holds.</exception>
    public void FreeBlock(byte* block)
    {
        if (!_blocks.Remove((nint)block, out var held))
        {
            throw new ArgumentException("The address is not that of a block this context holds.", nameof(block));
        }

        ReservedBytes -= held.Bytes;
        _bytesByUse[(int)held.Use] -= held.Bytes;
        _heap.Free(block, (nuint)held.Bytes);
    }

    /// <summary>Gives everything back to the heap. No address handed out may be used afterwards.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        foreach (var chunk in _chunks)
        {
            _heap.Free((void*)chunk, ChunkBytes);
        }

        foreach (var (block, held) in _blocks)
        {
            _heap.Free((void*)block, (nuint)held.Bytes);
        }

        _chunks.Clear();
        _blocks.Clear();
        _chunk = null;
        ReservedBytes = 0;
        Array.Clear(_bytesByUse);
    }
}
