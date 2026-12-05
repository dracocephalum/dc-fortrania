// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A block of memory taken from an <see cref="IFortranHeap"/>: an
/// address and a length, given back to its heap when it is disposed.
/// </summary>
/// <remarks>
/// The memory stays where it is unless the block is made longer or
/// shorter, <see cref="Resize"/>, which may move it. Whoever holds a block
/// takes its address when it is rented or resized and keeps it, so a block
/// is not asked on a computation path. Disposing it a second time does
/// nothing, and may be done from any thread; what the block holds is not
/// guarded, and nobody may be reading it when it is resized or disposed.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
unsafe interface IFortranHeapBlock : IDisposable
{
    /// <summary>Gets the first byte of the block.</summary>
    byte* Address { get; }

    /// <summary>Gets the bytes in the block.</summary>
    long Length { get; }

    /// <summary>
    /// Makes the block longer or shorter. It may move: what it held is
    /// kept, as far as the new length reaches, and <see cref="Address"/>
    /// says where it is from then on. What it gained is not cleared.
    /// </summary>
    /// <param name="bytes">The bytes the block is to have.</param>
    void Resize(long bytes);
}
