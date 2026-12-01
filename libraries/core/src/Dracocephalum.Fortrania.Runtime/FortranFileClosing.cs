// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A unit of a context being closed, as a host's handler of
/// <see cref="FortranIOContext.FileClosing"/> is told of it: which unit,
/// which file, by which statement, and the file itself to read while the
/// call lasts. It is a value passed by reference, so a <c>CLOSE</c>
/// allocates nothing for it.
/// </summary>
/// <remarks>
/// It is good for the call and no longer: the file is closed when the
/// handler returns, and a stream taken from it is then of no use.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
readonly struct FortranFileClosing
{
    private readonly FortranFile _file;

    internal FortranFileClosing(FortranIOContext io, FortranProgramUnit? programUnit, int unit, string name, bool isScratch, bool isDeleting, FortranFile file)
    {
        IO = io;
        ProgramUnit = programUnit;
        Unit = unit;
        Name = name;
        IsScratch = isScratch;
        IsDeleting = isDeleting;
        _file = file;
    }

    /// <summary>Gets the context's input and output, whose unit is closed.</summary>
    public FortranIOContext IO { get; }

    /// <summary>Gets the context, where the input and output belong to one.</summary>
    public FortranContext? Context => IO.Context;

    /// <summary>
    /// Gets the program unit whose statement closes the unit: a
    /// <c>CLOSE</c>, or an <c>OPEN</c> that connects the unit to another
    /// file. None where the unit is closed because the context is disposed.
    /// </summary>
    public FortranProgramUnit? ProgramUnit { get; }

    /// <summary>Gets the unit number.</summary>
    public int Unit { get; }

    /// <summary>Gets the name the file was opened by; empty for a scratch file, which has none.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the file is a scratch file, which is gone when its unit is closed.</summary>
    public bool IsScratch { get; }

    /// <summary>Gets a value indicating whether the file is gone with the closing: <c>STATUS='DELETE'</c>, or a scratch file.</summary>
    public bool IsDeleting { get; }

    /// <summary>
    /// Gets a value indicating whether no other unit, of this context or
    /// another, is connected to what is behind the file, as far as its
    /// provider says: the file is then as whoever wrote it left it.
    /// </summary>
    public bool IsLastUnit => !_file.HasOtherConnections;

    /// <summary>Gets the bytes the file holds.</summary>
    public long Length => _file.Length;

    /// <summary>
    /// Gives what the file holds as a stream to read, from its start,
    /// whatever the program last did with the unit. The stream is good
    /// until the handler returns.
    /// </summary>
    /// <returns>The stream.</returns>
    /// <exception cref="System.ArgumentException">The file takes bytes only in the order they come.</exception>
    public Stream OpenRead() => new FortranFileStream(_file, leaveOpen: true);
}
