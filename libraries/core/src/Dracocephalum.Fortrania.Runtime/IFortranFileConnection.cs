// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file name stands for to one statement of one context, and that
/// context's hold on the file once it is opened: what FORTRAN calls the
/// connection of a unit to a file, seen from the side of what decides
/// which file that is. An <see cref="IFortranIO"/> gives one for an
/// <c>OPEN</c> or an <c>INQUIRE</c>. Disposing it ends it: the file it
/// opened is disposed, and the unit's hold on the file given back, once
/// however often it is disposed, and whether a file was opened or not.
/// </summary>
/// <remarks>
/// <para>
/// A context asks it whether the file is there, has it opened, and
/// disposes it, or deletes the file through it, when it is done. The
/// <see cref="FortranFile"/> it opens is read and written by the context
/// with nothing between, and is the connection's: disposed with it, and
/// by nobody else.
/// </para>
/// <para>
/// It is one context's, used by one statement at a time, and need not be
/// safe for several threads. It is made for one statement, and one that
/// was disposed is never given again.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranFileConnection : IDisposable
{
    /// <summary>
    /// Gets the order the file's unformatted numbers have their bytes in,
    /// where neither the file, the statement nor the context says one;
    /// <see cref="FortranByteOrder.Default"/> is the order of the machine.
    /// </summary>
    FortranByteOrder ByteOrder { get; }

    /// <summary>
    /// Tells whether another connection is of the same file, as what gave
    /// the two tells one file from another: by which an <c>OPEN</c> knows
    /// a unit is connected to the file already, and an <c>INQUIRE</c>
    /// whether the file is open.
    /// </summary>
    /// <remarks>
    /// It is not equality: two connections of one file are two, each a
    /// unit's own with what that unit may do and a file of its own to
    /// dispose. Nor is a connection of a scratch file equivalent to any,
    /// itself among them.
    /// </remarks>
    /// <param name="other">A connection of the same context, which another <see cref="IFortranIO"/> may have given.</param>
    /// <returns>Whether the two are of one file; never, for one of another kind or of a scratch file.</returns>
    bool IsEquivalentTo(IFortranFileConnection other);

    /// <summary>Tells whether the file exists.</summary>
    /// <returns>Whether it exists.</returns>
    bool Exists();

    /// <summary>Opens the file as the request asked, and takes the unit's hold on it. It is opened once.</summary>
    /// <returns>The file, for the caller to read and write, and this connection's to dispose.</returns>
    /// <exception cref="System.IO.IOException">The file cannot be opened; what a provider of files throws, a context turns into a status for the program.</exception>
    FortranFile Open();

    /// <summary>Deletes the file, for a <c>CLOSE</c> that says so, and ends the connection as disposing it does.</summary>
    /// <param name="programUnit">The program unit the <c>CLOSE</c> is in.</param>
    /// <exception cref="System.IO.IOException">The file cannot be deleted.</exception>
    void Delete(FortranProgramUnit programUnit);
}
