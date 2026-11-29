// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Whether a unit's records are text or the bytes of the values, which an
/// <c>OPEN</c> statement says with <c>FORM</c>. A statement that says
/// nothing asks for text with sequential access and for bytes with direct.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileForm
{
    /// <summary>Records are lines of text, written and read by a format.</summary>
    Formatted,

    /// <summary>Records are the bytes of the values, as they are in memory.</summary>
    Unformatted,
}
