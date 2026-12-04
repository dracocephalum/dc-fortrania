// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a stream the host mounted under it: one stream that
/// every unit on the name shares, or what makes a stream of its own for
/// each <c>OPEN</c>. Its files are the host's, as a file mounted on memory
/// is: a program reads and writes a stream where the stream lets it, and
/// makes, replaces and deletes none.
/// </summary>
/// <remarks>
/// <para>
/// A file is what its stream is. One that can seek is read and written at
/// any position; one that cannot, a pipe or a socket say, takes bytes in
/// the order they come, as the console does, so it is for formatted
/// records in sequence and a direct or unformatted <c>OPEN</c> of it is
/// refused. A rule that holds such a file as a snapshot reads it to its
/// end first, and a program then reads it at any position. One stream that
/// cannot seek is read once, by whoever reads first; what makes a stream
/// gives each <c>OPEN</c> one of its own.
/// </para>
/// <para>
/// Which names there are may be asked and changed from several threads at
/// once, while contexts run; a name is looked up with no lock. A name
/// unmounted is not found at the next <c>OPEN</c>, and a unit that has its
/// stream keeps it until the unit is closed. One stream shared by several
/// units is moved and read, or moved and written, under a lock of its
/// own, so that each read and write is whole; one that cannot seek has a
/// lock for reading and one for writing, so that a read that waits for
/// what a socket has not sent yet keeps no write from it. Nothing here
/// waits longer than the stream does: a host that wants a read given up
/// sets that on its stream, and the read then fails with a status.
/// </para>
/// <para>
/// A stream needs no safety of its own for several threads, then, and
/// what it asks of a host is two things. The host does not read or write
/// it itself while it is mounted, since the locks are only the units'.
/// And one that cannot seek takes a read and a write at once from two
/// threads, as a socket and a pipe do; one that keeps what both ways
/// share, a buffer for both, does not, and is not to be mounted so.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class StreamFileProvider : IFortranFileProvider, IDisposable
{
    private readonly ConcurrentDictionary<string, Mounted> _mounts = new(StringComparer.Ordinal);

    /// <summary>
    /// Mounts a stream under a name, in place of any of that name: one
    /// stream, which every unit on the name shares.
    /// </summary>
    /// <param name="name">The name, as the program will give it; case and spelling count.</param>
    /// <param name="stream">The stream, which nothing else may use while it is mounted or a unit has it.</param>
    /// <param name="leaveOpen">
    /// Whether the stream stays open when it is unmounted and its last unit
    /// is closed, or the provider is disposed; it is disposed then unless
    /// this says so, as a reader of a stream disposes it.
    /// </param>
    public void Mount(string name, Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Mount(name, new SharedStream(stream, leaveOpen));
    }

    /// <summary>
    /// Mounts what makes a stream under a name, in place of any of that
    /// name: each <c>OPEN</c> of it is given a stream of its own, which is
    /// disposed when its unit is closed.
    /// </summary>
    /// <param name="name">The name, as the program will give it; case and spelling count.</param>
    /// <param name="factory">What makes the stream, called once for each <c>OPEN</c>, on the thread of the context that opens.</param>
    public void Mount(string name, Func<Stream> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Mount(name, new StreamFactory(factory));
    }

    /// <summary>
    /// Takes away a stream the host mounted. A unit that has it keeps it
    /// until the unit is closed; the next <c>OPEN</c> finds no file of that
    /// name.
    /// </summary>
    /// <param name="name">The name it was mounted under.</param>
    /// <returns>Whether a stream was mounted under that name.</returns>
    public bool Unmount(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_mounts.TryRemove(name, out var mounted))
        {
            return false;
        }

        mounted.Unmount();
        return true;
    }

    /// <summary>
    /// Unmounts every stream, and disposes each the provider was to once no
    /// unit has it.
    /// </summary>
    public void Dispose()
    {
        foreach (var name in _mounts.Keys)
        {
            Unmount(name);
        }
    }

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request) => _mounts.ContainsKey(request.Name);

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request) => request.Name;

    /// <inheritdoc/>
    /// <remarks>
    /// Only what was mounted is opened: a file that would be made, a
    /// scratch file's among them, is refused. One that is replaced is
    /// emptied, where its stream can seek and be written, and refused
    /// otherwise.
    /// </remarks>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (!_mounts.TryGetValue(request.Name, out var mounted))
        {
            if (request.Status == FortranFileStatus.Old)
            {
                throw new FileNotFoundException($"No stream is mounted as {request.Name}.", request.Name);
            }

            throw new UnauthorizedAccessException($"No stream is mounted as {request.Name}, and a program makes none.");
        }

        if (request.Status == FortranFileStatus.New)
        {
            throw new IOException($"A stream is mounted as {request.Name}, which was to be opened as new.");
        }

        // Unmounted between the look and now, it is not there.
        var file = mounted.Open(request.Treatment.ByteOrder)
            ?? throw new FileNotFoundException($"No stream is mounted as {request.Name}.", request.Name);
        if (request.Status == FortranFileStatus.Replace)
        {
            try
            {
                if (!file.CanSeek || !file.CanWrite)
                {
                    throw new UnauthorizedAccessException($"The stream mounted as {request.Name} cannot be emptied, and is not replaced.");
                }

                file.Truncate(0);
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        return file;
    }

    /// <inheritdoc/>
    /// <remarks>A stream the host mounted is not deleted: it is the host's to take away, <see cref="Unmount"/>.</remarks>
    public void Delete(in FortranFileRequest request)
    {
        if (_mounts.ContainsKey(request.Name))
        {
            throw new UnauthorizedAccessException($"The stream mounted as {request.Name} is the host's, and is not deleted.");
        }
    }

    private void Mount(string name, Mounted mounted)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Mounted? replaced = null;
        _mounts.AddOrUpdate(
            name,
            mounted,
            (_, current) =>
            {
                replaced = current;
                return mounted;
            });
        replaced?.Unmount();
    }

    // What a name stands for.
    private abstract class Mounted
    {
        // A file over it; none where it was unmounted meanwhile.
        public abstract StreamUnit? Open(FortranByteOrder order);

        public abstract void Unmount();
    }

    // What makes a stream for each OPEN, which the unit's file owns.
    private sealed class StreamFactory(Func<Stream> factory) : Mounted
    {
        public override StreamUnit? Open(FortranByteOrder order)
        {
            var stream = factory() ?? throw new InvalidOperationException("What makes the stream gave none.");
            var shared = new SharedStream(stream, leaveOpen: false);
            var file = shared.Connect(order);
            shared.Unmount();
            return file;
        }

        public override void Unmount()
        {
        }
    }

    // One stream, and the units on it. It is disposed, where that is the
    // provider's to do, when it is unmounted and no unit has it.
    private sealed class SharedStream : Mounted
    {
        private readonly bool _leaveOpen;

        // Changed under it: the units on the stream, whether it is still
        // mounted, and whether it is gone.
        private readonly Lock _life = new();
        private int _users;
        private bool _isMounted = true;
        private bool _isGone;

        public SharedStream(Stream stream, bool leaveOpen)
        {
            Stream = stream;
            _leaveOpen = leaveOpen;
            CanSeek = stream.CanSeek;

            // One that can seek has one position, which a read or a write
            // moves; one that cannot has a way in and a way out, which are
            // two locks so that a read that waits holds no write up.
            Reading = new Lock();
            Writing = CanSeek ? Reading : new Lock();
        }

        public Stream Stream { get; }

        public bool CanSeek { get; }

        public Lock Reading { get; }

        public Lock Writing { get; }

        public override StreamUnit? Open(FortranByteOrder order) => Connect(order);

        public StreamUnit? Connect(FortranByteOrder order)
        {
            lock (_life)
            {
                if (_isGone)
                {
                    return null;
                }

                _users++;
            }

            return new StreamUnit(this) { ByteOrder = order };
        }

        public override void Unmount()
        {
            lock (_life)
            {
                _isMounted = false;
                LetGoIfIdle();
            }
        }

        public void Release()
        {
            lock (_life)
            {
                _users--;
                LetGoIfIdle();
            }
        }

        // Called under the lock of its life.
        private void LetGoIfIdle()
        {
            if (_users > 0 || _isMounted || _isGone)
            {
                return;
            }

            _isGone = true;
            if (!_leaveOpen)
            {
                Stream.Dispose();
            }
        }
    }

    // A unit's file over a stream: moved where the stream can be, and read
    // and written under the stream's locks.
    private sealed class StreamUnit(SharedStream shared) : FortranFile
    {
        private int _isReleased;

        public override long Length
        {
            get
            {
                if (!shared.CanSeek)
                {
                    // Bytes in order have no length to tell.
                    return 0;
                }

                lock (shared.Reading)
                {
                    return shared.Stream.Length;
                }
            }
        }

        public override bool CanWrite => shared.Stream.CanWrite;

        public override bool CanSeek => shared.CanSeek;

        // Every read and every write of the stream is whole under its
        // locks already.
        public override bool IsSynchronized => true;

        public override int Read(long offset, Span<byte> buffer)
        {
            lock (shared.Reading)
            {
                if (!shared.CanSeek)
                {
                    // What has come, and no more: the next line may not
                    // have been sent yet.
                    return shared.Stream.Read(buffer);
                }

                Seek(offset);
                return shared.Stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            }
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            lock (shared.Writing)
            {
                if (shared.CanSeek)
                {
                    // Past the end, the stream fills what lies between with
                    // zeros, as a file on a disk does.
                    Seek(offset);
                }

                shared.Stream.Write(buffer);
            }
        }

        public override void Truncate(long length)
        {
            if (!shared.CanSeek)
            {
                throw new NotSupportedException("A stream that takes bytes in order is never cut off.");
            }

            lock (shared.Writing)
            {
                shared.Stream.SetLength(length);
            }
        }

        public override void Flush()
        {
            lock (shared.Writing)
            {
                shared.Stream.Flush();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _isReleased, 1) == 0)
            {
                shared.Release();
            }
        }

        // Called under the stream's lock. Moves it only where it is not
        // there already, which a buffered stream writes out what it holds
        // at.
        private void Seek(long offset)
        {
            if (shared.Stream.Position != offset)
            {
                shared.Stream.Position = offset;
            }
        }
    }
}
