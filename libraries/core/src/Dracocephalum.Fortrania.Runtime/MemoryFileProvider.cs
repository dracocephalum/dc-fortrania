// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a file kept in memory, and never touches a disk: a
/// disk made of memory, on which programs make, write and delete files,
/// and the host mounts memory of its own under names. A program that
/// writes files and reads them back finds each as it left it, for as long
/// as the provider lives, and nothing is left when the provider is
/// cleared or dropped. It is for running a program without leaving files
/// behind, many instances at once without their files meeting, and faster
/// than a disk allows.
/// </summary>
/// <remarks>
/// <para>
/// A name is the file's whole identity, as it is spelled: case counts, and
/// a path is not resolved. It takes every request for a file it is asked
/// about, a scratch file's among them.
/// </para>
/// <para>
/// A file a program makes has its memory from the provider's
/// <see cref="Heap"/>, laid out as its <see cref="Layout"/> says, in
/// pieces unless that is set. It is given back when the file is deleted
/// and the last unit connected to it is closed, and never before.
/// </para>
/// <para>
/// A file the host mounts, <see cref="Mount"/>, is the host's memory, read
/// where it lies and never copied, and is the host's alone to take away,
/// <see cref="Unmount"/>: a program may read it, and may not write,
/// replace or delete it, or make another of its name. A program that is
/// to change such a file is given it under
/// <see cref="FortranFileAccess.CopyOnWrite"/>, where what it does is held
/// by the <see cref="FortranIO"/>.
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
sealed partial class MemoryFileProvider : IFortranFileProvider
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
    /// Gets how the memory of a file is laid out: in pieces, which it is
    /// unless set, or as one block.
    /// </summary>
    public MemoryFileLayout Layout { get; init; }

    /// <summary>
    /// Gets the order every file this provider gives holds the bytes of
    /// its numbers in; <see cref="FortranByteOrder.Default"/>, which it is
    /// unless set, leaves it to the <c>OPEN</c> and the context.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }

    /// <summary>
    /// Mounts memory of the host's under a name, in place of any file of
    /// that name: a file a program reads where the memory lies, and may not
    /// write, replace or delete.
    /// </summary>
    /// <param name="name">The name, as the program will give it.</param>
    /// <param name="bytes">
    /// The file's contents, which are not copied and must not change while
    /// the file is mounted or a unit has it. The same memory may be mounted
    /// with any number of providers, and read by any number of contexts at
    /// once.
    /// </param>
    public void Mount(string name, ReadOnlyMemory<byte> bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var contents = new MountedContents(bytes) { IsNamed = true };
        lock (_naming)
        {
            if (_files.Remove(name, out var replaced))
            {
                Unname(replaced);
            }

            _files[name] = contents;
        }
    }

    /// <summary>
    /// Takes away a file the host mounted. A unit connected to it keeps it
    /// until it is closed; the next <c>OPEN</c> finds no file of that name.
    /// </summary>
    /// <param name="name">The name it was mounted under.</param>
    /// <returns>Whether a file was mounted under that name; one a program made is left as it is.</returns>
    public bool Unmount(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_naming)
        {
            if (!_files.TryGetValue(name, out var contents) || contents is not MountedContents)
            {
                return false;
            }

            _files.Remove(name);
            Unname(contents);
            return true;
        }
    }

    /// <summary>Gives a copy of what a file holds now, which is for a file of no great length: <see cref="TryOpenRead"/> gives one of any length without a copy.</summary>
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

    /// <summary>Gives the names of the files there are.</summary>
    /// <returns>The names, in no order that means anything.</returns>
    public IReadOnlyList<string> GetNames()
    {
        lock (_naming)
        {
            return [.. _files.Keys];
        }
    }

    /// <summary>
    /// Gives what a file holds as a stream to read, for a host that saves
    /// it or sends it on. Nothing is copied: the stream reads the file a
    /// part at a time, whatever its length.
    /// </summary>
    /// <param name="name">The file's name.</param>
    /// <param name="stream">
    /// The stream, the caller's to dispose. It counts as a unit connected
    /// to the file, so a file deleted meanwhile keeps its memory until the
    /// stream is disposed.
    /// </param>
    /// <returns>Whether there is such a file.</returns>
    public bool TryOpenRead(string name, [NotNullWhen(true)] out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_naming)
        {
            if (_files.TryGetValue(name, out var contents))
            {
                stream = new FortranFileStream(Connect(contents));
                return true;
            }
        }

        stream = null;
        return false;
    }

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
            return Connect(NewContents());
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
                case FortranFileStatus.Replace when contents is MountedContents:
                    throw new UnauthorizedAccessException($"The file {name} is mounted by the host, and is not replaced.");
            }

            if (contents is null)
            {
                contents = NewContents();
                contents.IsNamed = true;
                _files[name] = contents;
            }
            else if (request.Status == FortranFileStatus.Replace)
            {
                // The same file made empty, as on a disk, so that a unit still
                // connected to it sees what is written from here on.
                contents.Truncate(0);
            }

            return Connect(contents);
        }
    }

    /// <inheritdoc/>
    /// <remarks>A file the host mounted is not deleted: it is the host's to take away, <see cref="Unmount"/>.</remarks>
    public void Delete(in FortranFileRequest request)
    {
        lock (_naming)
        {
            if (_files.TryGetValue(request.Name, out var contents))
            {
                if (contents is MountedContents)
                {
                    throw new UnauthorizedAccessException($"The file {request.Name} is mounted by the host, and is not deleted.");
                }

                _files.Remove(request.Name);
                Unname(contents);
            }
        }
    }

    /// <summary>
    /// Deletes every file, those the host mounted among them, and gives
    /// back the memory of each that no unit is connected to; one that a
    /// unit still has goes when that unit is closed. A provider dropped
    /// without this gives its memory back when the collector comes to it,
    /// so it is for a host that wants it back at once.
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

    private Contents NewContents() =>
        Layout == MemoryFileLayout.Contiguous ? new ContiguousContents(_heap) : new SegmentedContents(_heap);

    // A file of the contents' own kind over them, counted as a unit of
    // theirs. Each kind has a file of its own so that a read is a call to
    // a class that is sealed, and not one more through a table.
    private FortranFile Connect(Contents contents)
    {
        contents.Connect();
        return contents switch
        {
            SegmentedContents segmented => new SegmentedFile(this, segmented) { ByteOrder = ByteOrder },
            MountedContents mounted => new MountedFile(this, mounted) { ByteOrder = ByteOrder },
            _ => new ContiguousFile(this, (ContiguousContents)contents) { ByteOrder = ByteOrder },
        };
    }

    private void Release(Contents contents)
    {
        lock (_naming)
        {
            if (contents.Disconnect() == 0 && !contents.IsNamed)
            {
                contents.Dispose();
            }
        }
    }

    // What a file holds, however it is laid out. It outlives every unit
    // connected to it, and goes when its name is deleted and the last of
    // them is closed.
    private abstract class Contents : IDisposable
    {
        private int _users;

        ~Contents()
        {
            // The collector's thread has nobody to tell, and an exception
            // it does not catch ends the process: a heap that refuses a
            // block here leaves that block where it is.
            try
            {
                Free();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        // Whether the file has a name with the provider, which reads and
        // changes it under the provider's lock.
        public bool IsNamed { get; set; }

        public int Users
        {
            get
            {
                lock (Gate)
                {
                    return _users;
                }
            }
        }

        public abstract long Length { get; }

        // The file's own lock. What makes the file longer is done under
        // it, and so is a unit connected: a file that grows knows by it
        // whether anyone else can be reading, and nobody becomes one while
        // it does.
        protected Lock Gate { get; } = new();

        // Read under the gate: whether more than one unit is connected.
        protected bool IsShared => _users > 1;

        public void Connect()
        {
            lock (Gate)
            {
                _users++;
            }
        }

        public int Disconnect()
        {
            lock (Gate)
            {
                if (--_users == 0)
                {
                    OnIdle();
                }

                return _users;
            }
        }

        // A copy for the host, which is no unit and so is kept out while
        // the file grows.
        public byte[] ToArray()
        {
            lock (Gate)
            {
                var bytes = new byte[Length];
                var read = Read(0, bytes);
                return read == bytes.Length ? bytes : bytes[..read];
            }
        }

        public abstract int Read(long offset, Span<byte> buffer);

        public abstract void Write(long offset, ReadOnlySpan<byte> buffer);

        public abstract void Truncate(long length);

        // Gives the memory back. Nobody may be reading: the provider calls
        // it when no unit is connected and the name is gone, and the
        // collector comes to it when nothing refers to the file at all.
        public void Dispose()
        {
            Free();
            GC.SuppressFinalize(this);
        }

        // Called under the gate when the last unit has gone.
        protected virtual void OnIdle()
        {
        }

        protected abstract void Free();
    }

    // Memory of the host's, mounted under a name: read where it lies, and
    // never written. Nothing is given back, since nothing was taken, and
    // so it has no finalizer to run either.
    private sealed class MountedContents : Contents
    {
        private readonly ReadOnlyMemory<byte> _bytes;

        public MountedContents(ReadOnlyMemory<byte> bytes)
        {
            _bytes = bytes;
            GC.SuppressFinalize(this);
        }

        public override long Length => _bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (offset >= _bytes.Length)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, _bytes.Length - offset);
            _bytes.Span.Slice((int)offset, count).CopyTo(buffer);
            return count;
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => throw NotWritten();

        public override void Truncate(long length) => throw NotWritten();

        protected override void Free()
        {
        }

        private static UnauthorizedAccessException NotWritten() =>
            new("The file is mounted by the host, and is only read.");
    }

    // One connection to a file. Closing it lets the contents go where the
    // name is gone and no other unit has them.
    private abstract class OpenFile(MemoryFileProvider provider, Contents contents) : FortranFile
    {
        private int _isReleased;

        public override bool CanWrite => true;

        public override bool HasOtherConnections => contents.Users > 1;

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _isReleased, 1) == 0)
            {
                provider.Release(contents);
            }
        }
    }

    private sealed class SegmentedFile(MemoryFileProvider provider, SegmentedContents contents) : OpenFile(provider, contents)
    {
        public override long Length => contents.Length;

        public override int Read(long offset, Span<byte> buffer) => contents.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => contents.Write(offset, buffer);

        public override void Truncate(long length) => contents.Truncate(length);
    }

    private sealed class MountedFile(MemoryFileProvider provider, MountedContents contents) : OpenFile(provider, contents)
    {
        public override long Length => contents.Length;

        public override bool CanWrite => false;

        public override int Read(long offset, Span<byte> buffer) => contents.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => contents.Write(offset, buffer);

        public override void Truncate(long length) => contents.Truncate(length);
    }

    private sealed class ContiguousFile(MemoryFileProvider provider, ContiguousContents contents) : OpenFile(provider, contents)
    {
        public override long Length => contents.Length;

        public override int Read(long offset, Span<byte> buffer) => contents.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => contents.Write(offset, buffer);

        public override void Truncate(long length) => contents.Truncate(length);
    }
}
