// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The memory one context holds, taken from an <see cref="IFortranHeap"/>:
/// what its program units keep between calls and the copies of its arena.
/// It is the one place that says how much a context holds and of what, and
/// that gives all of it back when the context is disposed.
/// </summary>
/// <remarks>
/// <para>
/// Memory is handed out in two ways. What stays for as long as the context
/// does, and is small, is carved one piece after another from blocks of
/// one size, so that a context of a thousand program units takes a few
/// blocks from the heap and not a thousand: <see cref="Allocate"/>. What is large,
/// or is given back before the context ends, is a block of the heap's by
/// itself: <see cref="AllocateBlock"/> and <see cref="FreeBlock"/>. A
/// block that is carved holds pieces of one use and no other, so that the
/// heap, which is told the use with every block, can give each use memory
/// of its own.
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
    /// <summary>The bytes of a block that pieces are carved from.</summary>
    public const int CarvedBlockBytes = 64 * 1024;

    // A piece this large is not carved: it would leave most of a block
    // behind it unused, and is a block of its own.
    private const int LargestPiece = CarvedBlockBytes / 4;

    // A block that is carved begins on a line of cache, which is the most any piece asks.
    private const nuint CarvedBlockAlignment = 64;

    private static readonly int Usages = Enum.GetValues<FortranHeapUsage>().Length;

    private readonly IFortranHeap _heap;
    private readonly List<IFortranHeapBlock> _carvedBlocks = [];

    // Every block taken by itself that has not been given back, by its
    // address, with what it is for. A block is asked its address once,
    // when it is taken.
    private readonly Dictionary<nint, (IFortranHeapBlock Block, long Bytes, FortranHeapUsage Use)> _blocks = [];

    private readonly long[] _bytesByUsage = new long[Usages];

    // The block being carved for each use, and how much of it is taken:
    // all of it where there is none yet.
    private readonly nint[] _carving = new nint[Usages];
    private readonly int[] _taken = new int[Usages];
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranHeapContext"/> class.</summary>
    /// <param name="heap">Where its memory comes from; the system's own is <see cref="FortranHeap.Native"/>.</param>
    internal FortranHeapContext(IFortranHeap heap)
    {
        ArgumentNullException.ThrowIfNull(heap);
        _heap = heap;
        Array.Fill(_taken, CarvedBlockBytes);
    }

    /// <summary>
    /// Gets the bytes taken from the heap and not given back: every block that
    /// is carved whole, whatever is carved from it so far, and every block
    /// taken by itself.
    /// </summary>
    public long ReservedBytes { get; private set; }

    /// <summary>Gives the bytes handed out for a use and not given back.</summary>
    /// <param name="usage">What the memory is for.</param>
    /// <returns>The bytes, as they were asked for: what alignment leaves unused between pieces is not among them.</returns>
    public long GetBytes(FortranHeapUsage usage) => _bytesByUsage[(int)usage];

    /// <summary>Hands out memory that is the context's for as long as it lives. It is zero.</summary>
    /// <param name="usage">What the memory is for.</param>
    /// <param name="bytes">The bytes wanted; at least one is given.</param>
    /// <param name="alignment">What the address is to be a multiple of: a power of two, 64 at most.</param>
    /// <returns>The address, which never changes.</returns>
    /// <exception cref="ObjectDisposedException">The context's memory has been disposed.</exception>
    public byte* Allocate(FortranHeapUsage usage, long bytes, int alignment)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (!BitOperations.IsPow2(alignment) || alignment > (int)CarvedBlockAlignment)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two, 64 at most.");
        }

        bytes = Math.Max(bytes, 1);
        if (bytes > LargestPiece)
        {
            return AllocateBlock(usage, bytes, alignment, zeroed: true);
        }

        ref var taken = ref _taken[(int)usage];
        ref var carved = ref _carving[(int)usage];
        var start = (taken + alignment - 1) & -alignment;
        if (start + bytes > CarvedBlockBytes)
        {
            // What is left of the block before is left: under a quarter
            // of it, since no piece is larger.
            var block = _heap.Rent(usage, CarvedBlockBytes, (int)CarvedBlockAlignment, zeroed: true);
            _carvedBlocks.Add(block);
            carved = (nint)block.Address;
            ReservedBytes += CarvedBlockBytes;
            start = 0;
        }

        taken = start + (int)bytes;
        _bytesByUsage[(int)usage] += bytes;
        return (byte*)carved + start;
    }

    /// <summary>Takes a block of the heap by itself, which <see cref="FreeBlock"/> gives back, or disposing the context.</summary>
    /// <param name="usage">What the memory is for.</param>
    /// <param name="bytes">The bytes wanted; at least one is given.</param>
    /// <param name="alignment">What the address is to be a multiple of: a power of two.</param>
    /// <param name="zeroed">Whether its bytes are to be zero.</param>
    /// <returns>The address, which never changes.</returns>
    /// <exception cref="ObjectDisposedException">The context's memory has been disposed.</exception>
    public byte* AllocateBlock(FortranHeapUsage usage, long bytes, int alignment, bool zeroed)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (!BitOperations.IsPow2(alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two.");
        }

        bytes = Math.Max(bytes, 1);
        var block = _heap.Rent(usage, bytes, alignment, zeroed);
        var address = block.Address;
        _blocks.Add((nint)address, (block, bytes, usage));
        ReservedBytes += bytes;
        _bytesByUsage[(int)usage] += bytes;
        return address;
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
        _bytesByUsage[(int)held.Use] -= held.Bytes;
        held.Block.Dispose();
    }

    /// <summary>Gives everything back to the heap. No address handed out may be used afterwards.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        foreach (var block in _carvedBlocks)
        {
            block.Dispose();
        }

        foreach (var held in _blocks.Values)
        {
            held.Block.Dispose();
        }

        _carvedBlocks.Clear();
        _blocks.Clear();
        Array.Clear(_carving);
        Array.Fill(_taken, CarvedBlockBytes);
        ReservedBytes = 0;
        Array.Clear(_bytesByUsage);
    }
}
