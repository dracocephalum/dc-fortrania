// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Thrown where more calls through a procedure argument run one inside
/// another than the program's context allows,
/// <see cref="FortranContextOptions.CallbackDepth"/>: a search that calls a
/// function it was given, which starts a search that calls one it was
/// given, and so on without end, or deeper than its host provided for.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranCallbackDepthException : FortranRuntimeException
{
    /// <summary>Initializes a new instance of the <see cref="FortranCallbackDepthException"/> class.</summary>
    public FortranCallbackDepthException()
        : base("More calls through a procedure argument are running, one inside another, than the context allows.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranCallbackDepthException"/> class.</summary>
    /// <param name="message">The message.</param>
    public FortranCallbackDepthException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranCallbackDepthException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that led to this one.</param>
    public FortranCallbackDepthException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranCallbackDepthException"/> class.</summary>
    /// <param name="limit">How many such calls the context allows.</param>
    public FortranCallbackDepthException(int limit)
        : base($"More than {limit} calls through a procedure argument are running, one inside another. A context allows as many as its options say.") => Limit = limit;

    /// <summary>Gets how many such calls the context allows; zero when the exception was not made with it.</summary>
    public int Limit { get; }
}
