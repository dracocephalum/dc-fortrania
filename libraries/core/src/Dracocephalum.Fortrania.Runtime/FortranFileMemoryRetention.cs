// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How long a <see cref="FortranIO"/> keeps in memory what it holds of
/// a file, as the options of a <see cref="FortranIO"/> say,
/// <see cref="FortranIOOptions.MemoryRetention"/>, or a rule's.
/// </summary>
/// <remarks>
/// Nothing held in memory outlives the units that use it unless a host
/// says so here, and says it in so many words: every place memory may be
/// held after a context is done reads <see cref="UntilCleared"/>.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileMemoryRetention
{
    /// <summary>
    /// Until the last unit connected to the file is closed. A snapshot is
    /// then taken anew by the next <c>OPEN</c>. Under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> what a program wrote, made
    /// and deleted is then gone, and the next <c>OPEN</c> finds the file as
    /// the disk has it: a program that writes a file, closes it and opens
    /// it again does not find what it wrote. A host that wants what was
    /// written takes it when the file is closed,
    /// <see cref="FortranIOContext.FileClosing"/>.
    /// </summary>
    UntilClosed,

    /// <summary>
    /// Until the <see cref="FortranIO"/> is told to let go,
    /// <see cref="FortranFileEntryCollection.Clear"/>. A snapshot that is only read
    /// stays for the next <c>OPEN</c>, which takes another only where the
    /// file has changed on the disk. Under
    /// <see cref="FortranFileAccess.CopyOnWrite"/> what a program wrote, made
    /// and deleted stays so for whoever opens the file next.
    /// </summary>
    UntilCleared,
}
