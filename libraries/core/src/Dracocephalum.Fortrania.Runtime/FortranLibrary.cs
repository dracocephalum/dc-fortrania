// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What every class the translator emits for a library derives from: the
/// library's context, and the making of a library over a context or on
/// the libraries it calls into. What a library computes, and what it keeps
/// between calls, is its own class's.
/// </summary>
/// <remarks>
/// What a library's class is, apart from any instance of it, its name and
/// its program units, is <see cref="FortranLibraryInfo"/>.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranLibrary : IFortranLibrary
{
    /// <summary>Initializes a new instance of the <see cref="FortranLibrary"/> class over a context, as a library that calls into no other is made.</summary>
    /// <param name="context">What the libraries of the program share. It is disposed by whoever made it, and the library is not to be used after that.</param>
    protected FortranLibrary(FortranContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Context = context;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FortranLibrary"/> class
    /// on the libraries it calls into, whose context is then its own.
    /// </summary>
    /// <param name="first">The first of the libraries it is made on.</param>
    /// <param name="others">The rest of them, none where it is made on one.</param>
    /// <exception cref="ArgumentException">
    /// One of them is of another context than the first: the libraries of
    /// a program are of one, which is what lets them share its files and
    /// units.
    /// </exception>
    protected FortranLibrary(FortranLibrary first, params ReadOnlySpan<FortranLibrary> others)
    {
        ArgumentNullException.ThrowIfNull(first);
        foreach (var other in others)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(others));
            }

            if (!ReferenceEquals(other.Context, first.Context))
            {
                throw new ArgumentException(
                    $"The library {other.GetType().Name} is of another context than {first.GetType().Name}, and the libraries of a program are of one.",
                    nameof(others));
            }
        }

        Context = first.Context;
    }

    /// <inheritdoc/>
    public FortranContext Context { get; }
}
