// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file name stands for to one statement of one context, and that
/// context's hold on the file once it is opened: what FORTRAN calls the
/// connection of a unit to a file, seen from the side of what decides
/// which file that is. An <see cref="IFortranIO"/> gives one for an
/// <c>OPEN</c> or an <c>INQUIRE</c>.
/// </summary>
/// <remarks>
/// <para>
/// A context asks it whether the file is there, has it opened, and
/// closes it, or deletes the file through it, when it is done. The
/// <see cref="FortranFile"/> it opens is read and written by the context
/// with nothing between, and is the context's to dispose before this is
/// closed.
/// </para>
/// <para>
/// It is one context's, used by one statement at a time, and need not be
/// safe for several threads. One that was closed may be given again for
/// a later statement of the same context.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranFileConnection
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
    /// unit's own with what that unit may do, and one that was closed may
    /// be given again for another file. Nor is a connection of a scratch
    /// file equivalent to any, itself among them.
    /// </remarks>
    /// <param name="other">A connection of the same context, which another <see cref="IFortranIO"/> may have given.</param>
    /// <returns>Whether the two are of one file; never, for one of another kind or of a scratch file.</returns>
    bool IsEquivalentTo(IFortranFileConnection other);

    /// <summary>Tells whether the file exists.</summary>
    /// <returns>Whether it exists.</returns>
    bool Exists();

    /// <summary>Opens the file as the request asked, and takes the unit's hold on it.</summary>
    /// <returns>The file, the caller's to dispose before this is closed.</returns>
    /// <exception cref="System.IO.IOException">The file cannot be opened; what a provider of files throws, a context turns into a status for the program.</exception>
    FortranFile Open();

    /// <summary>
    /// Ends the connection: lets go of the file where it was opened, once
    /// however often it is called. It is called for every connection
    /// given, one whose file was never opened among them.
    /// </summary>
    void Close();

    /// <summary>Deletes the file, for a <c>CLOSE</c> that says so, and ends the connection.</summary>
    /// <param name="programUnit">The program unit the <c>CLOSE</c> is in.</param>
    /// <exception cref="System.IO.IOException">The file cannot be deleted.</exception>
    void Delete(FortranProgramUnit programUnit);
}
