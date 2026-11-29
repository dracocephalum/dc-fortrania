// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a translated library is, apart from any program that runs it: the
/// class the translator emitted for it. There is one for a class in a
/// process, shared by every context, where an instance of the class is one
/// context's own.
/// </summary>
/// <remarks>
/// It never changes and may be read from any thread. Two of them are the
/// same library exactly when they are the same object.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranLibrary
{
    private static readonly ConcurrentDictionary<Type, FortranLibrary> Known = new();

    private FortranLibrary(Type type) => Type = type;

    /// <summary>Gets the class the translator emitted for the library.</summary>
    public Type Type { get; }

    /// <summary>Gets the library's name, which is its class's.</summary>
    public string Name => Type.Name;

    /// <summary>Gives the one description of a library there is in the process.</summary>
    /// <param name="type">The class the translator emitted for the library.</param>
    /// <returns>The same object each time it is asked for the same class.</returns>
    public static FortranLibrary Get(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Known.GetOrAdd(type, static type => new FortranLibrary(type));
    }

    /// <inheritdoc/>
    public override string ToString() => Name;
}
