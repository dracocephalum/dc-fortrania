// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Puts files kept in memory over those of another provider, as an overlay
/// file system puts one layer over another. A program finds every file the
/// provider below has, and everything it does to them stays in memory: a
/// file it opens is copied there first, a file it makes is made there, and
/// one it deletes is gone for the program and stays where it was. Nothing
/// is written below.
/// </summary>
/// <remarks>
/// <para>
/// It is for running a program on real files without changing them: one
/// that writes to what it was only meant to read, where FORTRAN 77 has no
/// way to say a file is to be read; one that is run to see what it would
/// do; and one whose files lie where nothing may be written. What the
/// program left is the host's to take afterwards, <see cref="GetNames"/>
/// and <see cref="TryOpenRead"/>.
/// </para>
/// <para>
/// A file is copied whole when it is first opened, and is from then on a
/// file of <see cref="Upper"/>, written and made longer as any file there
/// is; what is done to the file below afterwards is not seen. Contexts
/// given one overlay share what it holds, and a context given an overlay
/// of its own has copies no other sees. Which files there are may be asked
/// and changed from several threads at once; a file being copied keeps
/// every other request of this overlay waiting until it is.
/// </para>
/// <para>
/// The byte order of its files is what <see cref="Upper"/> says, and not
/// what the provider below says of the file a copy was taken of.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class OverlayFileProvider : IFortranFileProvider
{
    // A megabyte is read of the file below at a time.
    private const int CopiedAtOnce = 1 << 20;

    private readonly Lock _gate = new();

    // Read and changed under the gate: the files below that the program
    // deleted, by what makes each one file; and the name the program gave
    // each file it touched, both ways.
    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="OverlayFileProvider"/> class.</summary>
    /// <param name="lower">The provider whose files are found and never changed.</param>
    /// <param name="upper">The provider that keeps what the program does, in memory; a new one where none is given.</param>
    public OverlayFileProvider(IFortranFileProvider lower, MemoryFileProvider? upper = null)
    {
        ArgumentNullException.ThrowIfNull(lower);
        Lower = lower;
        Upper = upper ?? new MemoryFileProvider();
    }

    /// <summary>Gets the provider whose files are found and never changed.</summary>
    public IFortranFileProvider Lower { get; }

    /// <summary>
    /// Gets the provider that keeps what the program does. A file is there
    /// under what makes it one file to the provider below, a full path for
    /// a disk, and not under the name the program gave it.
    /// </summary>
    public MemoryFileProvider Upper { get; }

    /// <summary>
    /// Gives the names of the files the program opened, made or changed and
    /// did not delete, each as the program first gave it. Scratch files
    /// have none.
    /// </summary>
    /// <returns>The names, in no order that means anything.</returns>
    public IReadOnlyList<string> GetNames()
    {
        lock (_gate)
        {
            var names = new List<string>();
            foreach (var key in Upper.GetNames())
            {
                names.Add(_names.GetValueOrDefault(key, key));
            }

            return names;
        }
    }

    /// <summary>Gives what the program left in a file, as a stream to read.</summary>
    /// <param name="name">The file's name, as <see cref="GetNames"/> gives it.</param>
    /// <param name="stream">The stream, the caller's to dispose; the file is kept in memory until it is.</param>
    /// <returns>Whether the overlay holds such a file.</returns>
    public bool TryOpenRead(string name, [NotNullWhen(true)] out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_gate)
        {
            return Upper.TryOpenRead(_keys.GetValueOrDefault(name, name), out stream);
        }
    }

    /// <inheritdoc/>
    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit == FortranStandardUnit.None;

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request) =>
        Lower.CanProvide(in request) ? Lower.Identify(in request) : request.Name;

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request)
    {
        var key = Identify(in request);
        var above = request with { Name = key };
        lock (_gate)
        {
            return Upper.Exists(in above) || IsBelow(in request, key);
        }
    }

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            return Upper.Open(in request);
        }

        var key = Identify(in request);
        var above = request with { Name = key };
        lock (_gate)
        {
            if (_names.TryAdd(key, request.Name))
            {
                _keys.TryAdd(request.Name, key);
            }

            if (!Upper.Exists(in above) && IsBelow(in request, key))
            {
                if (request.Status == FortranFileStatus.New)
                {
                    throw new IOException($"The file {request.Name} exists, and was to be opened as new.");
                }

                // A file that is replaced is made empty, and needs nothing
                // of what the one below holds.
                if (request.Status != FortranFileStatus.Replace)
                {
                    CopyUp(in request, in above);
                }
            }

            return Upper.Open(in above);
        }
    }

    /// <inheritdoc/>
    public void Delete(in FortranFileRequest request)
    {
        var key = Identify(in request);
        var above = request with { Name = key };
        lock (_gate)
        {
            // The file below stays, and is not found again.
            if (Lower.CanProvide(in request) && Lower.Exists(in request))
            {
                _hidden.Add(key);
            }

            Upper.Delete(in above);
        }
    }

    // Called under the gate: whether the provider below has the file, and
    // the program has not deleted it.
    private bool IsBelow(in FortranFileRequest request, string key) =>
        !_hidden.Contains(key) && Lower.CanProvide(in request) && Lower.Exists(in request);

    // Called under the gate. Takes a copy of the file below into memory, a
    // part at a time, so that a file of any length is copied without being
    // held twice.
    private void CopyUp(in FortranFileRequest request, in FortranFileRequest above)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopiedAtOnce);
        try
        {
            using var source = Lower.Open(request with { Status = FortranFileStatus.Old });
            using var target = Upper.Open(above with { Status = FortranFileStatus.New });
            long offset = 0;
            int read;
            while ((read = source.Read(offset, buffer)) > 0)
            {
                target.Write(offset, buffer.AsSpan(0, read));
                offset += read;
            }
        }
        catch
        {
            // Half a copy is no file.
            Upper.Delete(in above);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
