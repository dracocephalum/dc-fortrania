// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A run of bytes that grows, kept in blocks of a heap in the order of the
/// bytes they hold: read and written at any position, made longer by
/// taking another block, and never moved. It is what a file kept in memory
/// is laid out in, and what is put after memory of a fixed length, a
/// snapshot or a mapping, for a file that outgrows it.
/// </summary>
/// <remarks>
/// <para>
/// The first block is of 4 KB and each after it twice the one before, up
/// to 4 MB, the eleventh; from there on all are 4 MB. So a short run takes
/// little, a long one is never asked for more than 4 MB at once, and which
/// block a position is in is worked out from the position.
/// </para>
/// <para>
/// A block is never moved and never given back before the whole is
/// disposed, which is what lets a read go without a lock: it takes the
/// length, then the blocks, and every byte below that length is in a block
/// that was there before the length was. What makes the run longer is done
/// under a lock of its own, and the length is the last of it to be made
/// known. So one thread may read while another writes or makes the run
/// longer, and gets what was there before or after, never memory that is
/// not the run's. Two that write the same bytes at once leave whichever
/// came last, or a mix. Nobody may be reading when it is disposed.
/// </para>
/// </remarks>
internal sealed unsafe class SegmentedMemory : IDisposable
{
    private const int FirstShift = 12;
    private const int LargestShift = 22;
    private const int Doubled = LargestShift - FirstShift + 1;
    private const long DoubledBytes = ((1L << Doubled) - 1) << FirstShift;

    private readonly IFortranHeap _heap;
    private readonly bool _tellsCollector;
    private readonly Lock _growing = new();

    // The addresses of the blocks. One more is put after the last, and a
    // longer array takes the place of a full one; neither changes what a
    // reader that has the old array finds in it.
    private nint[] _addresses = [];

    // The blocks the blocks are, in the same order, which are asked their
    // address once and are otherwise only given back. Changed under the
    // lock.
    private IFortranHeapBlock[] _blocks = [];

    // Changed under the lock.
    private int _blockCount;
    private long _capacity;
    private long _length;
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="SegmentedMemory"/> class.</summary>
    /// <param name="heap">Where the blocks come from.</param>
    /// <param name="isLeftToAFinalizer">
    /// Whether whoever holds this may leave it to a finalizer to dispose.
    /// The collector is then told of what is held, where the heap's memory
    /// is not its own, so that it comes the sooner.
    /// </param>
    public SegmentedMemory(IFortranHeap heap, bool isLeftToAFinalizer = false)
    {
        _heap = heap;
        _tellsCollector = isLeftToAFinalizer && !heap.IsManaged;
    }

    /// <summary>Gets the bytes the run holds.</summary>
    public long Length => Volatile.Read(ref _length);

    /// <summary>Reads at a position.</summary>
    /// <param name="offset">Where to read.</param>
    /// <param name="buffer">Where the bytes go.</param>
    /// <returns>The bytes read, fewer than asked for at the run's end and none past it.</returns>
    public int Read(long offset, Span<byte> buffer)
    {
        var length = Volatile.Read(ref _length);
        if (offset >= length)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, length - offset);
        var blocks = Volatile.Read(ref _addresses);

        // Mostly what is read lies in one block, and is one copy.
        var (index, within, size) = Locate(offset);
        if (count <= size - within)
        {
            new ReadOnlySpan<byte>((byte*)blocks[index] + within, count).CopyTo(buffer);
            return count;
        }

        var done = 0;
        while (done < count)
        {
            (index, within, size) = Locate(offset + done);
            var take = (int)Math.Min(count - done, size - within);
            new ReadOnlySpan<byte>((byte*)blocks[index] + within, take).CopyTo(buffer[done..]);
            done += take;
        }

        return count;
    }

    /// <summary>Writes at a position, which makes the run longer where the bytes end past it. What lies between the old end and a write past it is zeros.</summary>
    /// <param name="offset">Where to write.</param>
    /// <param name="buffer">The bytes.</param>
    public void Write(long offset, ReadOnlySpan<byte> buffer)
    {
        var end = offset + buffer.Length;
        if (end <= Volatile.Read(ref _length))
        {
            // Within the run as it is: nothing is made, so nothing has to
            // be kept from a reader.
            Copy(buffer, offset);
            return;
        }

        lock (_growing)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            Reserve(end);

            // Whatever a longer run once held there.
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

    /// <summary>Makes the run so long: shorter, keeping its blocks for what is written next, or longer, with zeros.</summary>
    /// <param name="length">The bytes the run is to hold.</param>
    public void Truncate(long length)
    {
        lock (_growing)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (length > _length)
            {
                Reserve(length);
                Clear(_length, length);
            }

            Volatile.Write(ref _length, length);
        }
    }

    /// <summary>Gives every block back. Nobody may be reading.</summary>
    public void Dispose()
    {
        lock (_growing)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            Volatile.Write(ref _length, 0);
            for (var index = 0; index < _blockCount; index++)
            {
                _blocks[index].Dispose();
            }

            if (_capacity > 0 && _tellsCollector)
            {
                GC.RemoveMemoryPressure(_capacity);
            }

            _blockCount = 0;
            _capacity = 0;
            _blocks = [];
            Volatile.Write(ref _addresses, []);
        }
    }

    // The bytes of the block of a number, counted from none.
    private static long GetBlockSize(int index) => 1L << Math.Min(FirstShift + index, LargestShift);

    // Which block a position is in, how far into it, and how long the
    // block is.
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
        var blocks = Volatile.Read(ref _addresses);
        var done = 0;
        while (done < buffer.Length)
        {
            var (index, within, size) = Locate(offset + done);
            var take = (int)Math.Min(buffer.Length - done, size - within);
            buffer.Slice(done, take).CopyTo(new Span<byte>((byte*)blocks[index] + within, take));
            done += take;
        }
    }

    // Called under the lock, for a range within the blocks there are.
    private void Clear(long from, long to)
    {
        while (from < to)
        {
            var (index, within, size) = Locate(from);
            var take = Math.Min(to - from, size - within);
            NativeMemory.Clear((byte*)_addresses[index] + within, (nuint)take);
            from += take;
        }
    }

    // Called under the lock. Takes blocks until the run can hold so many
    // bytes.
    private void Reserve(long length)
    {
        while (_capacity < length)
        {
            var size = GetBlockSize(_blockCount);
            var block = _heap.Rent(FortranHeapUsage.Files, size, alignment: 64, zeroed: false);
            var address = (nint)block.Address;
            if (_blockCount == _addresses.Length)
            {
                var longer = new nint[Math.Max(4, _addresses.Length * 2)];
                _addresses.CopyTo(longer, 0);
                longer[_blockCount] = address;
                Array.Resize(ref _blocks, longer.Length);
                Volatile.Write(ref _addresses, longer);
            }
            else
            {
                _addresses[_blockCount] = address;
            }

            _blocks[_blockCount] = block;
            _blockCount++;
            _capacity += size;
            if (_tellsCollector)
            {
                GC.AddMemoryPressure(size);
            }
        }
    }
}
