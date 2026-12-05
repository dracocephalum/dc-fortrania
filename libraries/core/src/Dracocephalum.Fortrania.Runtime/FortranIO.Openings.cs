// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// What a file name stands for to one statement of one context, a
/// <see cref="Connection"/>, and who has each file a unit of any context
/// has open through the <see cref="FortranIO"/>: how many units, by which
/// an <c>OPEN</c> is refused that another unit's
/// <see cref="FortranFileShare"/> forbids; and which, kept for each
/// context, which <see cref="FileEntries"/> lists.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class FortranIO
{
    // How many units have each file, and how, by provider and identity:
    // one number for each file, changed by one atomic step at an OPEN and
    // one at a CLOSE, so that nothing is made and nobody waits. A file's
    // stays when its last unit lets go, and is taken out when a host lists
    // the files and finds it at none.
    private readonly ConcurrentDictionary<FileKey, FileUse> _uses = new();

    // Each context's connections, which only it changes, read when a host
    // lists the files. A context's goes with the context: nothing here
    // keeps one that is gone.
    private readonly ConditionalWeakTable<FortranIOContext, UnitList> _unitLists = [];

    // How a unit has its file: the provider's own file, or one held here.
    internal enum Holding
    {
        // The provider's file, with nothing held: read and written where
        // the file is, a record at a time or through a buffer.
        Plain,

        // The provider's file mapped into memory, the unit's own mapping.
        Mapped,

        // One copy in memory for every unit, written as well as read, or
        // kept from changes.
        Shared,

        // One snapshot for every unit, only read.
        Snapshot,
    }

    // What a request's name stands for here: the file a rule gives a
    // provider, or the options do, as it is to be treated. A context asks
    // once for a statement, and asks everything else of what it is given;
    // nothing, where no provider takes the file, which a context's own
    // FortranIO leaves to the shared one so. It is the context's to close,
    // whether it was opened or not.
    internal bool TryResolve(in FortranFileRequest request, [NotNullWhen(true)] out Connection? connection)
    {
        if (Resolve(in request, out var treatment) is not { } provider)
        {
            connection = null;
            return false;
        }

        connection = GetUnits(request.IO).Rent(this, provider, request with { Treatment = treatment });
        return true;
    }

    /// <inheritdoc/>
    bool IFortranIO.TryResolve(in FortranFileRequest request, [NotNullWhen(true)] out IFortranFileConnection? connection)
    {
        var isTaken = TryResolve(in request, out var own);
        connection = own;
        return isTaken;
    }

    // A context's connections: those of the FortranIO it was made with
    // are kept with the context, so that one with no FortranIO of its
    // own, which is nearly every one, looks nothing up. Those of a
    // FortranIO of its own are looked up, and nothing of that one is
    // kept by the context, which may be done with it long before it ends.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private UnitList GetUnits(FortranIOContext context) =>
        context.Connections is { } kept && ReferenceEquals(context.Shared, this) ? kept : GetUnitsCore(context);

    private UnitList GetUnitsCore(FortranIOContext context)
    {
        var units = _unitLists.GetValue(context, static _ => new UnitList());
        if (ReferenceEquals(context.Shared, this))
        {
            context.Connections = units;
        }

        return units;
    }

    // A file of a provider's, opened as a request that says its own
    // treatment asks, with the rules passed by: for what holds a file as
    // one rule does, and for tests of that.
    internal FortranFile OpenFrom(IFortranFileProvider provider, in FortranFileRequest request, out Connection connection)
    {
        connection = GetUnits(request.IO).Rent(this, provider, request);
        return connection.Open();
    }

    // Opens a connection's file, as its request's treatment says, where no
    // unit that has it already forbids it and it forbids none of them:
    // the unit is counted among those that have the file first, so that
    // two OPENs at once cannot both pass, and is taken off again where the
    // file cannot be opened. The screen and the keyboard are their
    // provider's as they are: nothing of them is held or counted.
    private FortranFile Open(Connection connection)
    {
        ref readonly var request = ref connection.Request;
        if (request.StandardUnit != FortranStandardUnit.None)
        {
            return connection.Provider.Open(in request);
        }

        Reserve(connection);
        try
        {
            var file = Open(connection.Provider, in request, out var holding);
            connection.Holding = holding;

            // Synchronized, a file that may be written is read and written
            // under its sequence, unless it sees to that itself. A scratch
            // file is no other unit's, and is counted nowhere.
            if (connection.Use?.Sequence is { } sequence && request.Treatment.Access != FortranFileAccess.Read && !file.IsSynchronized)
            {
                file = new SynchronizedFile(file, sequence);
            }

            return file;
        }
        catch
        {
            connection.Release();
            throw;
        }
    }

    private void Reserve(Connection connection)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ref readonly var request = ref connection.Request;
        var treatment = request.Treatment;
        var writes = treatment.Access == FortranFileAccess.ReadWrite;
        var key = new FileKey(connection.Provider, connection.ProviderIdentity);

        // A scratch file is no file another unit can ask for, and holds
        // nothing against another: it is counted nowhere. Nor is any file
        // where neither the options nor a rule says who else may have it:
        // every unit then lets anyone have it, and nothing is refused.
        FileUse? use = null;
        while (_isCounted && request.Status != FortranFileStatus.Scratch)
        {
            use = _uses.GetOrAdd(key, static (_, isSynchronized) => new FileUse(isSynchronized), IsSynchronized);
            var added = use.TryAdd(writes, treatment.Share);
            if (added == FileUse.Added)
            {
                break;
            }

            if (added == FileUse.Refused)
            {
                throw new UnauthorizedAccessException($"The file {request.Name} is open to another unit, and the two may not have it at once as each asks.");
            }

            // Taken out of the table by a host's listing between its being
            // found and counted on: another is the file's now, or is to be.
        }

        connection.Units.Hold(connection, key, writes, treatment.Share, use);
    }

    // Takes a file's count out of the table where no unit has the file.
    private void TryRetire(FileKey key, FileUse use)
    {
        if (use.TryRetire())
        {
            _uses.TryRemove(new KeyValuePair<FileKey, FileUse>(key, use));
        }
    }

    // How many units have one file, how many of them write it, how many
    // let others have it only to read and how many let nobody have it, in
    // one number of four sixteen-bit counts, so that an OPEN looks at all
    // four and counts itself in one exchange, and a CLOSE takes itself off
    // in one addition.
    internal sealed class FileUse(bool isSynchronized)
    {
        public const int Added = 0;
        public const int Refused = 1;
        public const int Retired = 2;

        private const long One = 1;
        private const long Writer = 1L << 16;
        private const long ForReading = 1L << 32;
        private const long ForNobody = 1L << 48;
        private const long Count = 0xFFFF;

        // What it is once taken out of the table, every bit set: no count a
        // file has, since no more than one unit short of a full count of
        // units is ever let in.
        private const long Gone = -1;

        private long _state;

        // The file's sequence, where the files are synchronized.
        public FileSequence? Sequence { get; } = isSynchronized ? new FileSequence() : null;

        // Counts a unit in, where no unit that has the file forbids it and
        // it forbids none of them.
        public int TryAdd(bool writes, FortranFileShare share)
        {
            var delta = GetDelta(writes, share);
            while (true)
            {
                var state = Volatile.Read(ref _state);
                if (state == Gone)
                {
                    return Retired;
                }

                var units = state & Count;
                var writers = (state >> 16) & Count;
                var forReading = (state >> 32) & Count;
                var forNobody = (state >> 48) & Count;
                if (forNobody > 0
                    || (share == FortranFileShare.None && units > 0)
                    || (forReading > 0 && writes)
                    || (share == FortranFileShare.Read && writers > 0))
                {
                    return Refused;
                }

                if (units == Count - 1)
                {
                    throw new IOException("The file is open to as many units as are counted.");
                }

                if (Interlocked.CompareExchange(ref _state, state + delta, state) == state)
                {
                    return Added;
                }
            }
        }

        public void Remove(bool writes, FortranFileShare share) => Interlocked.Add(ref _state, -GetDelta(writes, share));

        public bool TryRetire() => Interlocked.CompareExchange(ref _state, Gone, 0) == 0;

        private static long GetDelta(bool writes, FortranFileShare share) =>
            One
            + (writes ? Writer : 0)
            + (share == FortranFileShare.Read ? ForReading : 0)
            + (share == FortranFileShare.None ? ForNobody : 0);
    }

    // One context's connections, which only that context takes and gives
    // back, one statement at a time; a host listing the files reads those
    // that have a file under the same lock, which nobody else takes. A
    // connection given back is kept for the next statement, so that an
    // OPEN makes nothing: what a host lists is copied out under the lock,
    // and a connection used again afterwards changes nothing that was
    // listed.
    internal sealed class UnitList
    {
        // How many connections are kept for the next statements: more
        // than a program has open at once, mostly.
        private const int Kept = 16;

        // Those that have a file, read and changed under the lock.
        private readonly List<Connection> _held = [];

        // Those that wait for the next statement, which only the context
        // takes and gives back, on the thread it runs on: under no lock.
        private readonly Stack<Connection> _free = new();

        public Connection Rent(FortranIO io, IFortranFileProvider provider, in FortranFileRequest request)
        {
            var connection = _free.Count > 0 ? _free.Pop() : new Connection(this);
            connection.Begin(io, provider, in request);
            return connection;
        }

        public void Hold(Connection connection, FileKey key, bool writes, FortranFileShare share, FileUse? use)
        {
            lock (_held)
            {
                connection.Key = key;
                connection.Writes = writes;
                connection.Share = share;
                connection.Use = use;
                connection.Holding = Holding.Plain;
                connection.IsHeld = true;
                _held.Add(connection);
            }
        }

        // Whether it had the file: a connection lets go once.
        public bool Release(Connection connection)
        {
            lock (_held)
            {
                connection.IsHeld = false;
                return _held.Remove(connection);
            }
        }

        public void Return(Connection connection)
        {
            if (_free.Count < Kept)
            {
                _free.Push(connection);
            }
        }

        public void CopyTo(List<OpeningInfo> all)
        {
            lock (_held)
            {
                foreach (var connection in _held)
                {
                    all.Add(new OpeningInfo(connection.Key, connection.Request, connection.Holding));
                }
            }
        }
    }

    // What a file name stands for to one statement of one context, and
    // that context's hold on the file once it is opened: which file, as
    // it was asked for and is to be treated, what the unit may do and
    // lets others do, and where it is counted. A context is given one for
    // an OPEN or an INQUIRE, asks it whether the file is there and has it
    // opened, and closes it, or deletes the file through it, when it is
    // done; one that is closed is its list's again, for the next.
    internal sealed class Connection(UnitList units) : IFortranFileConnection
    {
        private FortranFileRequest _request;
        private string? _identity;
        private bool _isDone = true;

        public UnitList Units { get; } = units;

        // What its FortranIO says of the order of bytes, which an OPEN
        // asks last.
        public FortranByteOrder ByteOrder => IO.ByteOrder;

        public FortranIO IO { get; private set; } = null!;

        public IFortranFileProvider Provider { get; private set; } = null!;

        // The request as the statement made it, with how the file is
        // treated, which a CLOSE that deletes it says again: the rules are
        // not asked a second time. Read where it lies: it is not small.
        public ref readonly FortranFileRequest Request => ref _request;

        public FileKey Key { get; set; }

        public bool Writes { get; set; }

        public FortranFileShare Share { get; set; }

        public FileUse? Use { get; set; }

        // Whether it has a file, which its context alone asks, so that
        // one that never opened its file, an INQUIRE's, takes no lock to
        // let go of nothing.
        public bool IsHeld { get; set; }

        // Set once the file is open, under no lock: read only by the
        // FortranIO's list of files, which may see a unit a moment before
        // it says how it has its file, and takes it then for plain.
        public Holding Holding { get; set; }

        // What its provider calls the file, by which two names of that
        // provider's are one file: half of what a connection's identity
        // is, the provider being the other. A scratch file's is its own
        // and no other's.
        public string ProviderIdentity => _identity ??= _request.Status == FortranFileStatus.Scratch ? _request.Name : Provider.Identify(in _request);

        // Which file it is of, whole: its provider and what that provider
        // calls the file, both, since one name is two files with two
        // providers. It is the key the FortranIO counts a file's units
        // by. A scratch file has none: it is like no other, nor like
        // itself opened again.
        public FileKey? Identity => _request.Status == FortranFileStatus.Scratch ? null : new FileKey(Provider, ProviderIdentity);

        // Whether another is of the same file: where the two have an
        // identity and it is one. What a provider calls a file is the
        // provider's to say: of a disk, the full path, so that two paths
        // to one file, a link's say, are two files here.
        public bool HasSameIdentityAs(IFortranFileConnection other) =>
            other is Connection own && HasSameIdentityAs(own);

        public bool HasSameIdentityAs(Connection other) =>
            Identity is { } mine && other.Identity is { } theirs && mine == theirs;

        public bool Exists() => IO.Exists(Provider, in _request);

        // The file, the caller's to dispose before this is closed.
        public FortranFile Open() => IO.Open(this);

        // Lets go of the file, where it has it, once: the unit is one
        // fewer on the file. What it stands for is kept, for a file that
        // is then deleted.
        public void Release()
        {
            if (IsHeld && Units.Release(this))
            {
                Use?.Remove(Writes, Share);
            }
        }

        // The statement is done with it: it lets go of the file, and is
        // its list's again.
        public void Close()
        {
            if (_isDone)
            {
                return;
            }

            _isDone = true;
            Release();

            // One that waits is kept for as long as its context is, so
            // it lets go of the FortranIO and the provider: a context's
            // own FortranIO that a host is done with is not kept by the
            // connections it once gave.
            IO = null!;
            Provider = null!;
            Use = null;
            Units.Return(this);
        }

        // Deletes the file, for the program unit whose CLOSE says so, and
        // is done.
        public void Delete(FortranProgramUnit programUnit)
        {
            try
            {
                Release();
                var request = _request with { ProgramUnit = programUnit, Status = default, ByteOrder = default };
                IO.Delete(Provider, in request);
            }
            finally
            {
                Close();
            }
        }

        internal void Begin(FortranIO io, IFortranFileProvider provider, in FortranFileRequest request)
        {
            IO = io;
            Provider = provider;
            _request = request;
            Use = null;
            _identity = null;
            _isDone = false;
        }
    }

    // What a host's listing copies of a connection that has a file.
    internal readonly record struct OpeningInfo(FileKey Key, FortranFileRequest Request, Holding Holding);
}
