// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where a <see cref="DynamicLayoutArena"/> stood when a procedure was entered,
/// which the procedure gives back as it returns to let go of the frames
/// taken since.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
readonly struct FrameMark
{
    internal FrameMark(int chunk, long top)
    {
        Chunk = chunk;
        Top = top;
    }

    // Which chunk the arena was in, and how much of it was taken.
    internal int Chunk { get; }

    internal long Top { get; }
}
