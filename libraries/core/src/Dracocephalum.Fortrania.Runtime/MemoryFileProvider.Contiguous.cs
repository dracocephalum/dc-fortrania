// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>A file laid out as one block, <see cref="MemoryFileLayout.Contiguous"/>.</content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class MemoryFileProvider
{
    // What a file holds as one block of the heap, made longer as the file
    // grows, which may move it.
    //
    // A read goes without a lock here too: it takes the length and then
    // the block, and a block that is made known was made known before any
    // length it has to hold. What keeps a reader from a block that is no
    // longer there is how the file grows. Where one unit is connected, it
    // is the one that writes, nobody else can be reading, and the block is
    // made longer where it lies or moved and the old one given back at
    // once. Where more are, a longer block is taken, the file copied into
    // it, and the old one kept, since a reader may be in the middle of it;
    // what is kept goes when only one unit is left to make the file longer
    // again, or none. A unit is connected under the gate, so that none
    // becomes one between the count being looked at and the block moved.
    //
    // A write within the file's length goes without the gate as well, and
    // is done again under it where the file was being moved meanwhile: a
    // write into a block that is being copied to a longer one may come
    // after its bytes were copied, and would be lost with the old block.
    // The file counts its moves, odd while one is under way, and a write
    // looks at the count before and after. Both sides make what they
    // wrote known to every thread before they look at the other's, the
    // mover its count before it copies and the writer its bytes before it
    // looks at the count again, without which each could miss the other.
    private sealed unsafe class ContiguousContents(FortranHeap heap) : Contents
    {
        private const long FirstBytes = 4096;
        private const int Alignment = 64;

        // The block the file is in now; none until it holds a byte.
        private FortranHeapBlock? _block;

        // Changed under the gate: the blocks the file was in before, kept
        // while a reader may still be in one, and the file's length.
        private List<FortranHeapBlock>? _retired;
        private long _length;
        private bool _isFreed;

        // How many times the file began or ended being moved while others
        // were connected: odd while it is.
        private int _moves;

        public override long Length => Volatile.Read(ref _length);

        public override int Read(long offset, Span<byte> buffer)
        {
            var length = Volatile.Read(ref _length);
            if (offset >= length)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, length - offset);
            var block = Volatile.Read(ref _block)!;
            new ReadOnlySpan<byte>(block.Address + offset, count).CopyTo(buffer);
            return count;
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            if (offset + buffer.Length <= Volatile.Read(ref _length))
            {
                var moves = Volatile.Read(ref _moves);
                if ((moves & 1) == 0)
                {
                    if (buffer.IsEmpty)
                    {
                        return;
                    }

                    buffer.CopyTo(new Span<byte>(Volatile.Read(ref _block)!.Address + offset, buffer.Length));

                    // Known to every thread before the count is looked at.
                    Interlocked.MemoryBarrier();
                    if (Volatile.Read(ref _moves) == moves)
                    {
                        return;
                    }
                }
            }

            lock (Gate)
            {
                ObjectDisposedException.ThrowIf(_isFreed, this);
                var end = offset + buffer.Length;
                if (end == 0)
                {
                    return;
                }

                Reserve(end);
                var address = _block!.Address;

                // What lies between the old end and a write past it is
                // zeros, whatever a longer file once held there.
                if (offset > _length)
                {
                    NativeMemory.Clear(address + _length, (nuint)(offset - _length));
                }

                buffer.CopyTo(new Span<byte>(address + offset, buffer.Length));
                if (end > _length)
                {
                    Volatile.Write(ref _length, end);
                }
            }
        }

        public override void Truncate(long length)
        {
            lock (Gate)
            {
                ObjectDisposedException.ThrowIf(_isFreed, this);
                if (length > _length)
                {
                    Reserve(length);
                    NativeMemory.Clear(_block!.Address + _length, (nuint)(length - _length));
                }

                // Made shorter, the file keeps its block for what is
                // written next.
                Volatile.Write(ref _length, length);
            }
        }

        // With no unit connected nobody can be in a block the file has
        // left.
        protected override void OnIdle() => FreeRetired();

        protected override void Free()
        {
            lock (Gate)
            {
                if (_isFreed)
                {
                    return;
                }

                _isFreed = true;
                Volatile.Write(ref _length, 0);
                FreeRetired();
                if (_block is not null)
                {
                    Forget(_block.Length);
                    _block.Dispose();
                }
            }
        }

        // Called under the gate. Has the file in a block that can hold so
        // many bytes.
        private void Reserve(long bytes)
        {
            var capacity = _block?.Length ?? 0;
            if (bytes <= capacity)
            {
                return;
            }

            // Twice as long each time, so that a file written a record at
            // a time is moved a number of times that grows with the
            // logarithm of its size.
            var wanted = Math.Max(bytes, Math.Max(capacity * 2, FirstBytes));
            if (_block is null)
            {
                Volatile.Write(ref _block, heap.Rent(wanted, Alignment));
                Hold(wanted);
            }
            else if (!IsShared)
            {
                // The one unit there is is the one writing, so nobody is
                // reading the block, here or in one the file has left.
                FreeRetired();
                _block.Resize(wanted);
                Hold(wanted - capacity);
            }
            else
            {
                var longer = heap.Rent(wanted, Alignment);

                // Counted, and the count known to every thread, before a
                // byte is copied.
                Interlocked.Increment(ref _moves);
                Buffer.MemoryCopy(_block.Address, longer.Address, wanted, _length);
                (_retired ??= []).Add(_block);
                Volatile.Write(ref _block, longer);
                Interlocked.Increment(ref _moves);
                Hold(wanted);
            }
        }

        // Called under the gate, when nobody can be reading a block the
        // file has left.
        private void FreeRetired()
        {
            if (_retired is null)
            {
                return;
            }

            foreach (var block in _retired)
            {
                Forget(block.Length);
                block.Dispose();
            }

            _retired = null;
        }

        // A provider dropped with files in it leaves this to a finalizer,
        // and the collector, which counts only its own memory, comes
        // sooner for being told of any other.
        private void Hold(long bytes)
        {
            if (!heap.IsManaged)
            {
                GC.AddMemoryPressure(bytes);
            }
        }

        private void Forget(long bytes)
        {
            if (bytes > 0 && !heap.IsManaged)
            {
                GC.RemoveMemoryPressure(bytes);
            }
        }
    }
}
