// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// The files of the <see cref="FortranIO"/> as a host sees them,
/// <see cref="Files"/>: one entry for the units that have a file of a
/// provider's own, one for each file held in memory, and one for each a
/// program deleted that is kept from being found.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIO
{
    // The list as it is now, taken under each lock in turn: an entry is
    // of the moment it was taken.
    private List<FortranFileEntry> GetEntries()
    {
        var entries = new List<FortranFileEntry>();
        lock (_sharedLock)
        {
            if (_isDisposed)
            {
                return entries;
            }

            // The units with a provider's own file, one entry for each
            // file and each way of having it; those with a file held here
            // are its entry's.
            foreach (var units in _openings.Values)
            {
                OpeningEntry? plain = null;
                OpeningEntry? mapped = null;
                lock (units)
                {
                    foreach (var opening in units)
                    {
                        switch (opening.Holding)
                        {
                            case Holding.Plain:
                                (plain ??= new OpeningEntry(this, opening, FortranFileMemoryMode.None)).Units++;
                                break;
                            case Holding.Mapped:
                                (mapped ??= new OpeningEntry(this, opening, FortranFileMemoryMode.Mapped)).Units++;
                                break;
                        }
                    }
                }

                if (plain is not null)
                {
                    entries.Add(plain);
                }

                if (mapped is not null)
                {
                    entries.Add(mapped);
                }
            }

            foreach (var file in _live)
            {
                entries.Add(new SharedEntry(this, file));
            }

            foreach (var key in _hidden)
            {
                entries.Add(new DeletedEntry(this, key, _names.GetValueOrDefault(key, key.Identity)));
            }
        }

        lock (_snapshotsLock)
        {
            foreach (var block in _liveBlocks)
            {
                entries.Add(new SnapshotEntry(this, block));
            }
        }

        return entries;
    }

    private sealed class EntryCollection(FortranIO io) : FortranFileEntryCollection
    {
        public override int Count => io.GetEntries().Count;

        public override IEnumerator<FortranFileEntry> GetEnumerator() => io.GetEntries().GetEnumerator();

        public override bool Release(FortranFileEntry entry) => entry is Entry own && own.IO == io && own.Release();

        public override void Clear() => io.ClearRetained();
    }

    // What every entry of this FortranIO is: one that can let go of what
    // it stands for, where nothing has it.
    private abstract class Entry(FortranIO io) : FortranFileEntry
    {
        public FortranIO IO => io;

        public abstract bool Release();
    }

    // The units that have a provider's own file in one way: read and
    // written where it is, or each with a mapping of its own.
    private sealed class OpeningEntry(FortranIO io, Opening first, FortranFileMemoryMode mode) : Entry(io)
    {
        public int Units { get; set; }

        public override string Name => first.Request.Name;

        public override string ProviderName => first.Key.Provider.Name;

        public override FortranFileMemoryMode MemoryMode => mode;

        public override FortranFileAccess Access => first.Request.Treatment.Access;

        public override FortranFileChange Change => FortranFileChange.None;

        public override int UnitCount => Units;

        public override bool IsKept => false;

        // Read from where it is, through a file of the provider's of its
        // own, which holds nothing here.
        public override bool TryOpen([NotNullWhen(true)] out FortranFile? file)
        {
            file = null;
            if (IO._isDisposed || first.Request.Status == FortranFileStatus.Scratch)
            {
                return false;
            }

            try
            {
                file = OnlyToRead(first.Key.Provider.Open(ForReading(first.Request)));
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return false;
            }
        }

        public override bool Release() => false;
    }

    // A file held here that is written as well as read, or kept from
    // changes.
    private sealed class SharedEntry : Entry
    {
        private readonly SharedFile _file;

        public SharedEntry(FortranIO io, SharedFile file)
            : base(io)
        {
            _file = file;
            UnitCount = file.Users;
            Change = file.Change;
            IsKept = file.IsKept;
        }

        public override string Name => _file.Name;

        public override string ProviderName => _file.Provider.Name;

        public override FortranFileMemoryMode MemoryMode => _file.MemoryMode;

        public override FortranFileAccess Access => _file.Access;

        public override FortranFileChange Change { get; }

        public override int UnitCount { get; }

        public override bool IsKept { get; }

        public override bool TryOpen([NotNullWhen(true)] out FortranFile? file)
        {
            lock (IO._sharedLock)
            {
                if (IO._isDisposed || !IO._live.Contains(_file))
                {
                    file = null;
                    return false;
                }

                _file.Connect();
                file = new ReadOnlyFile(new SharedUnit(IO, _file));
                return true;
            }
        }

        public override bool Release()
        {
            lock (IO._sharedLock)
            {
                if (_file.Users > 0 || !_file.IsKept || _file.Key is not { } key
                    || !IO._shared.TryGetValue(key, out var current) || !ReferenceEquals(current, _file))
                {
                    return false;
                }

                IO._shared.Remove(key);
                IO._live.Remove(_file);
                if (IO._names.Remove(key, out var name))
                {
                    IO._keys.Remove(name);
                }

                _file.Dispose();
                return true;
            }
        }
    }

    // A snapshot only read, which units of any context share.
    private sealed class SnapshotEntry : Entry
    {
        private readonly SnapshotBlock _block;

        public SnapshotEntry(FortranIO io, SnapshotBlock block)
            : base(io)
        {
            _block = block;
            UnitCount = block.Users;
            IsKept = block.IsRetained;
        }

        public override string Name => _block.Name;

        public override string ProviderName => _block.Key.Provider.Name;

        public override FortranFileMemoryMode MemoryMode => FortranFileMemoryMode.Snapshot;

        public override FortranFileAccess Access => FortranFileAccess.Read;

        public override FortranFileChange Change => FortranFileChange.None;

        public override int UnitCount { get; }

        public override bool IsKept { get; }

        public override bool TryOpen([NotNullWhen(true)] out FortranFile? file)
        {
            lock (IO._snapshotsLock)
            {
                if (IO._isDisposed || !IO._liveBlocks.Contains(_block))
                {
                    file = null;
                    return false;
                }

                file = IO.UseSnapshot(_block, FortranByteOrder.Default);
                return true;
            }
        }

        public override bool Release()
        {
            lock (IO._snapshotsLock)
            {
                if (_block.Users > 0 || !IO._snapshots.TryGetValue(_block.Key, out var current) || !ReferenceEquals(current, _block))
                {
                    return false;
                }

                IO._snapshots.Remove(_block.Key);
                IO._liveBlocks.Remove(_block);
                _block.Dispose();
                return true;
            }
        }
    }

    // A file a program deleted, which stays where it is and is not found
    // again until it is let go.
    private sealed class DeletedEntry(FortranIO io, FileKey key, string name) : Entry(io)
    {
        public override string Name => name;

        public override string ProviderName => key.Provider.Name;

        public override FortranFileMemoryMode MemoryMode => FortranFileMemoryMode.None;

        public override FortranFileAccess Access => FortranFileAccess.CopyOnWrite;

        public override FortranFileChange Change => FortranFileChange.Deleted;

        public override int UnitCount => 0;

        public override bool IsKept => true;

        public override bool TryOpen([NotNullWhen(true)] out FortranFile? file)
        {
            file = null;
            return false;
        }

        public override bool Release()
        {
            lock (IO._sharedLock)
            {
                return IO._hidden.Remove(key);
            }
        }
    }
}
