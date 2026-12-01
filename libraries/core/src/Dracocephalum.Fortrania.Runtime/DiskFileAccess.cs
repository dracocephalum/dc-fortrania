// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program may do to the files of a <see cref="DiskFileProvider"/>,
/// as its <see cref="DiskFileProvider.Access"/> says. How a file is read,
/// from the disk or from memory, is another matter, and the provider's
/// <see cref="DiskFileProvider.MemoryMode"/> says it.
/// </summary>
/// <remarks>
/// FORTRAN 77 has no way for a program to say a file is only to be read,
/// so a host says it here, for the files it gives the provider.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum DiskFileAccess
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
}
