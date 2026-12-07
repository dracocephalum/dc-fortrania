// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where a translated procedure keeps its local buffers, what it needs
/// only while it runs: its local arrays and character variables that the
/// unit does not keep, and the places it makes values in. Its scalars are
/// on the stack whichever is chosen, and what a unit keeps, its
/// <c>SAVE</c> and <c>DATA</c>, is in none of these.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum LocalBufferPlacement
{
    /// <summary>
    /// On the stack what is small and in the context's arena what is too
    /// large for the stack, as the library was translated: more than 4,096
    /// bytes each. A library translated for one place alone keeps to
    /// that. What a context has unless it is told otherwise.
    /// </summary>
    Balanced,

    /// <summary>
    /// On the stack of the thread that calls, all of it and however
    /// large, which takes no part in the arena and needs the stack to be
    /// deep enough: a translation says how deep, with the region it
    /// reports for each project.
    /// </summary>
    Stack,

    /// <summary>In the context's arena, native memory it holds, all of it, which leaves the thread's stack the scalars alone.</summary>
    Arena,
}
