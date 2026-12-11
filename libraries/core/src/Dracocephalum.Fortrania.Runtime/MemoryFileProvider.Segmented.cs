// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>A file laid out in blocks, <see cref="MemoryFileLayout.Segmented"/>.</content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class MemoryFileProvider
{
    // What a file holds as blocks of the heap: a SegmentedMemory, which
    // has how it is read without a lock while it grows. A file dropped
    // with its provider is left to a finalizer, so the collector is told
    // of what it holds.
    private sealed class SegmentedContents(IFortranHeap heap) : Contents
    {
        private readonly SegmentedMemory _memory = new(heap, isLeftToAFinalizer: true);

        public override long Length => _memory.Length;

        public override int Read(long offset, Span<byte> buffer) => _memory.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => _memory.Write(offset, buffer);

        public override void Truncate(long length) => _memory.Truncate(length);

        protected override void Free() => _memory.Dispose();
    }
}
