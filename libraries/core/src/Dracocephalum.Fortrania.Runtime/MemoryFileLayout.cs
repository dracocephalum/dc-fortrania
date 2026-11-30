// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How the memory of a file kept in memory is laid out, as a
/// <see cref="MemoryFileProvider"/> is told by its
/// <see cref="MemoryFileProvider.Layout"/>. Where the memory comes from is
/// another matter, and the provider's
/// <see cref="MemoryFileProvider.Heap"/> says it.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum MemoryFileLayout
{
    /// <summary>
    /// In pieces, each twice the size of the one before up to four
    /// megabytes and of that size from there on. A file that grows takes
    /// another piece and copies nothing, a small file takes little, and
    /// the heap is never asked for more than four megabytes at once. A
    /// read finds the piece its bytes are in first.
    /// </summary>
    Segmented,

    /// <summary>
    /// As one block, made twice as long when the file outgrows it, which
    /// may move it and then copies the file. A read is one copy, with
    /// nothing to find first. While more than one unit is connected to a
    /// file that grows, the blocks it was in before are kept until they
    /// can be given back, so such a file may hold about twice its size for
    /// a time.
    /// </summary>
    Contiguous,
}
