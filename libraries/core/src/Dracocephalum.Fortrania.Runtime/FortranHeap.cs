// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where the memory of contexts comes from: blocks that never move, each
/// taken and given back by itself. A context's
/// <see cref="FortranHeapContext"/> takes the blocks it carves and its large blocks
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
/// Whoever wants memory of it takes a block that gives itself back,
/// <see cref="Rent"/>, and disposes it. Taking a bare block and giving
/// one back, <see cref="Allocate"/> and <see cref="Free"/>, are what a
/// heap is derived from this to do, and are called by the runtime and by
/// nobody else: a block given back by hand can be given back twice, to
/// another heap, or with a length that is not its own. One heap is put
/// around another by deriving from <see cref="DelegatingFortranHeap"/>.
/// </para>
/// <para>
/// It is called from several threads at once, by as many contexts, and
/// never on a computation path: when a library is made, on a program
/// unit's first call, and when a deeper copy of the arena opens. One
/// deriving from this is safe to call so; what a block holds is its
/// holder's to guard. It is one row of what the design has under <i>What
/// several threads may do at once is one boundary</i>.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract unsafe class FortranHeap : IFortranHeap
{
    /// <summary>
    /// Gets the heap of native memory, which is what a context takes its
    /// memory from unless its host gives another. What is taken from it is
    /// given back the moment it is freed, and is kept until the process
    /// ends if it never is.
    /// </summary>
    public static FortranHeap Native { get; } = new NativeHeap();

    /// <summary>
    /// Gets a value indicating whether the memory this heap gives is the
    /// collector's own, arrays it never moves say, which it is not unless a
    /// heap says so.
    /// </summary>
    /// <remarks>
    /// The collector counts its own memory and no other. Whoever leaves
    /// memory to be given back by a finalizer tells the collector how much
    /// there is, so that it comes sooner, and does not where the heap says
    /// the collector has counted it already. Memory given back when its
    /// holder is disposed is told to nobody: the collector could do nothing
    /// about it, and would only run the more often. So it is the holder
    /// that tells, which knows how its memory goes back, and the heap that
    /// says whose the memory is.
    /// </remarks>
    public virtual bool IsManaged => false;

    /// <summary>Takes a block.</summary>
    /// <param name="usage">What the memory is for.</param>
    /// <param name="bytes">The bytes it is to have, more than none.</param>
    /// <param name="alignment">What its address is to be a multiple of: a power of two.</param>
    /// <param name="zeroed">Whether its bytes are to be zero; otherwise they are whatever was there.</param>
    /// <returns>The block's address, which never changes.</returns>
    /// <remarks>
    /// A block to be zero is asked of the system as zero wherever the
    /// system has such memory, and is not written over with zeros by the
    /// heap. A program unit's state is asked for so, and may be tables of
    /// hundreds of megabytes of which a run touches a few pages: memory
    /// the system gives as zero costs nothing until a page of it is
    /// touched, and memory written over is all paid for at once, in time
    /// and in what the process holds.
    /// </remarks>
    /// <exception cref="System.OutOfMemoryException">There is no such block to be had.</exception>
    protected internal abstract void* Allocate(FortranHeapUsage usage, nuint bytes, nuint alignment, bool zeroed);

    /// <summary>Gives a block back. No address into it may be used afterwards.</summary>
    /// <param name="usage">What the memory was for, as it was taken: a heap that keeps the memory of each use apart finds by it where the block goes back.</param>
    /// <param name="block">An address <see cref="Allocate"/> of this heap gave, and that was not freed since.</param>
    /// <param name="bytes">
    /// The bytes the block has, as it was taken or last made to have.
    /// Whoever holds a block knows them, and a heap is spared keeping them
    /// for every block: one that hands blocks out again sorts them by it.
    /// </param>
    protected internal abstract void Free(FortranHeapUsage usage, void* block, nuint bytes);

    /// <summary>
    /// Makes a block longer or shorter, where it lies if that can be done
    /// and otherwise by moving it: what it held is then in the block
    /// given, as far as that reaches, and the old one is given back. No
    /// address into the old block may be used afterwards.
    /// </summary>
    /// <remarks>
    /// Unless a heap says otherwise it takes a block, copies and gives the
    /// old one back, which a heap that can do better replaces.
    /// </remarks>
    /// <param name="usage">What the memory is for, as it was taken.</param>
    /// <param name="block">An address <see cref="Allocate"/> of this heap gave, and that was not freed since.</param>
    /// <param name="bytes">The bytes the block has.</param>
    /// <param name="newBytes">The bytes it is to have.</param>
    /// <param name="alignment">The alignment the block was taken with, which the block given has too.</param>
    /// <returns>The block, where it is now. What it gained is not cleared.</returns>
    protected internal virtual void* Reallocate(FortranHeapUsage usage, void* block, nuint bytes, nuint newBytes, nuint alignment)
    {
        var moved = Allocate(usage, newBytes, alignment, zeroed: false);
        NativeMemory.Copy(block, moved, Math.Min(bytes, newBytes));
        Free(usage, block, bytes);
        return moved;
    }

    /// <summary>
    /// Takes a block that knows this heap and gives itself back to it when
    /// it is disposed, for memory that lives by itself.
    /// </summary>
    /// <param name="usage">What the memory is for.</param>
    /// <param name="bytes">The bytes wanted; a block of none is still a block.</param>
    /// <param name="alignment">A power of two the address is to be a multiple of.</param>
    /// <param name="zeroed">Whether the block is to be zeros.</param>
    /// <returns>The block, the caller's to dispose.</returns>
    public FortranHeapBlock Rent(FortranHeapUsage usage, long bytes, int alignment = 16, bool zeroed = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "An alignment is a power of two.");
        }

        var address = (byte*)Allocate(usage, (nuint)Math.Max(bytes, 1), (nuint)alignment, zeroed);
        return new FortranHeapBlock(this, usage, address, bytes, alignment);
    }

    /// <inheritdoc/>
    IFortranHeapBlock IFortranHeap.Rent(FortranHeapUsage usage, long bytes, int alignment, bool zeroed) => Rent(usage, bytes, alignment, zeroed);

    // The system has memory that is zero and memory at an alignment, and
    // not both in one call. So a block is taken with room before it, zero
    // from the system where it is to be zero, and begins at the first
    // address of the alignment that leaves room for one address before it:
    // the one the system gave, which is what is given back.
    private sealed class NativeHeap : FortranHeap
    {
        protected internal override void* Allocate(FortranHeapUsage usage, nuint bytes, nuint alignment, bool zeroed)
        {
            var whole = checked(bytes + Room(alignment));
            var taken = (byte*)(zeroed ? NativeMemory.AllocZeroed(whole) : NativeMemory.Alloc(whole));
            var block = Place(taken, alignment);
            ((byte**)block)[-1] = taken;
            return block;
        }

        protected internal override void Free(FortranHeapUsage usage, void* block, nuint bytes) => NativeMemory.Free(((byte**)block)[-1]);

        protected internal override void* Reallocate(FortranHeapUsage usage, void* block, nuint bytes, nuint newBytes, nuint alignment)
        {
            var taken = ((byte**)block)[-1];
            var offset = (nuint)((byte*)block - taken);
            var moved = (byte*)NativeMemory.Realloc(taken, checked(newBytes + Room(alignment)));

            // What the block held came along as far from the start as it
            // was, which is where it stays unless the block the system
            // gave now lies otherwise to the alignment.
            var held = moved + offset;
            var place = Place(moved, alignment);
            if (place != held)
            {
                NativeMemory.Copy(held, place, Math.Min(bytes, newBytes));
            }

            ((byte**)place)[-1] = moved;
            return place;
        }

        // What a block is taken longer by: an address, and what the
        // alignment may leave unused.
        private static nuint Room(nuint alignment) => (nuint)sizeof(byte*) + alignment - 1;

        private static byte* Place(byte* taken, nuint alignment) =>
            (byte*)(((nuint)taken + (nuint)sizeof(byte*) + alignment - 1) & ~(alignment - 1));
    }
}
