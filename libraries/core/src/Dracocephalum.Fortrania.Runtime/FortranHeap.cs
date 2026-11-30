// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where the memory of contexts comes from: blocks that never move, each
/// taken and given back by itself. A context's
/// <see cref="FortranHeapContext"/> takes its chunks and its large blocks
/// here, and several contexts may be given the same one.
/// </summary>
/// <remarks>
/// <para>
/// A block never moves, so its address is good until the block is freed,
/// with nothing held to keep it in place, and may be handed to code that
/// is not .NET. One deriving from this gives memory with that property and
/// no other: native memory, or arrays the collector never moves.
/// </para>
/// <para>
/// It is called from several threads at once, by as many contexts, and
/// never on a computation path: when a library is made, on a program
/// unit's first call, and when a deeper copy of the arena opens.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract unsafe class FortranHeap
{
    /// <summary>
    /// Gets the heap of native memory, which is what a context takes its
    /// memory from unless its host gives another. What is taken from it is
    /// given back the moment it is freed, and is kept until the process
    /// ends if it never is.
    /// </summary>
    public static FortranHeap Native { get; } = new NativeHeap();

    /// <summary>Takes a block.</summary>
    /// <param name="bytes">The bytes it is to have, more than none.</param>
    /// <param name="alignment">What its address is to be a multiple of: a power of two.</param>
    /// <param name="zeroed">Whether its bytes are to be zero; otherwise they are whatever was there.</param>
    /// <returns>The block's address, which never changes.</returns>
    /// <exception cref="System.OutOfMemoryException">There is no such block to be had.</exception>
    public abstract void* Allocate(nuint bytes, nuint alignment, bool zeroed);

    /// <summary>Gives a block back. No address into it may be used afterwards.</summary>
    /// <param name="block">An address <see cref="Allocate"/> of this heap gave, and that was not freed since.</param>
    public abstract void Free(void* block);

    /// <summary>
    /// Takes a block that knows this heap and gives itself back to it when
    /// it is disposed, for memory that lives by itself.
    /// </summary>
    /// <param name="bytes">The bytes wanted; a block of none is still a block.</param>
    /// <param name="alignment">A power of two the address is to be a multiple of.</param>
    /// <param name="zeroed">Whether the block is to be zeros.</param>
    /// <returns>The block, the caller's to dispose.</returns>
    public FortranHeapBlock Rent(long bytes, int alignment = 16, bool zeroed = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two.");
        }

        var address = (byte*)Allocate((nuint)Math.Max(bytes, 1), (nuint)alignment, zeroed);
        return new FortranHeapBlock(this, address, bytes);
    }

    private sealed class NativeHeap : FortranHeap
    {
        public override void* Allocate(nuint bytes, nuint alignment, bool zeroed)
        {
            var block = NativeMemory.AlignedAlloc(bytes, alignment);
            if (zeroed)
            {
                NativeMemory.Clear(block, bytes);
            }

            return block;
        }

        public override void Free(void* block) => NativeMemory.AlignedFree(block);
    }
}
