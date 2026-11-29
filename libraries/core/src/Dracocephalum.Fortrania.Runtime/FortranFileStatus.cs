// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What an <c>OPEN</c> statement says of the file it names with
/// <c>STATUS</c>: whether it has to be there already.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileStatus
{
    /// <summary>The file is opened if it is there and made if it is not, which is what a statement that says nothing asks.</summary>
    Unknown,

    /// <summary>The file has to be there.</summary>
    Old,

    /// <summary>The file must not be there, and is made.</summary>
    New,

    /// <summary>The file is made, in place of one that is there.</summary>
    Replace,

    /// <summary>A file with no name, which is gone when it is closed.</summary>
    Scratch,
}
