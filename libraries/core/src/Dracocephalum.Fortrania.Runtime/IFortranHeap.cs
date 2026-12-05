// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where memory that never moves comes from, as the runtime and a host
/// ask for it: a block at a time, each of which gives itself back. A
/// context, a <see cref="FortranIO"/> and a provider of files in memory
/// are given one, and several may be given the same.
/// </summary>
/// <remarks>
/// <para>
/// It is all the runtime asks of a heap, so one that is a host's own from
/// the ground up implements this and nothing else. <see cref="FortranHeap"/>
/// is the runtime's own, with the system's memory behind it,
/// <see cref="FortranHeap.Native"/>, and is what a heap derives from that
/// only wants to say where the bytes come from.
/// </para>
/// <para>
/// There is no call that gives a bare address back: a block is given back
/// by disposing it, once, so nothing can be freed twice, to another heap,
/// or with a length that is not its own.
/// </para>
/// <para>
/// It is called from several threads at once, by as many contexts, and
/// never on a computation path: when a library is made, on a program
/// unit's first call, when a deeper copy of the arena opens, and when a
/// file held in memory is made or made longer. One implementing this is
/// safe to call so.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranHeap
{
    /// <summary>
    /// Gets a value indicating whether the memory this heap gives is the
    /// collector's own, arrays it never moves say. Whoever leaves a block
    /// to be given back by a finalizer tells the collector of memory it
    /// does not count itself, and does not where the heap says it has.
    /// </summary>
    bool IsManaged { get; }

    /// <summary>Takes a block, which is given back by disposing it.</summary>
    /// <param name="usage">What the memory is for, by which a heap may choose where it comes from.</param>
    /// <param name="bytes">The bytes wanted; a block of none is still a block.</param>
    /// <param name="alignment">A power of two the address is to be a multiple of.</param>
    /// <param name="zeroed">Whether the block is to be zeros; otherwise it holds whatever was there.</param>
    /// <returns>The block, the caller's to dispose.</returns>
    /// <exception cref="System.OutOfMemoryException">There is no such block to be had.</exception>
    IFortranHeapBlock Rent(FortranHeapUsage usage, long bytes, int alignment = 16, bool zeroed = false);
}
