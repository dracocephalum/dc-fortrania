// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Diagnostics.CodeAnalysis;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file name stands for, to the contexts it is given to: all a
/// context asks of the input and output it shares. A context asks once
/// for an <c>OPEN</c> or an <c>INQUIRE</c>, and everything after that of
/// the <see cref="IFortranFileConnection"/> it is given.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="FortranIO"/> is the runtime's own: providers that give
/// files, and rules that say which provider gives a file and how it is
/// treated. A host whose files are decided otherwise from the ground up
/// implements this and <see cref="IFortranFileConnection"/> and nothing
/// else; one that only has files of its own to give writes a provider,
/// <see cref="IFortranFileProvider"/>, and gives it to a
/// <see cref="FortranIO"/>.
/// </para>
/// <para>
/// It is given to several contexts, each on a thread of its own, and is
/// safe to call so. It is its maker's to dispose, where it holds anything,
/// after the contexts it was given to.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranIO
{
    /// <summary>Says what a request's name stands for here.</summary>
    /// <param name="request">Which file, and which statement of which program asks: an <c>OPEN</c>, or an <c>INQUIRE</c> by file, which says no unit.</param>
    /// <param name="connection">
    /// What the name stands for, the caller's to dispose when the
    /// statement or the unit is done with it, whether its file was opened
    /// or not.
    /// </param>
    /// <returns>
    /// Whether the file is this one's to say anything of. Where it is not,
    /// a context's own, <see cref="FortranIOContext.Local"/>, leaves the
    /// file to the one the context shares, and that one has no such file.
    /// </returns>
    bool TryResolve(in FortranFileRequest request, [NotNullWhen(true)] out IFortranFileConnection? connection);
}
