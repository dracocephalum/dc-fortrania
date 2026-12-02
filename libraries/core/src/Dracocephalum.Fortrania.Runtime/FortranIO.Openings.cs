// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// Every file a unit of any context has open through the
/// <see cref="FortranIO"/>, however it is held, by which an <c>OPEN</c>
/// is refused that another unit's <see cref="FortranFileShare"/> forbids,
/// and which <see cref="Files"/> lists.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class FortranIO
{
    // The units that have each file, by provider and identity. Each
    // file's are read and changed under a lock of their own, so that units
    // of other files, of any context on any thread, never wait for them.
    private readonly ConcurrentDictionary<FileKey, Units> _openings = new();

    // A scratch file is no file another unit can ask for, and each is
    // one of its own under a name nobody gives.
    private long _scratchFiles;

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

    // Opens a file for a unit, as the request's treatment says, where no
    // unit that has it already forbids it and it forbids none of them:
    // the unit's place among those that have the file is taken first, so
    // that two OPENs at once cannot both pass, and given up again where
    // the file cannot be opened.
    internal FortranFile Open(IFortranFileProvider provider, in FortranFileRequest request, string identity, out Opening opening)
    {
        opening = Reserve(provider, in request, identity);
        try
        {
            var file = Open(provider, in request, out var holding);
            opening.Holding = holding;
            return file;
        }
        catch
        {
            Close(opening);
            throw;
        }
    }

    // A unit has let go of its file. The last takes the file's list out,
    // and says so on it, for an OPEN that found it just before.
    internal void Close(Opening opening)
    {
        if (!_openings.TryGetValue(opening.Key, out var units))
        {
            return;
        }

        lock (units)
        {
            if (units.Remove(opening) && units.Count == 0)
            {
                units.IsRetired = true;
                _openings.TryRemove(new KeyValuePair<FileKey, Units>(opening.Key, units));
            }
        }
    }

    // Whether one unit's having a file keeps another from having it, the
    // one way or the other: a unit writes the file where what it writes
    // reaches it, and under CopyOnWrite it does not.
    private static bool IsRefused(Opening had, FortranFileShare share, bool writes) =>
        had.Share == FortranFileShare.None
        || share == FortranFileShare.None
        || (had.Share == FortranFileShare.Read && writes)
        || (share == FortranFileShare.Read && had.Writes);

    private Opening Reserve(IFortranFileProvider provider, in FortranFileRequest request, string identity)
    {
        var treatment = request.Treatment;
        var writes = treatment.Access == FortranFileAccess.ReadWrite;
        if (request.Status == FortranFileStatus.Scratch)
        {
            identity = "\0scratch " + Interlocked.Increment(ref _scratchFiles);
        }

        var key = new FileKey(provider, identity);
        while (true)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var units = _openings.GetOrAdd(key, static _ => []);
            lock (units)
            {
                // Taken out by the last unit to let go of the file between
                // its being found and its lock being taken: another list
                // is the file's now, or is to be.
                if (units.IsRetired)
                {
                    continue;
                }

                foreach (var had in units)
                {
                    if (IsRefused(had, treatment.Share, writes))
                    {
                        throw new UnauthorizedAccessException($"The file {request.Name} is open to another unit, and the two may not have it at once as each asks.");
                    }
                }

                var opening = new Opening(key, request, writes, treatment.Share);
                units.Add(opening);
                return opening;
            }
        }
    }

    // The units that have one file, and whether the list was taken out of
    // the table with the last of them.
    internal sealed class Units : List<Opening>
    {
        public bool IsRetired { get; set; }
    }

    // One unit's having a file: which file, as it was asked for, and what
    // it may do and lets others do.
    internal sealed class Opening(FileKey key, FortranFileRequest request, bool writes, FortranFileShare share)
    {
        public FileKey Key { get; } = key;

        public FortranFileRequest Request { get; } = request;

        public bool Writes { get; } = writes;

        public FortranFileShare Share { get; } = share;

        // Set once the file is open, under no lock: read only by the
        // FortranIO's list of files, which may see a unit a moment before
        // it says how it has its file, and takes it then for plain.
        public Holding Holding { get; set; }
    }
}
