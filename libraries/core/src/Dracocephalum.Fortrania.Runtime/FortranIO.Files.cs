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

/// <content>
/// How a file is opened, asked for and deleted as its treatment says, and
/// the files held in memory that are written as well as read, of which
/// every unit on a file has the one copy.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIO
{
    // The files held in memory that units are connected to and may write,
    // and under CopyOnWrite those that were written or made and are kept
    // for whoever opens them next, by provider and identity. Read and
    // changed under the lock.
    private readonly Lock _sharedLock = new();
    private readonly Dictionary<FileKey, SharedFile> _shared = [];

    // Every file held here that has not been given back, those the table
    // no longer names among them: one deleted while a unit has it, and a
    // scratch file. Disposing the FortranIO gives back each of them.
    private readonly HashSet<SharedFile> _live = [];

    // Whether a file is there: one held here that a program made is,
    // though its provider has none; one a program deleted under
    // CopyOnWrite is not, though its provider has it; and any other is as
    // its provider says.
    internal bool Exists(IFortranFileProvider provider, in FortranFileRequest request)
    {
        // A file's identity is worked out only where something is held
        // that it could be.
        bool isAnyHeld;
        lock (_sharedLock)
        {
            isAnyHeld = _shared.Count > 0 || _hidden.Count > 0;
        }

        if (isAnyHeld && request.Name.Length > 0)
        {
            var key = new FileKey(provider, provider.Identify(in request), request.Treatment.RuleIndex);
            lock (_sharedLock)
            {
                if (_shared.ContainsKey(key))
                {
                    return true;
                }

                if (_hidden.Contains(key))
                {
                    return false;
                }
            }
        }

        return provider.Exists(in request);
    }

    // Opens a file as the request's treatment says. With nothing held in
    // memory and nothing kept from where it is, the file is the
    // provider's own, handed to the unit with nothing put around it.
    private FortranFile Open(IFortranFileProvider provider, in FortranFileRequest request, out Holding holding)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var treatment = request.Treatment;
        holding = Holding.Plain;
        if (treatment.Access == FortranFileAccess.CopyOnWrite)
        {
            holding = Holding.Shared;
            return OpenPrivately(provider, in request);
        }

        var isThere = request.Status is FortranFileStatus.Old or FortranFileStatus.Unknown && provider.Exists(in request);
        if (treatment.Access == FortranFileAccess.Read)
        {
            // Only a file that is there is read; any other would have to
            // be made.
            if (!isThere && request.Status != FortranFileStatus.Old)
            {
                throw new UnauthorizedAccessException($"The file {request.Name} is not there, and is one of those only read.");
            }

            if (isThere)
            {
                holding = treatment.MemoryMode switch
                {
                    FortranFileMemoryMode.Snapshot => Holding.Snapshot,
                    FortranFileMemoryMode.Mapped => Holding.Mapped,
                    _ => Holding.Plain,
                };
            }

            return holding switch
            {
                Holding.Snapshot => OpenSnapshot(provider, in request),
                Holding.Mapped => OpenMapped(provider, in request),
                _ => OnlyToRead(provider.Open(in request)),
            };
        }

        if (request.Status != FortranFileStatus.Scratch && treatment.MemoryMode != FortranFileMemoryMode.None && isThere)
        {
            holding = Holding.Shared;
            return OpenShared(provider, in request);
        }

        return provider.Open(in request);
    }

    // Deletes a file as the treatment it was opened with says.
    internal void Delete(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var treatment = request.Treatment;
        if (treatment.Access == FortranFileAccess.Read)
        {
            throw new UnauthorizedAccessException($"The file {request.Name} is not deleted: it is one of those only read.");
        }

        if (treatment.Access == FortranFileAccess.CopyOnWrite)
        {
            DeletePrivately(provider, in request);
            return;
        }

        provider.Delete(in request);
    }

    // A provider that gives a file to be written where it was asked for
    // one to be read has it put inside one that says it is not.
    private static FortranFile OnlyToRead(FortranFile file) => file.CanWrite ? new ReadOnlyFile(file) : file;

    // The request for a file as it is to be read, or written, by the
    // FortranIO itself: one that is there, with nothing held and no
    // buffer.
    private static FortranFileRequest ForReading(in FortranFileRequest request) =>
        request with { Status = FortranFileStatus.Old, Treatment = Plainly(FortranFileAccess.Read, request.Treatment.ByteOrder) };

    private static FortranFileRequest ForWriting(in FortranFileRequest request) =>
        request with { Status = FortranFileStatus.Old, Treatment = Plainly(FortranFileAccess.ReadWrite, request.Treatment.ByteOrder) };

    private static FortranFileTreatment Plainly(FortranFileAccess access, FortranByteOrder order) =>
        new(FortranFileMemoryMode.None, access, FortranFileMemoryRetention.UntilClosed, BufferSize: 0, order);

    // The file to write what is held of it back to, refused where the
    // provider can give it only to be read.
    private static FortranFile OpenToWriteBack(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var file = provider.Open(ForWriting(in request));
        if (!file.CanWrite)
        {
            file.Dispose();
            throw new UnauthorizedAccessException($"The file {request.Name} may only be read where it is, and what was written to it is not written back.");
        }

        return file;
    }

    // A unit of the one copy in memory of the file, which every unit on
    // that file has, so that each reads what another wrote and it is
    // written back once.
    private SharedUnit OpenShared(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var key = new FileKey(provider, provider.Identify(in request), request.Treatment.RuleIndex);
        lock (_sharedLock)
        {
            if (!_shared.TryGetValue(key, out var file))
            {
                file = new SharedFile(this, provider, in request, key, isThere: true);
                _shared[key] = file;
                _live.Add(file);
            }

            file.Connect();
            return new SharedUnit(this, file) { ByteOrder = file.ByteOrder };
        }
    }

    // A unit is closed: what it wrote goes to where the file is, where it
    // goes there at all, and with the last unit the memory goes back,
    // unless the file is one that is kept.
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
                if (file.Disconnect() == 0 && !file.IsKept)
                {
                    if (file.Key is { } key && _shared.TryGetValue(key, out var current) && ReferenceEquals(current, file))
                    {
                        _shared.Remove(key);
                    }

                    _live.Remove(file);
                    file.Dispose();
                }
            }
        }
    }

    // A file that says it cannot be written, over one that can.
    private sealed class ReadOnlyFile(FortranFile inner) : DelegatingFortranFile(inner)
    {
        public override bool CanWrite => false;

        public override void Write(long offset, ReadOnlySpan<byte> buffer) =>
            throw new UnauthorizedAccessException("The file is one of those only read.");

        public override void Truncate(long length) =>
            throw new UnauthorizedAccessException("The file is one of those only read.");
    }

    // One file of one provider, as the provider names it.
    // Where a file is held, as it is for the rule that took it: a file two
    // rules take is held twice, and one rule holds it once for every
    // context it takes. Who has a file, of any rule, is counted under the
    // key with no rule.
    internal readonly record struct FileKey(IFortranFileProvider Provider, string Identity, int RuleIndex = -1);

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

    // A file as every unit on it has it: the file as it was when it was
    // opened, in memory of a fixed length, a snapshot or a mapping, and
    // after that whatever was written past its end, in pieces that grow.
    // A read or a write is sent to the one or the other by its position.
    // Nothing is moved to make room, so a read takes no lock, as with a
    // file kept in memory: it takes the length, then the memory, and every
    // byte below that length is where it was before the length was made
    // known.
    //
    // The memory of a fixed length is one to read until something is
    // written. A snapshot is then written where it lies. A mapping is
    // taken anew, to be written, and the one it leaves is kept while
    // another unit may be reading it; both are of the same file, so that
    // what is written through either is the file's.
    //
    // Where what is written is the file's where it is, it goes there when
    // the file is flushed and when a unit is closed, through a file of the
    // provider's opened for it: of a snapshot the megabytes that were
    // written, of a mapping what the system holds, and of both what lies
    // behind.
    //
    // Under CopyOnWrite nothing goes back. A file read with nothing held
    // in memory is read where it is until something is written, and a
    // snapshot taken of it then; a mapping is taken anew as one of the
    // program's own, where the system copies a page when it is first
    // written; and a file the program makes is in pieces alone. Such a
    // file, written or made, is kept when its last unit is closed, for
    // whoever opens it next, where that is said.
    private sealed class SharedFile : IDisposable
    {
        // A snapshot is written back a megabyte at a time, those that
        // were written.
        private const int ChunkShift = 20;
        private const int ChunkBytes = 1 << ChunkShift;

        private readonly FortranIO _io;
        private readonly IFortranFileProvider _provider;
        private readonly FortranFileRequest _request;
        private readonly bool _isPrivate;
        private readonly bool _isRetained;
        private readonly Lock _gate = new();
        private readonly SegmentedMemory _behind;

        private IFortranHeapBlock? _snapshot;
        private FixedMemory _fixed;
        private long _length;

        // The provider's file, read there while nothing is held in memory
        // and nothing has been written; none otherwise.
        private FortranFile? _source;

        // Changed under the gate.
        private int _users;
        private List<IDisposable>? _retired;
        private byte[]? _writtenChunks;
        private long _pressure;
        private bool _isLengthToSet;

        // Set under the gate; read with none by a read that finds itself
        // past the end.
        private volatile bool _isDisposed;

        // Set by a write, which may be under no lock, and looked at under
        // the gate.
        private volatile bool _isWritable;
        private volatile bool _isWritten;
        private volatile bool _isWrittenBehind;

        public SharedFile(FortranIO io, IFortranFileProvider provider, in FortranFileRequest request, FileKey? key, bool isThere)
        {
            _io = io;
            _provider = provider;
            _request = request;
            var treatment = request.Treatment;
            _isPrivate = treatment.Access == FortranFileAccess.CopyOnWrite;
            _isRetained = treatment.MemoryRetention == FortranFileMemoryRetention.UntilCleared;
            Key = key;
            ByteOrder = treatment.ByteOrder;

            // A file that is kept may be left to a finalizer, with its
            // FortranIO.
            _behind = new SegmentedMemory(io.Heap, isLeftToAFinalizer: _isPrivate);
            _fixed = FixedMemory.None;
            if (!isThere)
            {
                // Made by the program, and in pieces alone.
                _isWritable = true;
                IsMade = true;
            }
            else if (treatment.MemoryMode == FortranFileMemoryMode.Snapshot)
            {
                TakeSnapshot();
            }
            else if (treatment.MemoryMode == FortranFileMemoryMode.Mapped)
            {
                _fixed = Map(provider, in request, MemoryMappedFileAccess.Read);
            }
            else
            {
                // The provider's own, which is read at any position by
                // several threads at once; one that takes bytes in order
                // has no position, and is read to its end now.
                var source = provider.Open(ForReading(in request));
                if (source.CanSeek)
                {
                    _source = source;
                }
                else
                {
                    using (source)
                    {
                        TakeSnapshot(source);
                    }
                }
            }

            _length = _fixed.Length;
        }

        ~SharedFile()
        {
            // The collector's thread has nobody to tell, and an exception
            // it does not catch ends the process: a heap that refuses a
            // block here leaves that block where it is.
            try
            {
                FreeMemory();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        public FileKey? Key { get; }

        public FortranByteOrder ByteOrder { get; }

        public IFortranFileProvider Provider => _provider;

        public string Name => _request.Name;

        public int RuleIndex => _request.Treatment.RuleIndex;

        // What is held of it: nothing of a file the program made, which
        // is in pieces alone.
        public FortranFileMemoryMode MemoryMode => IsMade ? FortranFileMemoryMode.None : _request.Treatment.MemoryMode;

        public FortranFileAccess Access => _request.Treatment.Access;

        // What a program did that is held here alone, which is so only of
        // a file kept from changes.
        public FortranFileChange Change
        {
            get
            {
                if (!_isPrivate)
                {
                    return FortranFileChange.None;
                }

                if (IsMade)
                {
                    return FortranFileChange.Made;
                }

                return _isWritable ? FortranFileChange.Written : FortranFileChange.None;
            }
        }

        // Whether the program made the file, where nothing is made where
        // the file would be; and whether the file is kept when no unit is
        // connected to it, which is so of one that is nowhere but here
        // where it was said to keep such files.
        public bool IsMade { get; private set; }

        public bool IsKept => _isPrivate && _isRetained && Key is not null && (IsMade || _isWritable) && !IsDeleted;

        // Set under the FortranIO's lock, when the program deletes the
        // file while a unit still has it.
        public bool IsDeleted { get; set; }

        public long Length => Volatile.Read(ref _source) is { } source ? source.Length : Volatile.Read(ref _length);

        public int Users
        {
            get
            {
                lock (_gate)
                {
                    return _users;
                }
            }
        }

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
                if (--_users == 0)
                {
                    // Nobody is in what the file left. With one unit still
                    // connected somebody may be.
                    DisposeRetired();
                }

                return _users;
            }
        }

        public int Read(long offset, Span<byte> buffer)
        {
            if (Volatile.Read(ref _source) is { } source)
            {
                return source.Read(offset, buffer);
            }

            var length = Volatile.Read(ref _length);
            if (offset >= length)
            {
                // A file given back has no length, and is no file at an
                // end: looked at only here, so a read costs nothing more.
                return _isDisposed ? throw GivenBack() : 0;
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
                ThrowIfGivenBack();
                MakeWritable();
                if (buffer.IsEmpty && end <= _length)
                {
                    return;
                }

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
                ThrowIfGivenBack();
                if (length == Length)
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

                // The file where it is is given its length when it is
                // next written back.
                _isLengthToSet = true;
                _isWritten = true;
            }
        }

        // Writes back what was written since it was last done, where what
        // is written is the file's where it is at all.
        public void Flush()
        {
            if (_isPrivate)
            {
                return;
            }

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
                using var file = OpenToWriteBack(_provider, in _request);
                if (_snapshot is not null)
                {
                    WriteBackChunks(file, memory, Math.Min(length, memory.Length));
                }
                else
                {
                    (memory.Owner as MappedView)?.Flush();
                }

                if (_isWrittenBehind && length > memory.Length)
                {
                    _isWrittenBehind = false;
                    WriteBackBehind(file, memory.Length, length - memory.Length);
                }

                // A file that is mapped is not made shorter while it is:
                // some systems refuse it. It is when the mapping is gone.
                var there = file.Length;
                if (there < length || (there > length && _snapshot is not null))
                {
                    file.Truncate(length);
                    _isLengthToSet = false;
                }
            }
        }

        // Gives the memory back, with what was written written back where
        // it goes back. Nobody may be reading: the FortranIO calls it when
        // the last unit is closed, or when a file it kept is let go.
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
                    var length = _length;
                    var isLengthToSet = _isLengthToSet && !_isPrivate;
                    FreeMemory();
                    if (isLengthToSet)
                    {
                        using var file = OpenToWriteBack(_provider, in _request);
                        file.Truncate(length);
                    }
                }
            }

            GC.SuppressFinalize(this);
        }

        private static IOException GivenBack() =>
            new("The memory the file was held in was given back, with the FortranIO it was opened through.");

        private void ThrowIfGivenBack()
        {
            if (_isDisposed)
            {
                throw GivenBack();
            }
        }

        // Called under the gate, before the first thing is written.
        private void MakeWritable()
        {
            if (_isWritable)
            {
                return;
            }

            if (_source is { } source)
            {
                // Read where it is until now: a snapshot of it is what is
                // written from here on, and the provider's file is read no
                // more.
                TakeSnapshot();
                Volatile.Write(ref _length, _fixed.Length);
                Volatile.Write(ref _source, null);
                Retire(source);
            }
            else if (_snapshot is not null)
            {
                if (!_isPrivate)
                {
                    _writtenChunks = new byte[(_fixed.Length >> ChunkShift) + 1];
                }
            }
            else
            {
                // The same file mapped to be written: as the file's own,
                // so that what is written through it is the file's as
                // what was read through the one it takes the place of; or
                // as the program's own, where the system copies a page
                // when it is first written and the file stays as it is.
                var writable = Map(_provider, in _request, _isPrivate ? MemoryMappedFileAccess.CopyOnWrite : MemoryMappedFileAccess.ReadWrite);
                var left = _fixed.Owner;
                Volatile.Write(ref _fixed, writable);
                if (left is not null)
                {
                    Retire(left);
                }
            }

            _isWritable = true;
        }

        // Called under the gate. What the file leaves is given back at
        // once where the one unit connected is the one that writes, and
        // kept otherwise, since another may be in the middle of it.
        private void Retire(IDisposable left)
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

        // Called under the gate, or where nobody else has the file yet: of
        // the provider's file, or of one already open.
        private void TakeSnapshot(FortranFile? from = null)
        {
            long length;
            _snapshot = from is null ? _io.ReadWhole(_provider, in _request, out length) : _io.ReadWhole(from, out length);
            _fixed = new FixedMemory(_snapshot.Address, length, null);
            if (_isPrivate && !_io.Heap.IsManaged && _snapshot.Length > 0)
            {
                // Kept, and so left to a finalizer where its FortranIO is
                // dropped: the collector is told of it.
                _pressure = _snapshot.Length;
                GC.AddMemoryPressure(_pressure);
            }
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

        private void WriteBackChunks(FortranFile file, FixedMemory memory, long length)
        {
            if (_writtenChunks is not { } chunks)
            {
                return;
            }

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
                    file.Write(start, new ReadOnlySpan<byte>(memory.Address + start, count));
                }
            }
        }

        private void WriteBackBehind(FortranFile file, long start, long length)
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

                    file.Write(start + done, buffer.AsSpan(0, read));
                    done += read;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        // Gives back everything the file holds, and writes nothing. Also
        // the collector's to call, for a file kept by a FortranIO that was
        // dropped.
        private void FreeMemory()
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                Volatile.Write(ref _length, 0);
                DisposeRetired();
                _source?.Dispose();
                _source = null;
                _fixed.Owner?.Dispose();
                _snapshot?.Dispose();
                _behind.Dispose();
                if (_pressure > 0)
                {
                    GC.RemoveMemoryPressure(_pressure);
                    _pressure = 0;
                }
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
    private sealed class SharedUnit(FortranIO io, SharedFile file) : FortranFile
    {
        private int _isReleased;

        public override long Length => file.Length;

        public override bool CanWrite => true;

        public override bool HasOtherConnections => file.Users > 1;

        public override int Read(long offset, Span<byte> buffer) => file.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => file.Write(offset, buffer);

        public override void Truncate(long length) => file.Truncate(length);

        public override void Flush() => file.Flush();

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _isReleased, 1) == 0)
            {
                io.Release(file);
            }
        }
    }
}
