// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a block of a context's memory is for, by which a
/// <see cref="FortranHeapContext"/> counts what it holds.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranHeapUse
{
    /// <summary>What program units keep between calls: <see cref="StateMemory"/>.</summary>
    SavedState,

    /// <summary>The working buffers of procedures that do not keep them on the stack: the copies of a <see cref="BufferArena"/>.</summary>
    WorkingBuffers,
}
