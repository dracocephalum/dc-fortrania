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

    /// <summary>
    /// Gives the names of the files kept in memory under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> and
    /// <see cref="FortranFileMemoryRetention.UntilCleared"/>: those a program
    /// wrote to or made and did not delete, each as the program first gave
    /// it.
    /// </summary>
    /// <returns>The names, in no order that means anything.</returns>
    public IReadOnlyList<string> GetNames()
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

    /// <summary>
    /// Gives what a program left in a file kept in memory, as a stream to
    /// read, for a host that saves it.
    /// </summary>
    /// <param name="name">The file's name, as <see cref="GetNames"/> gives it.</param>
    /// <param name="stream">The stream, the caller's to dispose; the file is kept until it is.</param>
    /// <returns>Whether such a file is kept.</returns>
    public bool TryOpenRead(string name, [NotNullWhen(true)] out Stream? stream)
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

    /// <summary>
    /// Lets go of everything kept in memory with no unit connected to it,
    /// <see cref="FortranFileMemoryRetention.UntilCleared"/>: the snapshots
    /// kept for the next <c>OPEN</c>, and under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> what programs wrote and
    /// made, with the files they deleted found again, so that the next
    /// program finds every file as it is where it is. What a unit is still
    /// connected to goes when that unit is closed.
    /// </summary>
    public void Clear()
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
                    file.Dispose();
                }
            }
        }
    }
}
