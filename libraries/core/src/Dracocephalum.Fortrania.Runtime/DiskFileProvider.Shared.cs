// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>A file of the disk held in memory that is written as well as read.</content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class DiskFileProvider
{
    // The files held in memory that units are connected to and may write,
    // by the path that is each one's identity. Read and changed under the
    // lock.
    private readonly Lock _sharedLock = new();
    private readonly Dictionary<string, SharedFile> _shared = new(StringComparer.Ordinal);

    // A unit of the one copy in memory of the file, which every unit on
    // that file has, so that each reads what another wrote and it is
    // written back once.
    private SharedUnit OpenShared(in FortranFileRequest request)
    {
        var key = Identify(in request);
        lock (_sharedLock)
        {
            if (!_shared.TryGetValue(key, out var file))
            {
                file = new SharedFile(this, request.Name, key);
                _shared[key] = file;
            }

            file.Connect();
            return new SharedUnit(this, file) { ByteOrder = ByteOrder };
        }
    }

    // A unit is closed: what it wrote goes to the disk, and with the last
    // unit the memory goes back.
    private void Release(SharedFile file)
    {
        lock (_sharedLock)
        {
            try
            {
                file.Flush();
            }
            finally
            {
                if (file.Disconnect() == 0)
                {
                    _shared.Remove(file.Key);
                    file.Dispose();
                }
            }
        }
    }

    // A file's memory of a fixed length: where it is, how long, and what
    // keeps it there. One that is never changed, so that a reader that has
    // it has an address and a length that belong together.
    private sealed class FixedMemory(byte* address, long length, IDisposable? owner)
    {
        public static FixedMemory None { get; } = new(null, 0, null);

        public byte* Address { get; } = address;

        public long Length { get; } = length;

        public IDisposable? Owner { get; } = owner;
    }

    // A file of the disk as every unit on it has it: the file as it was
    // when it was opened, in memory of a fixed length, a snapshot or a
    // mapping, and after that whatever was written past its end, in
    // pieces that grow. A read or a write is sent to the one or the other
    // by its position. Nothing is moved to make room, so a read takes no
    // lock, as with a file kept in memory: it takes the length, then the
    // memory, and every byte below that length is where it was before the
    // length was made known.
    //
    // The memory of a fixed length is one to read until something is
    // written. A snapshot is then written where it lies. A mapping is
    // taken anew, to be written, and the one it leaves is kept while
    // another unit may be reading it; both are of the same file, so that
    // what is written through either is the file's.
    //
    // What is written goes to the disk when the file is flushed and when
    // a unit is closed: of a snapshot the megabytes that were written, of
    // a mapping what the system holds, and of both what lies behind.
    private sealed class SharedFile : IDisposable
    {
        // A snapshot is written back a megabyte at a time, those that
        // were written.
        private const int ChunkShift = 20;
        private const int ChunkBytes = 1 << ChunkShift;

        private readonly DiskFileProvider _provider;
        private readonly string _path;
        private readonly Lock _gate = new();
        private readonly SegmentedMemory _behind;
        private readonly FortranHeapBlock? _snapshot;

        private FixedMemory _fixed;
        private long _length;

        // Changed under the gate.
        private int _users;
        private List<IDisposable>? _retired;
        private byte[]? _writtenChunks;
        private bool _isLengthToSet;
        private bool _isDisposed;

        // Set by a write, which may be under no lock, and looked at under
        // the gate.
        private volatile bool _isWritable;
        private volatile bool _isWritten;
        private volatile bool _isWrittenBehind;

        public SharedFile(DiskFileProvider provider, string path, string key)
        {
            _provider = provider;
            _path = path;
            Key = key;
            _behind = new SegmentedMemory(provider._heap);
            if (provider.MemoryMode == DiskFileMemoryMode.Snapshot)
            {
                _snapshot = provider.TakeSnapshot(path, out var length);
                _fixed = new FixedMemory(_snapshot.Address, length, null);
            }
            else
            {
                _fixed = Map(path, MemoryMappedFileAccess.Read);
            }

            _length = _fixed.Length;
        }

        public string Key { get; }

        public long Length => Volatile.Read(ref _length);

        // A unit is connected under the gate, so that none becomes one
        // between the count being looked at and a mapping being left.
        public void Connect()
        {
            lock (_gate)
            {
                _users++;
            }
        }

        public int Disconnect()
        {
            lock (_gate)
            {
                // A mapping the file left stays until the last unit is
                // closed: one that is left may be in the middle of it.
                return --_users;
            }
        }

        public int Read(long offset, Span<byte> buffer)
        {
            var length = Volatile.Read(ref _length);
            if (offset >= length)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, length - offset);
            var memory = Volatile.Read(ref _fixed);

            // Mostly what is read lies in the file as it was, and is one
            // copy.
            if (offset + count <= memory.Length)
            {
                new ReadOnlySpan<byte>(memory.Address + offset, count).CopyTo(buffer);
                return count;
            }

            var done = 0;
            if (offset < memory.Length)
            {
                done = (int)(memory.Length - offset);
                new ReadOnlySpan<byte>(memory.Address + offset, done).CopyTo(buffer);
            }

            return done + _behind.Read(offset + done - memory.Length, buffer.Slice(done, count - done));
        }

        public void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            var end = offset + buffer.Length;
            if (_isWritable && end <= Volatile.Read(ref _length))
            {
                // Within the file as it is: nothing is made, so nothing
                // has to be kept from a reader.
                CopyIn(offset, buffer);
                return;
            }

            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);
                if (buffer.IsEmpty && end <= _length)
                {
                    return;
                }

                MakeWritable();

                // What lies between the old end and a write past it is
                // zeros, whatever a longer file once held there.
                if (offset > _length)
                {
                    ClearFixed(_length, offset);
                }

                CopyIn(offset, buffer);
                if (end > _length)
                {
                    Volatile.Write(ref _length, end);
                }
            }
        }

        public void Truncate(long length)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);
                if (length == _length)
                {
                    return;
                }

                MakeWritable();
                var fixedLength = _fixed.Length;
                if (length < _length)
                {
                    // A reader that has the old length may be given fewer
                    // bytes than it asked for, and never bytes that are
                    // not the file's.
                    Volatile.Write(ref _length, length);
                    _behind.Truncate(Math.Max(0, length - fixedLength));
                }
                else
                {
                    ClearFixed(_length, length);
                    _behind.Truncate(Math.Max(0, length - fixedLength));
                    Volatile.Write(ref _length, length);
                }

                // The file on the disk is given its length when it is next
                // written back.
                _isLengthToSet = true;
                _isWritten = true;
            }
        }

        // Writes to the disk what was written since it was last done.
        public void Flush()
        {
            lock (_gate)
            {
                if (!_isWritten || _isDisposed)
                {
                    return;
                }

                // Taken off first, so that a write that comes meanwhile
                // puts it on again.
                _isWritten = false;
                var length = _length;
                var memory = _fixed;
                using var handle = File.OpenHandle(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                if (_snapshot is not null)
                {
                    WriteBackChunks(handle, memory, Math.Min(length, memory.Length));
                }
                else
                {
                    (memory.Owner as MappedView)?.Flush();
                }

                if (_isWrittenBehind && length > memory.Length)
                {
                    _isWrittenBehind = false;
                    WriteBackBehind(handle, memory.Length, length - memory.Length);
                }

                // A file that is mapped is not made shorter while it is:
                // some systems refuse it. It is when the mapping is gone.
                var onDisk = RandomAccess.GetLength(handle);
                if (onDisk < length || (onDisk > length && _snapshot is not null))
                {
                    RandomAccess.SetLength(handle, length);
                    _isLengthToSet = false;
                }
            }
        }

        // Gives the memory back, with what was written on the disk. Nobody
        // may be reading: the provider calls it when the last unit is
        // closed.
        public void Dispose()
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                try
                {
                    Flush();
                }
                finally
                {
                    _isDisposed = true;
                    var length = _length;
                    Volatile.Write(ref _length, 0);
                    DisposeRetired();
                    _fixed.Owner?.Dispose();
                    _snapshot?.Dispose();
                    _behind.Dispose();
                    if (_isLengthToSet)
                    {
                        using var handle = File.OpenHandle(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                        RandomAccess.SetLength(handle, length);
                    }
                }
            }
        }

        // Called under the gate, before the first thing is written.
        private void MakeWritable()
        {
            if (_isWritable)
            {
                return;
            }

            if (_snapshot is not null)
            {
                _writtenChunks = new byte[(_fixed.Length >> ChunkShift) + 1];
            }
            else
            {
                // The same file mapped to be written. What is written
                // through it is the file's, as what was read through the
                // one it takes the place of.
                var writable = Map(_path, MemoryMappedFileAccess.ReadWrite);
                var left = _fixed.Owner;
                Volatile.Write(ref _fixed, writable);
                if (left is not null)
                {
                    if (_users <= 1)
                    {
                        left.Dispose();
                    }
                    else
                    {
                        (_retired ??= []).Add(left);
                    }
                }
            }

            _isWritable = true;
        }

        private void CopyIn(long offset, ReadOnlySpan<byte> buffer)
        {
            var memory = Volatile.Read(ref _fixed);
            var done = 0;
            if (offset < memory.Length)
            {
                done = (int)Math.Min(buffer.Length, memory.Length - offset);
                buffer[..done].CopyTo(new Span<byte>(memory.Address + offset, done));
                if (_writtenChunks is { } chunks)
                {
                    for (var chunk = offset >> ChunkShift; chunk <= (offset + done - 1) >> ChunkShift; chunk++)
                    {
                        chunks[chunk] = 1;
                    }
                }
            }

            if (done < buffer.Length)
            {
                _behind.Write(offset + done - memory.Length, buffer[done..]);
                _isWrittenBehind = true;
            }

            _isWritten = true;
        }

        // Called under the gate: zeros in the memory of a fixed length,
        // from one position to another as far as it reaches. What lies
        // behind clears itself where it is written past its end.
        private void ClearFixed(long from, long to)
        {
            var memory = _fixed;
            to = Math.Min(to, memory.Length);
            if (from >= to)
            {
                return;
            }

            NativeMemory.Clear(memory.Address + from, (nuint)(to - from));
            if (_writtenChunks is { } chunks)
            {
                for (var chunk = from >> ChunkShift; chunk <= (to - 1) >> ChunkShift; chunk++)
                {
                    chunks[chunk] = 1;
                }
            }

            _isWritten = true;
        }

        private void WriteBackChunks(Microsoft.Win32.SafeHandles.SafeFileHandle handle, FixedMemory memory, long length)
        {
            var chunks = _writtenChunks!;
            for (var chunk = 0; chunk < chunks.Length; chunk++)
            {
                if (chunks[chunk] == 0)
                {
                    continue;
                }

                chunks[chunk] = 0;
                var start = (long)chunk << ChunkShift;
                var count = (int)Math.Min(ChunkBytes, length - start);
                if (count > 0)
                {
                    RandomAccess.Write(handle, new ReadOnlySpan<byte>(memory.Address + start, count), start);
                }
            }
        }

        private void WriteBackBehind(Microsoft.Win32.SafeHandles.SafeFileHandle handle, long start, long length)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(ChunkBytes);
            try
            {
                long done = 0;
                while (done < length)
                {
                    var read = _behind.Read(done, buffer.AsSpan(0, (int)Math.Min(ChunkBytes, length - done)));
                    if (read == 0)
                    {
                        break;
                    }

                    RandomAccess.Write(handle, buffer.AsSpan(0, read), start + done);
                    done += read;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private void DisposeRetired()
        {
            if (_retired is null)
            {
                return;
            }

            foreach (var left in _retired)
            {
                left.Dispose();
            }

            _retired = null;
        }
    }

    // One connection to a file held in memory that may be written.
    private sealed class SharedUnit(DiskFileProvider provider, SharedFile file) : FortranFile
    {
        private int _isReleased;

        public override long Length => file.Length;

        public override bool CanWrite => true;

        public override int Read(long offset, Span<byte> buffer) => file.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => file.Write(offset, buffer);

        public override void Truncate(long length) => file.Truncate(length);

        public override void Flush() => file.Flush();

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _isReleased, 1) == 0)
            {
                provider.Release(file);
            }
        }
    }
}
