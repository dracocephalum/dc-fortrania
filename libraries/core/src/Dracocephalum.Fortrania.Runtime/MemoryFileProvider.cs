// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a file kept in memory, and never touches a disk. A
/// program that writes files and reads them back finds each as it left it,
/// for as long as the provider lives; nothing is there before the program
/// or its host puts it there, and nothing is left when the provider is
/// cleared or dropped. It is for running a program without leaving files
/// behind, many instances at once without their files meeting, and faster
/// than a disk allows.
/// </summary>
/// <remarks>
/// <para>
/// A name is the file's whole identity, as it is spelled: case counts, and
/// a path is not resolved. It takes every request for a file it is asked
/// about, a scratch file's among them, so a provider after it is asked
/// only for the screen and keyboard, which it does not give.
/// </para>
/// <para>
/// A file is pieces of memory from the provider's <see cref="Heap"/>, each
/// twice the size of the one before up to four megabytes and of that size
/// from there on. A file that grows takes another piece and copies
/// nothing, a small file takes little, and a file may be of any length.
/// A piece is given back when the file is deleted and the last unit
/// connected to it is closed, and never before.
/// </para>
/// <para>
/// One provider may serve several contexts on several threads. Which
/// files there are may be asked and changed at once. So may what one file
/// holds be read while another context writes it or makes it longer: the
/// reader gets what was there before or what is there after, and never
/// memory that is not the file's. Two that write the same bytes at once
/// leave whichever came last, or a mix of the two.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class MemoryFileProvider : IFortranFileProvider
{
    private readonly Lock _naming = new();
    private readonly FortranHeap _heap = FortranHeap.Native;

    // Read and changed under the lock.
    private readonly Dictionary<string, Contents> _files = new(StringComparer.Ordinal);

    /// <summary>Gets the number of files there are.</summary>
    public int Count
    {
        get
        {
            lock (_naming)
            {
                return _files.Count;
            }
        }
    }

    /// <summary>
    /// Gets where the memory of the files comes from; the system's own,
    /// <see cref="FortranHeap.Native"/>, unless set.
    /// </summary>
    public FortranHeap Heap
    {
        get
        {
            return _heap;
        }

        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _heap = value;
        }
    }

    /// <summary>
    /// Gets the order every file this provider gives holds the bytes of
    /// its numbers in; <see cref="FortranByteOrder.Default"/>, which it is
    /// unless set, leaves it to the <c>OPEN</c> and the context.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }

    /// <summary>Puts a file there, in place of any of the same name.</summary>
    /// <param name="name">The name, as the program will give it.</param>
    /// <param name="bytes">The file's contents, which are copied.</param>
    public void Add(string name, ReadOnlySpan<byte> bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var contents = new Contents(_heap) { IsNamed = true };
        contents.Write(0, bytes);
        lock (_naming)
        {
            if (_files.Remove(name, out var replaced))
            {
                Unname(replaced);
            }

            _files[name] = contents;
        }
    }

    /// <summary>Gives a copy of what a file holds now.</summary>
    /// <param name="name">The file's name.</param>
    /// <param name="bytes">The contents, copied; empty where there is no such file.</param>
    /// <returns>Whether there is such a file.</returns>
    public bool TryGetContents(string name, out byte[] bytes)
    {
        lock (_naming)
        {
            // Under the lock, so that the file is not deleted and given
            // back while it is copied.
            if (_files.TryGetValue(name, out var contents))
            {
                bytes = contents.ToArray();
                return true;
            }
        }

        bytes = [];
        return false;
    }

    /// <inheritdoc/>
    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit == FortranStandardUnit.None;

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request)
    {
        lock (_naming)
        {
            return _files.ContainsKey(request.Name);
        }
    }

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request) => request.Name;

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            // It has no name, so it goes when its one unit is closed.
            var scratch = new Contents(_heap) { Users = 1 };
            return new OpenFile(this, scratch) { ByteOrder = ByteOrder };
        }

        var name = request.Name;
        lock (_naming)
        {
            var exists = _files.TryGetValue(name, out var contents);
            switch (request.Status)
            {
                case FortranFileStatus.Old when !exists:
                    throw new FileNotFoundException($"There is no file {name} in memory.", name);
                case FortranFileStatus.New when exists:
                    throw new IOException($"The file {name} is in memory already.");
            }

            if (contents is null)
            {
                contents = new Contents(_heap) { IsNamed = true };
                _files[name] = contents;
            }
            else if (request.Status == FortranFileStatus.Replace)
            {
                // The same file made empty, as on a disk, so that a unit still
                // connected to it sees what is written from here on.
                contents.Truncate(0);
            }

            contents.Users++;
            return new OpenFile(this, contents) { ByteOrder = ByteOrder };
        }
    }

    /// <inheritdoc/>
    public void Delete(in FortranFileRequest request)
    {
        lock (_naming)
        {
            if (_files.Remove(request.Name, out var contents))
            {
                Unname(contents);
            }
        }
    }

    /// <summary>
    /// Deletes every file, and gives back the memory of each that no unit
    /// is connected to; one that a unit still has goes when that unit is
    /// closed. A provider dropped without this gives its memory back when
    /// the collector comes to it, so it is for a host that wants it back
    /// at once.
    /// </summary>
    public void Clear()
    {
        lock (_naming)
        {
            foreach (var contents in _files.Values)
            {
                Unname(contents);
            }

            _files.Clear();
        }
    }

    // Called under the lock. A file with no name goes with its last unit.
    private static void Unname(Contents contents)
    {
        contents.IsNamed = false;
        if (contents.Users == 0)
        {
            contents.Dispose();
        }
    }

    private void Release(Contents contents)
    {
        lock (_naming)
        {
            if (--contents.Users == 0 && !contents.IsNamed)
            {
                contents.Dispose();
            }
        }
    }

    // What a file holds: pieces of the heap, in the order of the bytes
    // they hold. It outlives every unit connected to it, and goes when its
    // name is deleted and the last of them is closed.
    //
    // A piece is never moved and never given back while the file is in
    // use, which is what lets a read go without a lock: it takes the
    // length, then the pieces, and every byte below that length is in a
    // piece that was there before the length was. What makes the file
    // longer is done under the lock, and the length is the last of it to
    // be made known.
    private sealed unsafe class Contents(FortranHeap heap) : IDisposable
    {
        // The first piece is of 4 KB and each after it twice the one
        // before, up to 4 MB, the eleventh; from there on all are 4 MB.
        private const int FirstShift = 12;
        private const int LargestShift = 22;
        private const int Doubled = LargestShift - FirstShift + 1;
        private const long DoubledBytes = ((1L << Doubled) - 1) << FirstShift;

        private readonly Lock _growing = new();

        // The addresses of the pieces. One more is put after the last, and
        // a longer array takes the place of a full one; neither changes
        // what a reader that has the old array finds in it.
        private nint[] _pieces = [];

        // Changed under the lock.
        private int _pieceCount;
        private long _capacity;
        private long _length;
        private bool _isFreed;

        // The provider's, read and changed under its lock: whether the file
        // has a name there, and how many units are connected to it.
        public bool IsNamed { get; set; }

        public int Users { get; set; }

        public long Length => Volatile.Read(ref _length);

        ~Contents() => FreePieces();

        public byte[] ToArray()
        {
            var bytes = new byte[Length];
            var read = Read(0, bytes);
            return read == bytes.Length ? bytes : bytes[..read];
        }

        public int Read(long offset, Span<byte> buffer)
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

        public void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            var end = offset + buffer.Length;
            if (end <= Volatile.Read(ref _length))
            {
                // Within the file as it is: nothing is made, so nothing
                // has to be kept from a reader.
                Copy(buffer, offset);
                return;
            }

            lock (_growing)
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

        public void Truncate(long length)
        {
            lock (_growing)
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

        // Gives every piece back. Nobody may be reading: the provider
        // calls it when no unit is connected and the name is gone, and the
        // collector comes to it when nothing refers to the file at all.
        public void Dispose()
        {
            FreePieces();
            GC.SuppressFinalize(this);
        }

        private void FreePieces()
        {
            lock (_growing)
            {
                if (_isFreed)
                {
                    return;
                }

                _isFreed = true;
                Volatile.Write(ref _length, 0);
                for (var index = 0; index < _pieceCount; index++)
                {
                    heap.Free((void*)_pieces[index]);
                }

                if (_capacity > 0)
                {
                    GC.RemoveMemoryPressure(_capacity);
                }

                _pieceCount = 0;
                _capacity = 0;
                Volatile.Write(ref _pieces, []);
            }
        }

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

        // Called under the lock, for a range within the pieces there are.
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

        // Called under the lock. Takes pieces until the file can hold so
        // many bytes.
        private void Reserve(long length)
        {
            while (_capacity < length)
            {
                var size = 1L << Math.Min(FirstShift + _pieceCount, LargestShift);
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

                // The collector counts only its own memory, and would let a
                // provider that was dropped lie with gigabytes of this.
                GC.AddMemoryPressure(size);
            }
        }
    }

    // One connection to a file. Closing it lets the contents go where the
    // name is gone and no other unit has them.
    private sealed class OpenFile(MemoryFileProvider provider, Contents contents) : FortranFile
    {
        private int _isReleased;

        public override long Length => contents.Length;

        public override bool CanWrite => true;

        public override int Read(long offset, Span<byte> buffer) => contents.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => contents.Write(offset, buffer);

        public override void Truncate(long length) => contents.Truncate(length);

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _isReleased, 1) == 0)
            {
                provider.Release(contents);
            }
        }
    }
}
