// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// Files held in memory that are only read: a snapshot, one copy for every
/// context, taken anew where the file has changed; and a file mapped. How
/// a file is read whole into memory, and mapped, for any of them.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIO
{
    // The most one read of a provider's file is asked for when a snapshot
    // is taken.
    private const int ReadAtOnce = 1 << 30;

    // What a file that takes bytes in order is first read into, made twice
    // as long whenever it is full, since it has no length to ask.
    private const long FirstInOrderBytes = 1 << 16;

    // The snapshots that are only read and that a unit is connected to or
    // that are kept, by provider and identity. Read and changed under the
    // lock.
    private readonly Lock _snapshotsLock = new();
    private readonly Dictionary<FileKey, SnapshotBlock> _snapshots = [];

    // Every snapshot that has not been given back, those out of date that
    // a unit still has among them.
    private readonly HashSet<SnapshotBlock> _liveBlocks = [];

    // A file over the snapshot of the file, which is taken where no unit
    // has one or the file has changed since.
    private MemoryRegionFile OpenSnapshot(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var key = new FileKey(provider, provider.Identify(in request), request.Treatment.RuleIndex);
        var treatment = request.Treatment;
        lock (_snapshotsLock)
        {
            // A provider with no file of the system's is asked how long
            // the file is by a file of its own, which the snapshot is then
            // read from where it is taken anew, so that the file is opened
            // once: a stream made for each OPEN is one connection. A file
            // that takes bytes in order tells nothing by which to know the
            // one there is out of date, and is read once.
            using var opened = provider is IFortranFileHandleProvider ? null : provider.Open(ForReading(in request));
            var (stamp, length) = opened is null
                ? ReadStamp((IFortranFileHandleProvider)provider, in request)
                : (default, opened.CanSeek ? opened.Length : -1);
            if (!_snapshots.TryGetValue(key, out var block) || (length >= 0 && (block.Stamp != stamp || block.Length != length)))
            {
                // One that is there and out of date stays with the units
                // that have it, and is given back when the last closes;
                // one that was only kept goes now.
                if (block is { Users: 0 })
                {
                    _liveBlocks.Remove(block);
                    block.Dispose();
                }

                long read;
                var memory = opened is null ? ReadWhole(provider, in request, out read) : ReadWhole(opened, out read);
                block = new SnapshotBlock(key, request.Name, memory, read, stamp, isCounted: !Heap.IsManaged);
                _snapshots[key] = block;
                _liveBlocks.Add(block);
            }

            block.IsRetained |= treatment.MemoryRetention == FortranFileMemoryRetention.UntilCleared;
            return UseSnapshot(block, treatment.ByteOrder);
        }
    }

    // Called under the lock of the snapshots: one more file over a
    // snapshot, counted among its units until it is disposed.
    private MemoryRegionFile UseSnapshot(SnapshotBlock block, FortranByteOrder order)
    {
        block.Users++;
        var use = new SnapshotUse(this, block.Key, block);
        var file = new MemoryRegionFile(block.Address, block.Length, canWrite: false, use) { ByteOrder = order };
        use.File = file;
        block.Files.Add(file);
        return file;
    }

    // When a file of the system's was last written and how long it is, by
    // which a snapshot that is kept is known to be out of date. It is
    // asked of a handle of its own, and the snapshot read through another
    // file: TODO.md has the file the provider gives saying its handle, by
    // which it would be opened once here too.
    private static (DateTimeOffset Stamp, long Length) ReadStamp(IFortranFileHandleProvider provider, in FortranFileRequest request)
    {
        using var handle = provider.OpenHandle(in request, FileAccess.Read);
        return (new DateTimeOffset(File.GetLastWriteTimeUtc(handle), TimeSpan.Zero), RandomAccess.GetLength(handle));
    }

    // A block of the heap the size of the file, with the file read into
    // it through a file of the provider's. The length is what was read,
    // which is the block's unless the file was made shorter meanwhile.
    private IFortranHeapBlock ReadWhole(IFortranFileProvider provider, in FortranFileRequest request, out long length)
    {
        using var file = provider.Open(ForReading(in request));
        return ReadWhole(file, out length);
    }

    // The same of a file that is open already.
    private IFortranHeapBlock ReadWhole(FortranFile file, out long length)
    {
        if (!file.CanSeek)
        {
            return ReadToEnd(file, out length);
        }

        length = file.Length;

        // A page's alignment, so that the block lies as a mapping would.
        var memory = Heap.Rent(FortranHeapUsage.Files, length, Environment.SystemPageSize);
        try
        {
            var address = memory.Address;
            long done = 0;
            while (done < length)
            {
                var read = file.Read(done, new Span<byte>(address + done, (int)Math.Min(length - done, ReadAtOnce)));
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

    // A file that takes bytes in order, read to its end: in a block made
    // twice as long whenever it is full, which may move it, since nobody
    // has it yet.
    private IFortranHeapBlock ReadToEnd(FortranFile file, out long length)
    {
        var memory = Heap.Rent(FortranHeapUsage.Files, FirstInOrderBytes, Environment.SystemPageSize);
        try
        {
            long done = 0;
            while (true)
            {
                if (done == memory.Length)
                {
                    memory.Resize(memory.Length * 2);
                }

                var read = file.Read(done, new Span<byte>(memory.Address + done, (int)Math.Min(memory.Length - done, ReadAtOnce)));
                if (read == 0)
                {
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

    private void Release(FileKey key, SnapshotBlock block, MemoryRegionFile? file)
    {
        lock (_snapshotsLock)
        {
            if (file is not null)
            {
                block.Files.Remove(file);
            }

            if (--block.Users > 0)
            {
                return;
            }

            var isCurrent = _snapshots.TryGetValue(key, out var current) && ReferenceEquals(current, block);
            if (isCurrent && block.IsRetained)
            {
                // Kept for the next OPEN, until the FortranIO is cleared.
                return;
            }

            if (isCurrent)
            {
                _snapshots.Remove(key);
            }

            _liveBlocks.Remove(block);
            block.Dispose();
        }
    }

    private static MemoryRegionFile OpenMapped(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var mapped = Map(provider, in request, MemoryMappedFileAccess.Read);
        return new MemoryRegionFile(mapped.Address, mapped.Length, canWrite: false, mapped.Owner) { ByteOrder = request.Treatment.ByteOrder };
    }

    // The file mapped into memory, the whole of it, to be read, or to be
    // read and written, or as the program's own.
    private static FixedMemory Map(IFortranFileProvider provider, in FortranFileRequest request, MemoryMappedFileAccess access)
    {
        if (provider is not IFortranFileHandleProvider handles)
        {
            throw new NotSupportedException($"The provider {provider.Name} has no file of the system's to map.");
        }

        // Shared as a file is, so that a unit connected to it with nothing
        // held, of this program or another, does not keep it from being
        // mapped.
        var handle = handles.OpenHandle(in request, access == MemoryMappedFileAccess.ReadWrite ? FileAccess.ReadWrite : FileAccess.Read);
        MemoryMappedFile? map = null;
        MemoryMappedViewAccessor? view = null;
        try
        {
            // The system maps no file that is empty.
            var length = RandomAccess.GetLength(handle);
            if (length == 0)
            {
                handle.Dispose();
                return FixedMemory.None;
            }

            map = MemoryMappedFile.CreateFromFile(handle, null, 0, access, HandleInheritability.None, leaveOpen: false);
            view = map.CreateViewAccessor(0, 0, access);
            var mapped = new MappedView(map, view);
            return new FixedMemory(mapped.Address, length, mapped);
        }
        catch
        {
            view?.Dispose();
            map?.Dispose();
            handle.Dispose();
            throw;
        }
    }

    // A file's bytes in memory, and how many units of how many contexts
    // are connected to them. The count is read and changed under the
    // lock of the snapshots.
    private sealed class SnapshotBlock : IDisposable
    {
        private readonly bool _isCounted;
        private int _isDisposed;

        public SnapshotBlock(FileKey key, string name, IFortranHeapBlock memory, long length, DateTimeOffset stamp, bool isCounted)
        {
            Key = key;
            Name = name;
            Memory = memory;
            Address = memory.Address;
            Length = length;
            Stamp = stamp;

            // One that is kept may be left to a finalizer, where its
            // FortranIO is dropped, so the collector is told of memory it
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

        public FileKey Key { get; }

        // The file's name as the program that took the snapshot gave it.
        public string Name { get; }

        public IFortranHeapBlock Memory { get; }

        // Taken once, so that a file over the snapshot does not ask the
        // block.
        public byte* Address { get; }

        // What was read of the file, which is the block's length unless
        // the file was made shorter meanwhile.
        public long Length { get; }

        // When the file was last written, as it was when the snapshot was
        // taken; none where the provider has no file of the system's.
        public DateTimeOffset Stamp { get; }

        public int Users { get; set; }

        // The files of the units over it, read and changed under the lock
        // of the snapshots, so that they can be told when it is given back
        // under them.
        public List<MemoryRegionFile> Files { get; } = [];

        // Whether the snapshot stays when no unit is connected to it,
        // which a rule or the options say.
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
    private sealed class SnapshotUse(FortranIO io, FileKey key, SnapshotBlock block) : IDisposable
    {
        public MemoryRegionFile? File { get; set; }

        public void Dispose() => io.Release(key, block, File);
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
}
