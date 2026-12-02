// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// What the provider does under <see cref="FortranFileAccess.CopyOnWrite"/>,
/// where nothing a program does reaches the disk: where it is told to, it
/// keeps what was written and made, and knows what was deleted.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class DiskFileProvider
{
    // Read and changed under the lock of the shared files: the files of
    // the disk that a program deleted, which stay there and are not found
    // again; and the name the program gave each file it touched, both
    // ways, for a host that asks afterwards.
    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);

    /// <summary>
    /// Gives the names of the files the provider keeps in memory under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> and
    /// <see cref="FortranFileMemoryRetention.UntilCleared"/>: those a program
    /// wrote to or made and did not delete, each as the program first gave
    /// it.
    /// </summary>
    /// <returns>The names, in no order that means anything; none under any other access.</returns>
    public IReadOnlyList<string> GetNames()
    {
        lock (_sharedLock)
        {
            var names = new List<string>();
            foreach (var (key, file) in _shared)
            {
                if (file.IsKept)
                {
                    names.Add(_names.GetValueOrDefault(key, key));
                }
            }

            return names;
        }
    }

    /// <summary>
    /// Gives what a program left in a file the provider keeps in memory,
    /// as a stream to read, for a host that saves it.
    /// </summary>
    /// <param name="name">The file's name, as <see cref="GetNames"/> gives it.</param>
    /// <param name="stream">The stream, the caller's to dispose; the file is kept until it is.</param>
    /// <returns>Whether the provider keeps such a file.</returns>
    public bool TryOpenRead(string name, [NotNullWhen(true)] out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_sharedLock)
        {
            if (_shared.TryGetValue(_keys.GetValueOrDefault(name, name), out var file) && file.IsKept)
            {
                file.Connect();
                stream = new FortranFileStream(new SharedUnit(this, file));
                return true;
            }
        }

        stream = null;
        return false;
    }

    /// <summary>
    /// Lets go of everything the provider keeps in memory with no unit
    /// connected to it, <see cref="FortranFileMemoryRetention.UntilCleared"/>:
    /// the snapshots kept for the next <c>OPEN</c>, and under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> what programs wrote and
    /// made, with the files they deleted found again, so that the next
    /// program finds the disk as it is. What a unit is still connected to
    /// goes when that unit is closed.
    /// </summary>
    public void Clear()
    {
        lock (_sharedLock)
        {
            foreach (var (key, file) in new List<KeyValuePair<string, SharedFile>>(_shared))
            {
                if (!file.IsKept)
                {
                    continue;
                }

                _shared.Remove(key);
                file.IsDeleted = true;
                if (file.Users == 0)
                {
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
            foreach (var (key, block) in new List<KeyValuePair<string, SnapshotBlock>>(_snapshots))
            {
                block.IsRetained = false;
                if (block.Users == 0)
                {
                    _snapshots.Remove(key);
                    block.Dispose();
                }
            }
        }
    }

    private SharedUnit OpenPrivately(in FortranFileRequest request, in FortranFileTreatment treatment)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            // It has no name, and goes when its one unit is closed.
            var scratch = new SharedFile(this, string.Empty, key: null, isThere: false, in treatment);
            scratch.Connect();
            return new SharedUnit(this, scratch) { ByteOrder = scratch.ByteOrder };
        }

        var key = Identify(in request);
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
                        // The same file made empty, as on a disk, so that a
                        // unit still connected to it sees what is written
                        // from here on.
                        file.Truncate(0);
                        break;
                }
            }
            else
            {
                var isOnDisk = !_hidden.Contains(key) && File.Exists(request.Name);
                switch (request.Status)
                {
                    case FortranFileStatus.Old when !isOnDisk:
                        throw new FileNotFoundException($"There is no file {request.Name}.", request.Name);
                    case FortranFileStatus.New when isOnDisk:
                        throw new IOException($"The file {request.Name} exists, and was to be opened as new.");
                }

                // One that is replaced is made empty, and needs nothing of
                // what the one on the disk holds.
                var isRead = isOnDisk && request.Status != FortranFileStatus.Replace;
                file = new SharedFile(this, request.Name, key, isThere: isRead, in treatment);
                _shared[key] = file;
            }

            file.Connect();
            return new SharedUnit(this, file) { ByteOrder = file.ByteOrder };
        }
    }

    private void DeletePrivately(in FortranFileRequest request, in FortranFileTreatment treatment)
    {
        var key = Identify(in request);
        lock (_sharedLock)
        {
            // The file of the disk stays, and is not found again where
            // the provider keeps what a program did; where it does not,
            // the next to ask finds the disk as it is.
            if (treatment.MemoryRetention == FortranFileMemoryRetention.UntilCleared && File.Exists(request.Name))
            {
                _hidden.Add(key);
            }

            if (_shared.Remove(key, out var file))
            {
                file.IsDeleted = true;
                if (file.Users == 0)
                {
                    file.Dispose();
                }
            }
        }
    }
}
