// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a block of memory is for, which a heap is told with every block
/// and may choose where the memory comes from by, and by which a
/// <see cref="FortranHeapContext"/> counts what it holds.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranHeapUsage
{
    /// <summary>What program units keep between calls: <see cref="StateMemory"/>.</summary>
    SavedState,

    /// <summary>The local buffers of procedures that do not keep them on the stack: the copies of a <see cref="StaticLayoutArena"/>.</summary>
    LocalBuffers,

    /// <summary>What is held of a file in memory: a file a program makes in a <see cref="MemoryFileProvider"/>, and what a <see cref="FortranIO"/> holds of a file as its rules say.</summary>
    Files,

    /// <summary>The common blocks of a program: the storage of each <see cref="FortranCommonBlock"/>.</summary>
    CommonBlocks,

    /// <summary>The working buffers of calls that need their own: the chunks of a <see cref="DynamicLayoutArena"/>.</summary>
    CallFrames,
}
