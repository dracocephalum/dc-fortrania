// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a <see cref="FortranIO"/> keeps in memory after the last unit on a
/// file is closed, where its rules say
/// <see cref="FortranFileMemoryRetention.UntilCleared"/>: what programs
/// wrote, made and deleted under <see cref="FortranFileAccess.CopyOnWrite"/>,
/// and snapshots only read, kept for the next <c>OPEN</c>. A host takes
/// what it wants of it and says when it is done with it.
/// </summary>
/// <remarks>
/// It is the <see cref="FortranIO"/>'s, <see cref="FortranIO.RetainedFiles"/>,
/// and safe to use from several threads at once, while contexts run.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranRetainedFiles
{
    private readonly FortranIO _io;

    internal FortranRetainedFiles(FortranIO io) => _io = io;

    /// <summary>
    /// Gives the names of the files programs changed that are kept: those
    /// a program wrote to or made and did not delete, each as the program
    /// first gave it. A snapshot that is only read is the file as it is,
    /// and is not among them.
    /// </summary>
    /// <returns>The names, in no order that means anything.</returns>
    public IReadOnlyList<string> GetNames() => _io.GetRetainedNames();

    /// <summary>Gives what a program left in a file that is kept, as a stream to read, for a host that saves it.</summary>
    /// <param name="name">The file's name, as <see cref="GetNames"/> gives it.</param>
    /// <param name="stream">The stream, the caller's to dispose; the file is kept until it is.</param>
    /// <returns>Whether such a file is kept.</returns>
    public bool TryOpenRead(string name, [NotNullWhen(true)] out Stream? stream) => _io.TryOpenRetained(name, out stream);

    /// <summary>
    /// Lets go of everything kept with no unit connected to it: what
    /// programs wrote and made, with the files they deleted found again,
    /// and the snapshots kept for the next <c>OPEN</c>, so that the next
    /// program finds every file as it is where it is. What a unit is still
    /// connected to goes when that unit is closed.
    /// </summary>
    public void Clear() => _io.ClearRetained();
}
