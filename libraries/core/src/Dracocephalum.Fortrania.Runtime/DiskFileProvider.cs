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
/// Told to by its <see cref="MemoryMode"/>, it has a file that is there
/// already in memory, as a snapshot of it or mapped, as one to read. It
/// keeps a snapshot for as long as a unit of any context is connected to
/// it, and gives every context that opens the file the same one.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class DiskFileProvider : IFortranFileProvider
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
    /// unit is closed, and at <see cref="FortranIOContext.Flush"/>, so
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
    /// the file mapped.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Memory is for a file that is there already and is asked for as old,
    /// or with no status: such a file is then one to read, and a
    /// <c>WRITE</c> to it fails. A file that is made, replaced or scratch
    /// is on the disk whatever this says. Which files are held so is a
    /// matter of where a provider that says it stands among the others,
    /// and of the condition it was added with, as for a buffer.
    /// </para>
    /// <para>
    /// A snapshot is read once and the file then closed, so the file may
    /// be changed or deleted on the disk while the snapshot is in use, and
    /// the next <c>OPEN</c> that finds it changed takes another. Contexts
    /// that open the file get one snapshot between them, given back when
    /// the last closes it. A file mapped is kept open, and must not be
    /// made shorter by anyone while it is: on some systems a read of a
    /// page that is no longer there stops the process.
    /// </para>
    /// </remarks>
    public DiskFileMemoryMode MemoryMode { get; init; }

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
    public bool Exists(in FortranFileRequest request) => File.Exists(request.Name);

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request)
    {
        var path = Path.GetFullPath(request.Name);
        return IgnoresCase ? path.ToUpperInvariant() : path;
    }

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            return OpenFile(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose);
        }

        if (MemoryMode != DiskFileMemoryMode.None
            && request.Status is FortranFileStatus.Old or FortranFileStatus.Unknown
            && File.Exists(request.Name))
        {
            return MemoryMode == DiskFileMemoryMode.Snapshot ? OpenSnapshot(in request) : OpenMapped(request.Name);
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
            return OpenFile(request.Name, mode, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.None);
        }
        catch (UnauthorizedAccessException) when (mode == FileMode.Open)
        {
            // A file that may only be read is still a file to read from.
            return OpenFile(request.Name, mode, FileAccess.Read, FileShare.ReadWrite, FileOptions.None);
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
    public void Delete(in FortranFileRequest request) => File.Delete(request.Name);

    // The bare handle where there is no buffer, and a buffered stream over
    // it where there is one.
    private FortranFile OpenFile(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options) =>
        _bufferSize == 0
            ? new DiskFile(File.OpenHandle(path, mode, access, share, options), canWrite: access != FileAccess.Read) { ByteOrder = ByteOrder }
            : new StreamFile(new FileStream(path, mode, access, share, _bufferSize, options)) { ByteOrder = ByteOrder };

    // A file over the snapshot of the path, which is taken where no unit
    // has one or the file has changed since.
    private MemoryRegionFile OpenSnapshot(in FortranFileRequest request)
    {
        var key = Identify(in request);
        lock (_snapshotsLock)
        {
            var stamp = File.GetLastWriteTimeUtc(request.Name);
            if (!_snapshots.TryGetValue(key, out var block) || block.Stamp != stamp || block.Length != new FileInfo(request.Name).Length)
            {
                // One that is there and out of date stays with the units
                // that have it, and is given back when the last closes.
                block = TakeSnapshot(request.Name, stamp);
                _snapshots[key] = block;
            }

            block.Users++;
            return new MemoryRegionFile(block.Address, block.Length, canWrite: false, new SnapshotUse(this, key, block)) { ByteOrder = ByteOrder };
        }
    }

    private SnapshotBlock TakeSnapshot(string path, DateTime stamp)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, FileOptions.SequentialScan);
        var length = RandomAccess.GetLength(handle);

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

            return new SnapshotBlock(memory, done, stamp);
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

            if (_snapshots.TryGetValue(key, out var current) && ReferenceEquals(current, block))
            {
                _snapshots.Remove(key);
            }

            block.Memory.Dispose();
        }
    }

    private MemoryRegionFile OpenMapped(string path)
    {
        // Shared as a file on the disk is, so that a unit connected to it
        // there, of this program or another, does not keep it from being
        // mapped.
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        MemoryMappedFile? map = null;
        MemoryMappedViewAccessor? view = null;
        try
        {
            // The system maps no file that is empty.
            var length = stream.Length;
            if (length == 0)
            {
                stream.Dispose();
                return new MemoryRegionFile(null, 0) { ByteOrder = ByteOrder };
            }

            map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
            view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            var mapped = new MappedView(map, view);
            return new MemoryRegionFile(mapped.Address, length, canWrite: false, mapped) { ByteOrder = ByteOrder };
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
    private sealed class SnapshotBlock(FortranHeapBlock memory, long length, DateTime stamp)
    {
        public FortranHeapBlock Memory { get; } = memory;

        public byte* Address => Memory.Address;

        // What was read of the file, which is the block's length unless
        // the file was made shorter meanwhile.
        public long Length { get; } = length;

        // When the file was last written, as it was when the snapshot was
        // taken.
        public DateTime Stamp { get; } = stamp;

        public int Users { get; set; }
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
