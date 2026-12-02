// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Collections;
using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The files of a <see cref="FortranIO"/>: every file a unit of any context
/// has open through it, however it is held, and what it keeps in memory
/// after the last unit on a file is closed, each as a
/// <see cref="FortranFileEntry"/>. A host looks at them, reads them, and
/// lets go of what is kept.
/// </summary>
/// <remarks>
/// <para>
/// It changes while contexts run. An enumeration walks a copy taken when
/// it begins, so it never sees a list half changed, and an entry it gives
/// may be out of date by the time it is used: one that was let go meanwhile
/// is opened no more. <see cref="Count"/> is of the moment it is asked.
/// </para>
/// <para>
/// A host that wants a stand-in for it in its own tests derives from it.
/// The screen and keyboard and what a context registered under a name are
/// not among the files, being no file of the <see cref="FortranIO"/>'s.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranFileEntryCollection : IReadOnlyCollection<FortranFileEntry>
{
    /// <summary>Initializes a new instance of the <see cref="FortranFileEntryCollection"/> class.</summary>
    protected FortranFileEntryCollection()
    {
    }

    /// <summary>Gets how many files there are, now.</summary>
    public abstract int Count { get; }

    /// <summary>Gives the files as they are when it is called, in no order that means anything.</summary>
    /// <returns>An enumerator over a copy of the list.</returns>
    public abstract IEnumerator<FortranFileEntry> GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Lets go of a file that is kept with no unit connected to it: its
    /// memory is given back, and one a program deleted is found again.
    /// </summary>
    /// <param name="entry">The file, as the collection gave it.</param>
    /// <returns>Whether it was let go; not where a unit has it, or it is not kept, or it was let go already.</returns>
    public abstract bool Release(FortranFileEntry entry);

    /// <summary>
    /// Lets go of every file that is kept with no unit connected to it, so
    /// that the next program finds every file as it is where it is. What a
    /// unit is still connected to goes when that unit is closed.
    /// </summary>
    public abstract void Clear();
}
