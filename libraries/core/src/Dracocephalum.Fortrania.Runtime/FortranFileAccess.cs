// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program may do to a file, as the options of a
/// <see cref="FortranIO"/> say, <see cref="FortranIOOptions.Access"/>, or
/// a rule's. How a file is read, from where it is or from memory, is
/// another matter, which <see cref="FortranIOOptions.MemoryMode"/> says.
/// </summary>
/// <remarks>
/// FORTRAN 77 has no way for a program to say a file is only to be read,
/// so a host says it here.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileAccess
{
    /// <summary>
    /// A file is read and written, and what is written is the file's on
    /// the disk: at once where the file is read from the disk, and when
    /// the file is flushed or closed where it is held in memory.
    /// </summary>
    ReadWrite,

    /// <summary>
    /// A file is read. A <c>WRITE</c> to one fails, and so does making,
    /// replacing or deleting one, a scratch file among them.
    /// </summary>
    Read,

    /// <summary>
    /// A file is read and written, and nothing a program does reaches the
    /// disk: what it writes is in memory, a file it makes is there alone,
    /// and one it deletes is gone for the program and stays on the disk.
    /// What was written and made is kept for whoever opens it next where
    /// that is said, until the <see cref="FortranIO"/> is told to let go,
    /// <see cref="FortranFileEntryCollection.Clear"/>. The platform's own word for a
    /// file mapped so.
    /// </summary>
    CopyOnWrite,
}
