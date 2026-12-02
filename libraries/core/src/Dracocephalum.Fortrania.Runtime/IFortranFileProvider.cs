// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Decides what the name in an <c>OPEN</c> or <c>INQUIRE</c> statement
/// stands for. The translated code knows files by name and unit number
/// alone; this is where a name becomes something that holds bytes.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="FortranIO"/> holds providers by name, and its rules say
/// which gives a file; one is the default, which takes every file no rule
/// gives to another. A provider is never asked whether a file is its own:
/// what it is asked about, it answers. A unit keeps the provider that
/// opened its file, and a <c>CLOSE</c> that deletes goes to that one.
/// </para>
/// <para>
/// A provider may be asked by several contexts at once, on several
/// threads, wherever the <see cref="FortranIO"/> that holds it is given to
/// more than one.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranFileProvider
{
    /// <summary>
    /// Gets the name a rule gives files to the provider by, one of a kind
    /// among the providers of a <see cref="FortranIO"/>: the name of the
    /// provider's type unless it says another.
    /// </summary>
    string Name => GetType().Name;

    /// <summary>Tells whether the file exists.</summary>
    /// <param name="request">Which file, and which statement of which program asks.</param>
    /// <returns>Whether it exists.</returns>
    bool Exists(in FortranFileRequest request);

    /// <summary>
    /// Gives the name under which two names for one file are equal, so
    /// that a file already connected to a unit is found under any of them.
    /// Names are compared only between files of the same provider.
    /// </summary>
    /// <param name="request">Which file, and which statement of which program asks.</param>
    /// <returns>The name to compare by, with <see cref="string.Equals(string, string)"/>.</returns>
    string Identify(in FortranFileRequest request);

    /// <summary>
    /// Opens the file, or makes it, as the request's
    /// <see cref="FortranFileRequest.Status"/> says: one that has to be
    /// there, one that must not be, one made in place of what is there, one
    /// opened or made, or a scratch file with no name.
    /// </summary>
    /// <param name="request">Which file, and which statement of which program asks.</param>
    /// <returns>
    /// The file, for reading and writing, or for reading where it cannot be
    /// written. It is this opening's own: bytes that two contexts share
    /// are behind two of these.
    /// </returns>
    FortranFile Open(in FortranFileRequest request);

    /// <summary>Deletes a file that is not open.</summary>
    /// <param name="request">Which file, and which statement of which program asks.</param>
    void Delete(in FortranFileRequest request);
}
