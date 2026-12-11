// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where a translated procedure keeps buffers it needs only while it
/// runs: its local arrays and character variables that the unit does not
/// keep, and the places it makes values in. A context chooses once for
/// those of a size known when translating and once for those sized as a
/// call begins. Its scalars are on the stack whichever is chosen, and what
/// a unit keeps, its <c>SAVE</c> and <c>DATA</c>, is in none of these.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum BufferPlacement
{
    /// <summary>
    /// On the stack what is small and in an arena of the context's what
    /// is not, as the library was translated: a buffer of more than 4,096
    /// bytes, and what would take a call past 4,096 bytes of the stack
    /// for its buffers in all. A library translated for one place alone
    /// keeps to that. What a context has unless it is told otherwise.
    /// </summary>
    Balanced,

    /// <summary>
    /// On the stack of the thread that calls, all of it and however
    /// large, which takes no part in the arena and needs the stack to be
    /// deep enough: a translation says how deep, with the region it
    /// reports for each project.
    /// </summary>
    Stack,

    /// <summary>In an arena of the context's, native memory it holds, all of it, which leaves the thread's stack the scalars alone.</summary>
    Arena,
}
