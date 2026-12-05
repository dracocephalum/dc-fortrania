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
/// <see cref="FileEntries"/>: one entry for the units that have a file of a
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
    // The list as it is now, taken from each context's units and under
    // each lock in turn: an entry is of the moment it was taken.
    private List<FortranFileEntry> GetEntries()
    {
        var entries = new List<FortranFileEntry>();
        if (_isDisposed)
        {
            return entries;
        }

        // How many units have each file in each way. The units with a
        // provider's own file are one entry for each file and each way of
        // having it, a scratch file one of its own; those with a file held
        // here are counted for its entry.
        var openings = new List<OpeningInfo>();
        foreach (var (_, list) in _unitLists)
        {
            list.CopyTo(openings);
        }

        // By the file as each rule holds it; and every file a unit has,
        // of any rule, whose count is to be kept.
        var units = new Dictionary<(FileKey Key, Holding Holding), int>();
        var inUse = new HashSet<FileKey>();
        foreach (var opening in openings)
        {
            var isOwn = opening.Holding is Holding.Plain or Holding.Mapped;
            if (isOwn && opening.Request.Status == FortranFileStatus.Scratch)
            {
                entries.Add(new OpeningEntry(this, opening, FortranFileMemoryMode.None) { Units = 1 });
                continue;
            }

            inUse.Add(opening.Key);
            var key = (opening.Key with { RuleIndex = opening.Request.Treatment.RuleIndex }, opening.Holding);
            var count = units.GetValueOrDefault(key);
            units[key] = count + 1;
            if (isOwn && count == 0)
            {
                entries.Add(new OpeningEntry(this, opening, opening.Holding == Holding.Mapped ? FortranFileMemoryMode.Mapped : FortranFileMemoryMode.None));
            }
        }

        foreach (var entry in entries)
        {
            if (entry is OpeningEntry { Units: 0 } own)
            {
                own.Units = units[(own.Key, own.Holding)];
            }
        }

        // A file's count that no unit is in is of no use until the file
        // is opened again.
        foreach (var (key, use) in _uses)
        {
            if (!inUse.Contains(key))
            {
                TryRetire(key, use);
            }
        }

        lock (_sharedLock)
        {
            foreach (var file in _live)
            {
                entries.Add(new SharedEntry(this, file, file.Key is { } key ? units.GetValueOrDefault((key, Holding.Shared)) : file.Users));
            }

            foreach (var key in _hidden)
            {
                entries.Add(new DeletedEntry(this, key, _names.GetValueOrDefault(key, key.Identity)));
            }
        }

        // How many units have a file held here is counted from the units,
        // so that a file a host opened from an entry, which keeps the
        // file's memory, is no unit.
        lock (_snapshotsLock)
        {
            foreach (var block in _liveBlocks)
            {
                entries.Add(new SnapshotEntry(this, block, units.GetValueOrDefault((block.Key, Holding.Snapshot))));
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
    private sealed class OpeningEntry(FortranIO io, OpeningInfo first, FortranFileMemoryMode mode) : Entry(io)
    {
        public int Units { get; set; }

        public FileKey Key => first.Key with { RuleIndex = first.Request.Treatment.RuleIndex };

        public Holding Holding => first.Holding;

        public override string Name => first.Request.Name;

        public override string ProviderName => first.Key.Provider.Name;

        public override FortranFileRule? Rule => IO.GetRule(first.Request.Treatment.RuleIndex);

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

        public SharedEntry(FortranIO io, SharedFile file, int units)
            : base(io)
        {
            _file = file;
            UnitCount = units;
            Change = file.Change;
            IsKept = file.IsKept;
        }

        public override string Name => _file.Name;

        public override string ProviderName => _file.Provider.Name;

        public override FortranFileRule? Rule => IO.GetRule(_file.RuleIndex);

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

        public SnapshotEntry(FortranIO io, SnapshotBlock block, int units)
            : base(io)
        {
            _block = block;
            UnitCount = units;
            IsKept = block.IsRetained;
        }

        public override string Name => _block.Name;

        public override string ProviderName => _block.Key.Provider.Name;

        public override FortranFileRule? Rule => IO.GetRule(_block.Key.RuleIndex);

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

        public override FortranFileRule? Rule => IO.GetRule(key.RuleIndex);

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
