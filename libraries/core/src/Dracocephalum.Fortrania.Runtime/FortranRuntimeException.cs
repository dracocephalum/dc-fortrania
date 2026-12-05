// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Thrown for what a translated program does or meets as it runs, which a
/// host that calls the runtime as it is meant to be called may still be
/// handed: a statement that fails with nothing to tell the program so, a
/// program that ends itself, calls that run one inside another past what
/// its context allows. A host catches this to catch all of them.
/// </summary>
/// <remarks>
/// What a host does wrong is not among them, and is thrown as the
/// platform's own: an argument that cannot be, an object used after it is
/// disposed. Nor is what a file's provider throws to say a file cannot be
/// had, which the context turns into a status for the program.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranRuntimeException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="FortranRuntimeException"/> class.</summary>
    protected FortranRuntimeException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranRuntimeException"/> class.</summary>
    /// <param name="message">The message.</param>
    protected FortranRuntimeException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranRuntimeException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that led to this one.</param>
    protected FortranRuntimeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
