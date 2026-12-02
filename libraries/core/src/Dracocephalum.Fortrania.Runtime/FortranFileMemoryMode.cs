// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file on disk has in memory while a program reads it, as the
/// options of a <see cref="FortranIO"/> say,
/// <see cref="FortranIOOptions.MemoryMode"/>, or a rule's.
/// </summary>
/// <remarks>
/// It is what the provider holds of the file and no more: the operating
/// system keeps what it reads of any file in a cache of its own, whatever
/// this says, and a file may be given a buffer besides,
/// <see cref="FortranIOOptions.BufferSize"/>.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileMemoryMode
{
    /// <summary>Nothing: each record read or written is a call to the system, or goes through the provider's buffer where it has one.</summary>
    None,

    /// <summary>
    /// A copy of the whole file, taken when it is first opened and not
    /// changed after: what is done to the file on the disk later is not
    /// seen through it. Nothing more is read from the disk and every read
    /// takes the same time, which suits a program that uses most of a
    /// file. The file is then one to read and not to write.
    /// </summary>
    Snapshot,

    /// <summary>
    /// The file itself, mapped into memory by the operating system, which
    /// reads a page when it is first touched and shares the pages with
    /// every other program that maps the file. Opening costs nothing by
    /// the file's size, which suits a large file a program uses a part of.
    /// The file is then one to read and not to write.
    /// </summary>
    Mapped,
}
