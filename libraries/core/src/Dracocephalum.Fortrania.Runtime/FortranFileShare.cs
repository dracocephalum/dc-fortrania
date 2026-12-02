// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Who else may have a file while a unit has it, as the options of a
/// <see cref="FortranIO"/> say, <see cref="FortranIOOptions.Share"/>, or a
/// rule's: what the platform's <c>FileShare</c> is beside its
/// <c>FileAccess</c>, as this is beside <see cref="FortranFileAccess"/>.
/// </summary>
/// <remarks>
/// It is asked of every unit connected to the file through the same
/// <see cref="FortranIO"/>, of any context, when another <c>OPEN</c> asks
/// for it, and an <c>OPEN</c> it refuses fails with 13. A file read from
/// the disk with nothing held in memory is opened so by the operating
/// system too, which holds it against other programs.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileShare
{
    /// <summary>Anyone may have the file meanwhile, to read and to write: what holds unless set.</summary>
    ReadWrite,

    /// <summary>Others may have the file only where they do not write it, and this unit has it only where nobody else writes it.</summary>
    Read,

    /// <summary>Nobody else may have the file meanwhile, and this unit has it only where nobody else does: a file connected to one unit at a time, as FORTRAN 77 has it.</summary>
    None,
}
