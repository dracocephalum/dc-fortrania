// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Which of the units a program starts with a request is for, where it is
/// for one: the keyboard, the screen or the error output, which have no
/// file name and are connected before the program's first statement.
/// </summary>
/// <remarks>
/// No request is made for one yet: the runtime gives the three what a
/// context's <see cref="FortranIOContext.Input"/>,
/// <see cref="FortranIOContext.Output"/> and
/// <see cref="FortranIOContext.Error"/> say. It is part of a request so
/// that a provider written today is asked the same way when they are.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranStandardUnit
{
    /// <summary>The request is for a file, named or scratch.</summary>
    None,

    /// <summary>The keyboard, unit 5.</summary>
    Input,

    /// <summary>The screen, unit 6.</summary>
    Output,

    /// <summary>The error output, unit 0.</summary>
    Error,
}
