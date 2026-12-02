// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program did to a file that is held in memory and does not reach
/// where the file is, under <see cref="FortranFileAccess.CopyOnWrite"/>, as
/// a <see cref="FortranFileEntry"/> says.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileChange
{
    /// <summary>Nothing that is held apart from where the file is: it is read, or what is written reaches it.</summary>
    None,

    /// <summary>Written, where it was there already; what was written is held in memory alone.</summary>
    Written,

    /// <summary>Made by the program, where it was not there; it is in memory alone.</summary>
    Made,

    /// <summary>Deleted by the program; it stays where it is, and is not found again until let go.</summary>
    Deleted,
}
