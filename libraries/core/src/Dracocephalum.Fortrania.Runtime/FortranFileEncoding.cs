// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How the characters of a formatted file are held in its bytes. FORTRAN 77
/// has one way, a byte for a character, and says nothing of it; later
/// standards let an <c>OPEN</c> statement ask for another with
/// <c>ENCODING</c>, which is why a request for a file says it.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileEncoding
{
    /// <summary>A byte for a character, as the program has them in memory.</summary>
    Default,
}
