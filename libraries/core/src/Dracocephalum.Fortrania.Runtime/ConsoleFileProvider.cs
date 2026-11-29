// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Gives the process's console for the units a program starts with: its
/// input for unit 5, its output for unit 6 and its error output for unit 0.
/// It takes the requests for those three and no request for a file, so it
/// may stand anywhere among the providers of a <see cref="FortranIO"/>.
/// </summary>
/// <remarks>
/// No <see cref="FortranIO"/> has one unless a host adds it: a context is
/// one of perhaps many in a process, and the console is the process's. It
/// keeps nothing, so one may serve any number of contexts; what several
/// of them write at once comes out a line at a time, in no promised order.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class ConsoleFileProvider : IFortranFileProvider
{
    /// <summary>
    /// Gets how the program's bytes stand for characters, on the way to the
    /// console and from it; UTF-8, of which ASCII is a part, unless set. A
    /// program written for another encoding, Latin-1 say, needs it said.
    /// </summary>
    public Encoding Encoding { get; init; } = Encoding.UTF8;

    /// <inheritdoc/>
    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit != FortranStandardUnit.None;

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request) => true;

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request) => request.StandardUnit.ToString();

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request) => request.StandardUnit switch
    {
        FortranStandardUnit.Input => new TextReaderFile(Console.In, Encoding),
        FortranStandardUnit.Output => new TextWriterFile(Console.Out, Encoding),
        FortranStandardUnit.Error => new TextWriterFile(Console.Error, Encoding),
        _ => throw new NotSupportedException("The console is given for the units a program starts with, and for no file."),
    };

    /// <inheritdoc/>
    public void Delete(in FortranFileRequest request)
    {
        // The console is not a file to delete.
    }
}
