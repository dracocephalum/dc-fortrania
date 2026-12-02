// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a path on disk. Unless it is given a buffer,
/// <see cref="BufferSize"/>, a file is read and written through the
/// operating system's own handle, a record at a time with nothing in
/// between, and may be open in other units and other programs at once. It
/// takes every request for a file it is asked about, and none for the
/// screen or keyboard, so it stands last among the
/// providers of a <see cref="FortranIO"/>. One may serve any number of
/// contexts on any threads.
/// </summary>
/// <remarks>
/// <para>
/// How a file is read, what a program may do to it and how long it is
/// kept in memory are three settings: <see cref="MemoryMode"/>,
/// <see cref="Access"/> and <see cref="MemoryRetention"/>. The provider's
/// own are for every file no rule takes, and <see cref="Rules"/> has
/// those for some files only, by their names or by anything a request
/// says.
/// </para>
/// <para>
/// It is one account of the disk: a file is one file however a program
/// spells its name, every unit on it of whichever context has the one copy
/// of what is held of it in memory, and it is treated as the first rule
/// said that took it when it was first opened.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class DiskFileProvider : IFortranFileProvider
{
    // The most one call to the system is asked to read of a file a
    // snapshot is taken of.
    private const int ReadAtOnce = 1 << 30;

    // Two spellings of a path that differ in case are one file where the
    // file system does not tell them apart, which is the rule on Windows
    // and macOS and the exception elsewhere.
    private static readonly bool IgnoresCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    private readonly int _bufferSize;
    private readonly FortranHeap _heap = FortranHeap.Native;

    // The snapshots that a unit is connected to, by the
    // path that is each one's identity. Read and changed under the lock.
    private readonly Lock _snapshotsLock = new();
    private readonly Dictionary<string, SnapshotBlock> _snapshots = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the bytes of the buffer each file is given; zero, which it is
    /// unless set, for none. With a buffer a file is opened as a buffered
    /// stream: several short records then cost one call to the system
    /// between them, which suits a file written in sequence, a log say.
    /// </summary>
    /// <remarks>
    /// What is written reaches the file when the buffer fills, when the
    /// unit is closed, and at <see cref="FortranIOContext.Flush()"/>, so
    /// until then no other program sees it and a program that stops
    /// without closing loses it. Each opening has a buffer of its own, so
    /// a file must not be open twice while one of the two writes it.
    /// Which files get one is a matter of where a provider with a buffer
    /// stands among the others, and of the condition it was added with.
    /// </remarks>
    public int BufferSize
    {
        get
        {
            return _bufferSize;
        }

        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _bufferSize = value;
        }
    }

    /// <summary>
    /// Gets what a file has in memory while a program reads it: nothing,
    /// which it is unless this is set, a snapshot of the whole file, or
    /// the file mapped. It says how a file is read and no more: what a
    /// program may do to the file is what <see cref="Access"/> says, and a
    /// file held in memory does what one on the disk does, only faster.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Memory is for a file that is there already and is asked for as old,
    /// or with no status. A file that is made, replaced or scratch is on
    /// the disk whatever this says. Which files are held so is a matter of
    /// where a provider that says it stands among the others, and of the
    /// condition it was added with, as for a buffer.
    /// </para>
    /// <para>
    /// Every unit on a file has the one copy of it, of whichever context,
    /// so each reads what another wrote. What is written is in memory
    /// first. It is the file's on the disk when the file is flushed,
    /// <see cref="FortranIOContext.Flush()"/> or the program's own call,
    /// and when a unit on it is closed; a program that stops before that
    /// loses it, as with a buffer. A file that grows keeps what it gains
    /// in memory besides, until its last unit is closed.
    /// </para>
    /// <para>
    /// A snapshot is read once and the file then closed, so the file may
    /// be changed on the disk while it is in use, and what is written back
    /// then takes the place of that. A file mapped is kept open, and must
    /// not be made shorter by anyone while it is: on some systems a read
    /// of a page that is no longer there stops the process. Under
    /// <see cref="FortranFileAccess.Read"/> a snapshot is one copy for every
    /// context, taken anew by the next <c>OPEN</c> that finds the file
    /// changed.
    /// </para>
    /// </remarks>
    public FortranFileMemoryMode MemoryMode { get; init; }

    /// <summary>
    /// Gets what a program may do to the provider's files: read and write
    /// them, which it may unless this is set, only read them, or read and
    /// write them with nothing reaching the disk.
    /// </summary>
    public FortranFileAccess Access { get; init; }

    /// <summary>
    /// Gets how long what is held of a file in memory is kept: until the
    /// last unit connected to it is closed, which it is unless this is
    /// set, or until the provider is told to let go, <see cref="Clear"/>.
    /// </summary>
    /// <remarks>
    /// It is for a snapshot that is only read, which then stays for the
    /// next <c>OPEN</c>, and for what a program wrote, made and deleted
    /// under <see cref="FortranFileAccess.CopyOnWrite"/>, which is otherwise
    /// gone when the file is closed. A file that is written back to the
    /// disk is let go with its last unit whatever this says, and so is a
    /// mapping, which costs nothing to take again.
    /// </remarks>
    public FortranFileMemoryRetention MemoryRetention { get; init; }

    /// <summary>
    /// Gets the rules for some of the provider's files, in the order they
    /// are asked: a file is treated as the first that takes it says, and as
    /// the provider's own properties say where none does.
    /// </summary>
    public DiskFileRuleCollection Rules { get; } = new();

    /// <summary>
    /// Gets where the memory of a snapshot comes from; the
    /// system's own, <see cref="FortranHeap.Native"/>, unless set.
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

    /// <inheritdoc/>
    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit == FortranStandardUnit.None;

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request)
    {
        if (request.Name.Length == 0)
        {
            return false;
        }

        // A file the provider keeps in memory is there, also where the
        // disk has none; and one a program deleted under CopyOnWrite is
        // not, though the disk has it.
        var key = Identify(in request);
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

        return File.Exists(request.Name);
    }

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request)
    {
        var path = Path.GetFullPath(request.Name);
        return IgnoresCase ? path.ToUpperInvariant() : path;
    }

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        var treatment = TreatmentOf(in request);
        if (treatment.Access == FortranFileAccess.CopyOnWrite)
        {
            return OpenPrivately(in request, in treatment);
        }

        var isThere = request.Status is FortranFileStatus.Old or FortranFileStatus.Unknown && File.Exists(request.Name);
        if (treatment.Access == FortranFileAccess.Read)
        {
            // Only a file that is there is read; any other would have to
            // be made.
            if (!isThere && request.Status != FortranFileStatus.Old)
            {
                throw new UnauthorizedAccessException($"The file {request.Name} is not there, and the files of this provider are only read.");
            }

            return treatment.MemoryMode switch
            {
                FortranFileMemoryMode.Snapshot when isThere => OpenSnapshot(in request, in treatment),
                FortranFileMemoryMode.Mapped when isThere => OpenMapped(request.Name, in treatment),
                _ => OpenFile(request.Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, FileOptions.None, in treatment),
            };
        }

        if (request.Status == FortranFileStatus.Scratch)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            return OpenFile(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose, in treatment);
        }

        if (treatment.MemoryMode != FortranFileMemoryMode.None && isThere)
        {
            return OpenShared(in request, in treatment);
        }

        var mode = request.Status switch
        {
            FortranFileStatus.Old => FileMode.Open,
            FortranFileStatus.New => FileMode.CreateNew,
            FortranFileStatus.Replace => FileMode.Create,
            _ => FileMode.OpenOrCreate,
        };

        try
        {
            return OpenFile(request.Name, mode, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.None, in treatment);
        }
        catch (UnauthorizedAccessException) when (mode == FileMode.Open)
        {
            // A file that may only be read is still a file to read from.
            return OpenFile(request.Name, mode, FileAccess.Read, FileShare.ReadWrite, FileOptions.None, in treatment);
        }
    }

    /// <summary>
    /// Gets the order every file this provider gives holds the bytes of
    /// its numbers in; <see cref="FortranByteOrder.Default"/>, which it is
    /// unless set, leaves it to the <c>OPEN</c> and the context. Which
    /// files are of an order is a matter of where a provider that says one
    /// stands among the others, and of the condition it was added with.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }

    /// <inheritdoc/>
    public void Delete(in FortranFileRequest request)
    {
        var treatment = TreatmentOf(in request);
        if (treatment.Access == FortranFileAccess.Read)
        {
            throw new UnauthorizedAccessException($"The file {request.Name} is not deleted: it is one of those this provider only reads.");
        }

        if (treatment.Access == FortranFileAccess.CopyOnWrite)
        {
            DeletePrivately(in request, in treatment);
            return;
        }

        File.Delete(request.Name);
    }

    // The bare handle where there is no buffer, and a buffered stream over
    // it where there is one.
    private static FortranFile OpenFile(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options, in Treatment treatment) =>
        treatment.BufferSize == 0
            ? new DiskFile(File.OpenHandle(path, mode, access, share, options), canWrite: access != FileAccess.Read) { ByteOrder = treatment.ByteOrder }
            : new StreamFile(new FileStream(path, mode, access, share, treatment.BufferSize, options)) { ByteOrder = treatment.ByteOrder };

    // How a file is treated: as the first rule says that takes the
    // request, or as the provider's own properties say.
    private Treatment TreatmentOf(in FortranFileRequest request) =>
        Rules.Find(in request) is { } rule
            ? new Treatment(rule.MemoryMode, rule.Access, rule.MemoryRetention, rule.BufferSize, rule.ByteOrder)
            : new Treatment(MemoryMode, Access, MemoryRetention, _bufferSize, ByteOrder);

    // A file over the snapshot of the path, which is taken where no unit
    // has one or the file has changed since.
    private MemoryRegionFile OpenSnapshot(in FortranFileRequest request, in Treatment treatment)
    {
        var key = Identify(in request);
        lock (_snapshotsLock)
        {
            var stamp = File.GetLastWriteTimeUtc(request.Name);
            if (!_snapshots.TryGetValue(key, out var block) || block.Stamp != stamp || block.Length != new FileInfo(request.Name).Length)
            {
                // One that is there and out of date stays with the units
                // that have it, and is given back when the last closes;
                // one that was only kept goes now.
                if (block is { Users: 0 })
                {
                    block.Dispose();
                }

                block = new SnapshotBlock(TakeSnapshot(request.Name, out var length), length, stamp, isCounted: !_heap.IsManaged);
                _snapshots[key] = block;
            }

            block.Users++;
            block.IsRetained |= treatment.Retention == FortranFileMemoryRetention.UntilCleared;
            return new MemoryRegionFile(block.Address, block.Length, canWrite: false, new SnapshotUse(this, key, block)) { ByteOrder = treatment.ByteOrder };
        }
    }

    // A block of the heap the size of the file, with the file read into
    // it. The length is what was read, which is the block's unless the
    // file was made shorter meanwhile.
    private FortranHeapBlock TakeSnapshot(string path, out long length)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, FileOptions.SequentialScan);
        length = RandomAccess.GetLength(handle);

        // A page's alignment, so that the block lies as a mapping would.
        var memory = _heap.Rent(length, Environment.SystemPageSize);
        try
        {
            var address = memory.Address;
            long done = 0;
            while (done < length)
            {
                var read = RandomAccess.Read(handle, new Span<byte>(address + done, (int)Math.Min(length - done, ReadAtOnce)), done);
                if (read == 0)
                {
                    // Made shorter by someone while it was read.
                    break;
                }

                done += read;
            }

            length = done;
            return memory;
        }
        catch
        {
            memory.Dispose();
            throw;
        }
    }

    private void Release(string key, SnapshotBlock block)
    {
        lock (_snapshotsLock)
        {
            if (--block.Users > 0)
            {
                return;
            }

            var isCurrent = _snapshots.TryGetValue(key, out var current) && ReferenceEquals(current, block);
            if (isCurrent && block.IsRetained)
            {
                // Kept for the next OPEN, until the provider is cleared.
                return;
            }

            if (isCurrent)
            {
                _snapshots.Remove(key);
            }

            block.Dispose();
        }
    }

    private static MemoryRegionFile OpenMapped(string path, in Treatment treatment)
    {
        var mapped = Map(path, MemoryMappedFileAccess.Read);
        return new MemoryRegionFile(mapped.Address, mapped.Length, canWrite: false, mapped.Owner) { ByteOrder = treatment.ByteOrder };
    }

    // The file mapped into memory, the whole of it, to be read or to be
    // read and written.
    private static FixedMemory Map(string path, MemoryMappedFileAccess access)
    {
        // Shared as a file on the disk is, so that a unit connected to it
        // there, of this program or another, does not keep it from being
        // mapped.
        var stream = new FileStream(path, FileMode.Open, access == MemoryMappedFileAccess.ReadWrite ? FileAccess.ReadWrite : FileAccess.Read, FileShare.ReadWrite);
        MemoryMappedFile? map = null;
        MemoryMappedViewAccessor? view = null;
        try
        {
            // The system maps no file that is empty.
            var length = stream.Length;
            if (length == 0)
            {
                stream.Dispose();
                return FixedMemory.None;
            }

            map = MemoryMappedFile.CreateFromFile(stream, null, 0, access, HandleInheritability.None, leaveOpen: false);
            view = map.CreateViewAccessor(0, 0, access);
            var mapped = new MappedView(map, view);
            return new FixedMemory(mapped.Address, length, mapped);
        }
        catch
        {
            view?.Dispose();
            map?.Dispose();
            stream.Dispose();
            throw;
        }
    }

    // A file's bytes in memory, and how many units of how many contexts
    // are connected to them. The count is read and changed under the
    // provider's lock.
    // How one file is treated, as a rule or the provider's own properties
    // said when it was opened.
    private readonly record struct Treatment(
        FortranFileMemoryMode MemoryMode,
        FortranFileAccess Access,
        FortranFileMemoryRetention Retention,
        int BufferSize,
        FortranByteOrder ByteOrder);

    private sealed class SnapshotBlock : IDisposable
    {
        private readonly bool _isCounted;
        private int _isDisposed;

        public SnapshotBlock(FortranHeapBlock memory, long length, DateTime stamp, bool isCounted)
        {
            Memory = memory;
            Length = length;
            Stamp = stamp;

            // One that is kept may be left to a finalizer, where its
            // provider is dropped, so the collector is told of memory it
            // does not count itself.
            _isCounted = isCounted && memory.Length > 0;
            if (_isCounted)
            {
                GC.AddMemoryPressure(memory.Length);
            }
        }

        ~SnapshotBlock()
        {
            // The collector's thread has nobody to tell, and an exception
            // it does not catch ends the process.
            try
            {
                Free();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        public FortranHeapBlock Memory { get; }

        public byte* Address => Memory.Address;

        // What was read of the file, which is the block's length unless
        // the file was made shorter meanwhile.
        public long Length { get; }

        // When the file was last written, as it was when the snapshot was
        // taken.
        public DateTime Stamp { get; }

        public int Users { get; set; }

        // Whether the snapshot stays when no unit is connected to it,
        // which a rule or the provider says.
        public bool IsRetained { get; set; }

        public void Dispose()
        {
            Free();
            GC.SuppressFinalize(this);
        }

        private void Free()
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            {
                return;
            }

            var bytes = Memory.Length;
            Memory.Dispose();
            if (_isCounted)
            {
                GC.RemoveMemoryPressure(bytes);
            }
        }
    }

    // One unit's hold on a snapshot, let go when its file is disposed.
    private sealed class SnapshotUse(DiskFileProvider provider, string key, SnapshotBlock block) : IDisposable
    {
        public void Dispose() => provider.Release(key, block);
    }

    // A file mapped into memory: the mapping, the view of the whole of it,
    // and the address the view was taken at, held until disposed.
    private sealed class MappedView : IDisposable
    {
        private readonly MemoryMappedFile _map;
        private readonly MemoryMappedViewAccessor _view;

        public MappedView(MemoryMappedFile map, MemoryMappedViewAccessor view)
        {
            _map = map;
            _view = view;
            byte* start = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref start);
            Address = start + view.PointerOffset;
        }

        public byte* Address { get; }

        // Has the system write to the file what was written to the view.
        public void Flush() => _view.Flush();

        public void Dispose()
        {
            _view.SafeMemoryMappedViewHandle.ReleasePointer();
            _view.Dispose();
            _map.Dispose();
        }
    }

    private sealed class DiskFile(SafeFileHandle handle, bool canWrite) : FortranFile
    {
        public override long Length => RandomAccess.GetLength(handle);

        public override bool CanWrite => canWrite;

        public override int Read(long offset, Span<byte> buffer)
        {
            // The system may hand over fewer bytes than asked for while
            // more are still to come.
            var total = 0;
            while (total < buffer.Length)
            {
                var read = RandomAccess.Read(handle, buffer[total..], offset + total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => RandomAccess.Write(handle, buffer, offset);

        public override void Truncate(long length) => RandomAccess.SetLength(handle, length);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                handle.Dispose();
            }
        }
    }
}
