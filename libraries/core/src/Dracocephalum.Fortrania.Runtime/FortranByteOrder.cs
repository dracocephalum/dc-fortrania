// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// In which order an unformatted file holds the bytes of a number, and of
/// the counts around a record in sequence. Text has no order.
/// </summary>
/// <remarks>
/// Several places may say it for a file, and the first that says one
/// decides: the file a provider gives, <see cref="FortranFile.ByteOrder"/>;
/// <c>CONVERT=</c> on the <c>OPEN</c>; the context,
/// <see cref="FortranIOContext.ByteOrder"/>; and the shared
/// <see cref="FortranIO.ByteOrder"/>. Where none does, the file is in the
/// order of the machine that runs the program.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranByteOrder
{
    /// <summary>Not said here: whoever is asked next decides, and the machine's own order where nobody does.</summary>
    Default,

    /// <summary>The least significant byte first.</summary>
    LittleEndian,

    /// <summary>The most significant byte first.</summary>
    BigEndian,
}
