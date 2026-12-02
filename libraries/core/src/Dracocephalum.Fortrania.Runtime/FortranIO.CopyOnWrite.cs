// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// What is done under <see cref="FortranFileAccess.CopyOnWrite"/>, where
/// nothing a program does reaches where a file is: where it is told to,
/// the <see cref="FortranIO"/> keeps what was written and made, and knows
/// what was deleted.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIO
{
    // Read and changed under the lock of the shared files: the files that
    // a program deleted, which stay where they are and are not found
    // again; and the name the program gave each file it touched, both
    // ways, for a host that asks afterwards.
    private readonly HashSet<FileKey> _hidden = [];
    private readonly Dictionary<FileKey, string> _names = [];
    private readonly Dictionary<string, FileKey> _keys = new(StringComparer.Ordinal);

    // What FortranRetainedFiles gives: the files programs changed that are
    // kept, by the names they gave.
    internal IReadOnlyList<string> GetRetainedNames()
    {
        lock (_sharedLock)
        {
            var names = new List<string>();
            foreach (var (key, file) in _shared)
            {
                if (file.IsKept)
                {
                    names.Add(_names.GetValueOrDefault(key, key.Identity));
                }
            }

            return names;
        }
    }

    internal bool TryOpenRetained(string name, [NotNullWhen(true)] out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_sharedLock)
        {
            if (_keys.TryGetValue(name, out var key) && _shared.TryGetValue(key, out var file) && file.IsKept)
            {
                file.Connect();
                stream = new FortranFileStream(new SharedUnit(this, file));
                return true;
            }
        }

        stream = null;
        return false;
    }

    internal void ClearRetained()
    {
        lock (_sharedLock)
        {
            foreach (var (key, file) in new List<KeyValuePair<FileKey, SharedFile>>(_shared))
            {
                if (!file.IsKept)
                {
                    continue;
                }

                _shared.Remove(key);
                file.IsDeleted = true;
                if (file.Users == 0)
                {
                    _live.Remove(file);
                    file.Dispose();
                }
            }

            _hidden.Clear();
            _names.Clear();
            _keys.Clear();
        }

        // And of the snapshots that were only read and kept for the next
        // OPEN. One a unit still has goes when that unit is closed.
        lock (_snapshotsLock)
        {
            foreach (var (key, block) in new List<KeyValuePair<FileKey, SnapshotBlock>>(_snapshots))
            {
                block.IsRetained = false;
                if (block.Users == 0)
                {
                    _snapshots.Remove(key);
                    _liveBlocks.Remove(block);
                    block.Dispose();
                }
            }
        }
    }

    private SharedUnit OpenPrivately(IFortranFileProvider provider, in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            // It has no name, and goes when its one unit is closed.
            var scratch = new SharedFile(this, provider, in request, key: null, isThere: false);
            lock (_sharedLock)
            {
                _live.Add(scratch);
            }

            scratch.Connect();
            return new SharedUnit(this, scratch) { ByteOrder = scratch.ByteOrder };
        }

        var key = new FileKey(provider, provider.Identify(in request));
        lock (_sharedLock)
        {
            if (_names.TryAdd(key, request.Name))
            {
                _keys.TryAdd(request.Name, key);
            }

            if (_shared.TryGetValue(key, out var file))
            {
                switch (request.Status)
                {
                    case FortranFileStatus.New:
                        throw new IOException($"The file {request.Name} exists, and was to be opened as new.");
                    case FortranFileStatus.Replace:
                        // The same file made empty, as anywhere else, so
                        // that a unit still connected to it sees what is
                        // written from here on.
                        file.Truncate(0);
                        break;
                }
            }
            else
            {
                var isThere = !_hidden.Contains(key) && provider.Exists(in request);
                switch (request.Status)
                {
                    case FortranFileStatus.Old when !isThere:
                        throw new FileNotFoundException($"There is no file {request.Name}.", request.Name);
                    case FortranFileStatus.New when isThere:
                        throw new IOException($"The file {request.Name} exists, and was to be opened as new.");
                }

                // One that is replaced is made empty, and needs nothing of
                // what the one where it is holds.
                var isRead = isThere && request.Status != FortranFileStatus.Replace;
                file = new SharedFile(this, provider, in request, key, isThere: isRead);
                _shared[key] = file;
                _live.Add(file);
            }

            file.Connect();
            return new SharedUnit(this, file) { ByteOrder = file.ByteOrder };
        }
    }

    private void DeletePrivately(IFortranFileProvider provider, in FortranFileRequest request)
    {
        var key = new FileKey(provider, provider.Identify(in request));
        lock (_sharedLock)
        {
            // The file where it is stays, and is not found again where
            // what a program did is kept; where it is not, the next to ask
            // finds the file as it is.
            if (request.Treatment.MemoryRetention == FortranFileMemoryRetention.UntilCleared && provider.Exists(in request))
            {
                _hidden.Add(key);
            }

            if (_shared.Remove(key, out var file))
            {
                file.IsDeleted = true;
                if (file.Users == 0)
                {
                    _live.Remove(file);
                    file.Dispose();
                }
            }
        }
    }
}
