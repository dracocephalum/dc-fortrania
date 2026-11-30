// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>A file laid out in pieces, <see cref="MemoryFileLayout.Segmented"/>.</content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class MemoryFileProvider
{
    // What a file holds as pieces of the heap, in the order of the bytes
    // they hold.
    //
    // A piece is never moved and never given back while the file is in
    // use, which is what lets a read go without a lock: it takes the
    // length, then the pieces, and every byte below that length is in a
    // piece that was there before the length was. What makes the file
    // longer is done under the gate, and the length is the last of it to
    // be made known.
    private sealed unsafe class SegmentedContents(FortranHeap heap) : Contents
    {
        // The first piece is of 4 KB and each after it twice the one
        // before, up to 4 MB, the eleventh; from there on all are 4 MB.
        private const int FirstShift = 12;
        private const int LargestShift = 22;
        private const int Doubled = LargestShift - FirstShift + 1;
        private const long DoubledBytes = ((1L << Doubled) - 1) << FirstShift;

        // The addresses of the pieces. One more is put after the last, and
        // a longer array takes the place of a full one; neither changes
        // what a reader that has the old array finds in it.
        private nint[] _pieces = [];

        // Changed under the gate.
        private int _pieceCount;
        private long _capacity;
        private long _length;
        private bool _isFreed;

        public override long Length => Volatile.Read(ref _length);

        public override int Read(long offset, Span<byte> buffer)
        {
            var length = Volatile.Read(ref _length);
            if (offset >= length)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, length - offset);
            var pieces = Volatile.Read(ref _pieces);

            // Mostly what is read lies in one piece, and is one copy.
            var (index, within, size) = Locate(offset);
            if (count <= size - within)
            {
                new ReadOnlySpan<byte>((byte*)pieces[index] + within, count).CopyTo(buffer);
                return count;
            }

            var done = 0;
            while (done < count)
            {
                (index, within, size) = Locate(offset + done);
                var take = (int)Math.Min(count - done, size - within);
                new ReadOnlySpan<byte>((byte*)pieces[index] + within, take).CopyTo(buffer[done..]);
                done += take;
            }

            return count;
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            var end = offset + buffer.Length;
            if (end <= Volatile.Read(ref _length))
            {
                // Within the file as it is: nothing is made, so nothing
                // has to be kept from a reader.
                Copy(buffer, offset);
                return;
            }

            lock (Gate)
            {
                ObjectDisposedException.ThrowIf(_isFreed, this);
                Reserve(end);

                // What lies between the old end and a write past it is
                // zeros, whatever a longer file once held there.
                if (offset > _length)
                {
                    Clear(_length, offset);
                }

                Copy(buffer, offset);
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
                    Clear(_length, length);
                }

                // Made shorter, the file keeps its pieces for what is
                // written next.
                Volatile.Write(ref _length, length);
            }
        }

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
                for (var index = 0; index < _pieceCount; index++)
                {
                    heap.Free((void*)_pieces[index], (nuint)SizeOf(index));
                }

                if (_capacity > 0 && !heap.IsManaged)
                {
                    GC.RemoveMemoryPressure(_capacity);
                }

                _pieceCount = 0;
                _capacity = 0;
                Volatile.Write(ref _pieces, []);
            }
        }

        // The bytes of the piece of a number, counted from none.
        private static long SizeOf(int index) => 1L << Math.Min(FirstShift + index, LargestShift);

        // Which piece a position of the file is in, how far into it, and
        // how long the piece is.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static (int Index, long Within, long Size) Locate(long position)
        {
            if (position < DoubledBytes)
            {
                var index = BitOperations.Log2((ulong)(position >> FirstShift) + 1);
                return (index, position - (((1L << index) - 1) << FirstShift), 1L << (FirstShift + index));
            }

            var beyond = position - DoubledBytes;
            var whole = beyond >> LargestShift;
            return (Doubled + (int)whole, beyond - (whole << LargestShift), 1L << LargestShift);
        }

        private void Copy(ReadOnlySpan<byte> buffer, long offset)
        {
            var pieces = Volatile.Read(ref _pieces);
            var done = 0;
            while (done < buffer.Length)
            {
                var (index, within, size) = Locate(offset + done);
                var take = (int)Math.Min(buffer.Length - done, size - within);
                buffer.Slice(done, take).CopyTo(new Span<byte>((byte*)pieces[index] + within, take));
                done += take;
            }
        }

        // Called under the gate, for a range within the pieces there are.
        private void Clear(long from, long to)
        {
            while (from < to)
            {
                var (index, within, size) = Locate(from);
                var take = Math.Min(to - from, size - within);
                NativeMemory.Clear((byte*)_pieces[index] + within, (nuint)take);
                from += take;
            }
        }

        // Called under the gate. Takes pieces until the file can hold so
        // many bytes.
        private void Reserve(long length)
        {
            while (_capacity < length)
            {
                var size = SizeOf(_pieceCount);
                var piece = (nint)heap.Allocate((nuint)size, 64, zeroed: false);
                if (_pieceCount == _pieces.Length)
                {
                    var longer = new nint[Math.Max(4, _pieces.Length * 2)];
                    _pieces.CopyTo(longer, 0);
                    longer[_pieceCount] = piece;
                    Volatile.Write(ref _pieces, longer);
                }
                else
                {
                    _pieces[_pieceCount] = piece;
                }

                _pieceCount++;
                _capacity += size;

                // A provider dropped with files in it leaves this to a
                // finalizer, and the collector, which counts only its own
                // memory, comes sooner for being told of any other.
                if (!heap.IsManaged)
                {
                    GC.AddMemoryPressure(size);
                }
            }
        }
    }
}
