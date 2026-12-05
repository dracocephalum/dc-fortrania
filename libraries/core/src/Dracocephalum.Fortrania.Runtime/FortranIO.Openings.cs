// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// Who has each file a unit of any context has open through the
/// <see cref="FortranIO"/>: how many units, by which an <c>OPEN</c> is
/// refused that another unit's <see cref="FortranFileShare"/> forbids; and
/// which, kept by each context for its own units, which
/// <see cref="FileEntries"/> lists.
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

    // Each context's list of its own units, which only it changes, read
    // when a host lists the files.
    private readonly ConcurrentDictionary<UnitList, byte> _unitLists = new();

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

    // A list for a context's units, which the FortranIO reads when a host
    // lists the files, until the context forgets it.
    internal UnitList MakeUnitList()
    {
        var units = new UnitList();
        _unitLists.TryAdd(units, 0);
        return units;
    }

    internal void Forget(UnitList units) => _unitLists.TryRemove(units, out _);

    // Opens a file for a unit, as the request's treatment says, where no
    // unit that has it already forbids it and it forbids none of them:
    // the unit is counted among those that have the file first, so that
    // two OPENs at once cannot both pass, and is taken off again where the
    // file cannot be opened.
    internal FortranFile Open(IFortranFileProvider provider, in FortranFileRequest request, string identity, UnitList units, out Opening opening)
    {
        opening = Reserve(provider, in request, identity, units);
        try
        {
            var file = Open(provider, in request, out var holding);
            opening.Holding = holding;

            // Synchronized, a file that may be written is read and written
            // under its sequence, unless it sees to that itself. A scratch
            // file is no other unit's, and is counted nowhere.
            if (opening.Use?.Sequence is { } sequence && request.Treatment.Access != FortranFileAccess.Read && !file.IsSynchronized)
            {
                file = new SynchronizedFile(file, sequence);
            }

            return file;
        }
        catch
        {
            Close(opening);
            throw;
        }
    }

    // A unit has let go of its file, once.
    internal static void Close(Opening opening)
    {
        opening.Use?.Remove(opening.Writes, opening.Share);
        opening.Units.Return(opening);
    }

    private Opening Reserve(IFortranFileProvider provider, in FortranFileRequest request, string identity, UnitList units)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var treatment = request.Treatment;
        var writes = treatment.Access == FortranFileAccess.ReadWrite;
        var key = new FileKey(provider, identity);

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

        return units.Rent(key, in request, writes, treatment.Share, use);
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

    // One context's units, which only that context adds to and takes from,
    // one statement at a time; a host listing the files reads it under the
    // same lock, which nobody else takes. A record of a unit that let go
    // is kept for the next OPEN, so that an OPEN makes nothing: what a host
    // lists is copied out of the records under the lock, and a record
    // used again afterwards changes nothing that was listed.
    internal sealed class UnitList
    {
        // How many records are kept for the next OPENs: more than a
        // program has open at once, mostly.
        private const int Kept = 16;

        private readonly List<Opening> _openings = [];
        private readonly Stack<Opening> _free = new();

        public Opening Rent(FileKey key, in FortranFileRequest request, bool writes, FortranFileShare share, FileUse? use)
        {
            lock (_openings)
            {
                var opening = _free.Count > 0 ? _free.Pop() : new Opening(this);
                opening.Key = key;
                opening.Request = request;
                opening.Writes = writes;
                opening.Share = share;
                opening.Use = use;
                opening.Holding = Holding.Plain;
                _openings.Add(opening);
                return opening;
            }
        }

        public void Return(Opening opening)
        {
            lock (_openings)
            {
                if (!_openings.Remove(opening))
                {
                    return;
                }

                // Nothing of the context or the file is held by a record
                // that waits.
                opening.Request = default;
                opening.Use = null;
                if (_free.Count < Kept)
                {
                    _free.Push(opening);
                }
            }
        }

        // Whether no unit has a file through it, read by its context.
        public bool IsEmpty
        {
            get
            {
                lock (_openings)
                {
                    return _openings.Count == 0;
                }
            }
        }

        public void CopyTo(List<OpeningInfo> all)
        {
            lock (_openings)
            {
                foreach (var opening in _openings)
                {
                    all.Add(new OpeningInfo(opening.Key, opening.Request, opening.Holding));
                }
            }
        }
    }

    // One unit's having a file: which file, as it was asked for, what it
    // may do and lets others do, where it is counted, and whose it is.
    // Set by its list when it is rented, and the unit's until it lets go.
    internal sealed class Opening(UnitList units)
    {
        public UnitList Units { get; } = units;

        public FileKey Key { get; set; }

        public FortranFileRequest Request { get; set; }

        public bool Writes { get; set; }

        public FortranFileShare Share { get; set; }

        public FileUse? Use { get; set; }

        // Set once the file is open, under no lock: read only by the
        // FortranIO's list of files, which may see a unit a moment before
        // it says how it has its file, and takes it then for plain.
        public Holding Holding { get; set; }
    }

    // What a host's listing copies of a unit's record.
    internal readonly record struct OpeningInfo(FileKey Key, FortranFileRequest Request, Holding Holding);
}
