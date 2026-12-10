// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a context tells of a <c>PAUSE</c> statement its program has
/// reached, and takes the answer in: whether the program goes on.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranPausingEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="FortranPausingEventArgs"/> class.</summary>
    /// <param name="library">The library the program unit is of.</param>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="text">The digits or the characters the statement has after <c>PAUSE</c>; empty where it has none.</param>
    public FortranPausingEventArgs(FortranLibrary library, FortranProgramUnit programUnit, string text)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(programUnit);
        ArgumentNullException.ThrowIfNull(text);
        Library = library;
        ProgramUnit = programUnit;
        Text = text;
    }

    /// <summary>Gets the library whose program unit has paused.</summary>
    public FortranLibrary Library { get; }

    /// <summary>Gets the program unit the statement is in.</summary>
    public FortranProgramUnit ProgramUnit { get; }

    /// <summary>Gets the digits or the characters the statement has after <c>PAUSE</c>; empty where it has none.</summary>
    public string Text { get; }

    /// <summary>
    /// Gets or sets what the program is to do. It ends unless this is set
    /// to <see cref="FortranPauseResponse.Resume"/>; where several are
    /// told, the last to set it decides.
    /// </summary>
    public FortranPauseResponse Response { get; set; }
}
