// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Diagnostics.CodeAnalysis;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// One file of a <see cref="FortranIO"/>, as
/// <see cref="FortranIO.FileEntries"/> gives it: which file, how it is held,
/// what a program did to it, whether a unit has it and whether it is
/// kept; and what it holds, to be read.
/// </summary>
/// <remarks>
/// What it says is of the moment it was given. A file treated in two
/// ways is two entries: held in memory for some units and not for
/// others, or taken by two rules, each of which holds it on its own.
/// Holding one keeps nothing alive; a file opened from it is read only,
/// and keeps what it reads from being given back until it is disposed.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranFileEntry
{
    /// <summary>Initializes a new instance of the <see cref="FortranFileEntry"/> class.</summary>
    protected FortranFileEntry()
    {
    }

    /// <summary>Gets the file's name as a program first gave it; empty for a scratch file.</summary>
    public abstract string Name { get; }

    /// <summary>Gets the name of the provider the file is from.</summary>
    public abstract string ProviderName { get; }

    /// <summary>
    /// Gets the rule that took the file, by which it is held as it is;
    /// none where no rule took it and the options say. A file two rules
    /// take is two entries, one for each.
    /// </summary>
    public abstract FortranFileRule? Rule { get; }

    /// <summary>Gets what is held of the file in memory: nothing, a snapshot, or the file mapped.</summary>
    public abstract FortranFileMemoryMode MemoryMode { get; }

    /// <summary>Gets what a program may do to the file.</summary>
    public abstract FortranFileAccess Access { get; }

    /// <summary>Gets what a program did to the file that is held in memory and has not reached where it is.</summary>
    public abstract FortranFileChange Change { get; }

    /// <summary>Gets how many units of any context have the file.</summary>
    public abstract int UnitCount { get; }

    /// <summary>Gets whether the file stays in memory when no unit has it, until it is let go.</summary>
    public abstract bool IsKept { get; }

    /// <summary>
    /// Opens the file to be read as it is now: what is held of it in
    /// memory, or what is where it is where nothing is held.
    /// </summary>
    /// <param name="file">The file, read only, the caller's to dispose; until it is, what it reads is not given back.</param>
    /// <returns>Whether there was a file to open; not for one deleted, let go, or of a <see cref="FortranIO"/> disposed.</returns>
    public abstract bool TryOpen([NotNullWhen(true)] out FortranFile? file);
}
