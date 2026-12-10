// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Thrown where the FORTRAN program ends itself with <c>STOP</c>, so that a
/// program hosting the translated code is not ended with it.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranStopException : FortranRuntimeException
{
    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class.</summary>
    public FortranStopException()
        : this(0)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class.</summary>
    /// <param name="message">The message.</param>
    public FortranStopException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that led to this one.</param>
    public FortranStopException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class.</summary>
    /// <param name="exitCode">The code the program ends with.</param>
    public FortranStopException(int exitCode)
        : base("The FORTRAN program stopped.") => ExitCode = exitCode;

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class for a statement of a program unit.</summary>
    /// <param name="library">The library the program unit is of.</param>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="exitCode">The code the program ends with.</param>
    public FortranStopException(FortranLibrary library, FortranProgramUnit programUnit, int exitCode)
        : this(exitCode)
    {
        Library = library;
        ProgramUnit = programUnit;
    }

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class for a statement of a program unit that has characters after it.</summary>
    /// <param name="library">The library the program unit is of.</param>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="exitCode">The code the program ends with.</param>
    /// <param name="text">The characters the statement has after <c>STOP</c> or <c>PAUSE</c>, as translated code has them, in UTF-8.</param>
    public FortranStopException(FortranLibrary library, FortranProgramUnit programUnit, int exitCode, ReadOnlySpan<byte> text)
        : this(exitCode, text)
    {
        Library = library;
        ProgramUnit = programUnit;
    }

    /// <summary>Initializes a new instance of the <see cref="FortranStopException"/> class for a statement that has characters after it.</summary>
    /// <param name="exitCode">The code the program ends with.</param>
    /// <param name="text">The characters the statement has after <c>STOP</c> or <c>PAUSE</c>, as translated code has them, in UTF-8.</param>
    public FortranStopException(int exitCode, ReadOnlySpan<byte> text)
        : this(exitCode) => Text = System.Text.Encoding.UTF8.GetString(text);

    /// <summary>Gets the code the program ends with; zero when the statement gave none.</summary>
    public int ExitCode { get; }

    /// <summary>
    /// Gets why the program ended: by <c>STOP</c> unless said otherwise.
    /// One that ended at a <c>PAUSE</c> did not come to its end, whatever
    /// its <see cref="ExitCode"/>, which is zero as the reference
    /// compiler has it.
    /// </summary>
    public FortranStopReason Reason { get; init; }

    /// <summary>Gets the library whose program unit ended the program, or <see langword="null"/> where the exception was not made for a statement: by <c>CALL EXIT</c>, or by a host.</summary>
    public FortranLibrary? Library { get; }

    /// <summary>Gets the program unit the statement that ended the program is in, or <see langword="null"/> where <see cref="Library"/> is.</summary>
    public FortranProgramUnit? ProgramUnit { get; }

    /// <summary>Gets the characters the statement has after <c>STOP</c> or <c>PAUSE</c>, or <see langword="null"/> where it has none or has digits, which are the <see cref="ExitCode"/>.</summary>
    public string? Text { get; }
}
