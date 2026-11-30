// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Where the bytes of a file on disk are while a program reads them, as a
/// <see cref="DiskFileProvider"/> is told by its
/// <see cref="DiskFileProvider.Store"/>.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum DiskFileStore
{
    /// <summary>On the disk: each record read or written is a call to the system, or goes through the provider's buffer where it has one.</summary>
    Disk,

    /// <summary>
    /// In a block of memory the size of the file, read from the disk once
    /// when the file is first opened. After that nothing is read from the
    /// disk and every read takes the same time, which suits a program that
    /// uses most of a file. The file is then one to read and not to write.
    /// </summary>
    Loaded,

    /// <summary>
    /// Mapped into memory by the operating system, which reads a page when
    /// it is first touched and shares the pages with every other program
    /// that maps the file. Opening costs nothing by the file's size, which
    /// suits a large file a program uses a part of. The file is then one
    /// to read and not to write.
    /// </summary>
    Mapped,
}
