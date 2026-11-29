// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program unit of a translated library is, apart from any program
/// that runs it: its library and its name. It is read from the class the
/// translator emits to stand for the unit, the first time it is asked for,
/// so a program that never asks makes none.
/// </summary>
/// <remarks>
/// <para>
/// It never changes and may be read from any thread. There is one for a
/// program unit in a process, shared by every context, so two of them are
/// the same program unit exactly when they are the same object, and it
/// says nothing of which program is running: that is the context's to say.
/// </para>
/// <para>
/// The word unit alone is, in this runtime, the number of an open file.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranProgramUnit
{
    /// <summary>The name of the class, nested in a library's, that holds the classes of its program units.</summary>
    public const string ContainerName = "ProgramUnits";

    private static readonly ConcurrentDictionary<Type, FortranProgramUnit> Known = new();

    private FortranProgramUnit(Type type, FortranLibrary library)
    {
        Type = type;
        Library = library;
    }

    /// <summary>Gets the class that stands for the program unit.</summary>
    public Type Type { get; }

    /// <summary>Gets the library the program unit is of.</summary>
    public FortranLibrary Library { get; }

    /// <summary>Gets the name of the method the program unit became, as a stack trace shows it: its FORTRAN name, unless the translation's settings name methods otherwise.</summary>
    public string Name => Type.Name;

    /// <summary>Gives what a program unit is, from the class that stands for it.</summary>
    /// <param name="type">The class the translator emitted for the program unit, which a statement of it passes.</param>
    /// <returns>The same object each time it is asked for the same class.</returns>
    /// <exception cref="ArgumentException"><paramref name="type"/> is not such a class.</exception>
    public static FortranProgramUnit Get(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Known.TryGetValue(type, out var known) ? known : Known.GetOrAdd(type, Read(type));
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Library.Name}.{Name}";

    // A program unit's class is nested in the one that holds them all, and
    // that one in the library's.
    private static FortranProgramUnit Read(Type type)
    {
        if (!typeof(IFortranProgramUnit).IsAssignableFrom(type)
            || type.DeclaringType is not { Name: ContainerName, DeclaringType: { } library })
        {
            throw new ArgumentException($"{type} does not stand for a program unit of a translated library.", nameof(type));
        }

        return new FortranProgramUnit(type, FortranLibrary.Get(library));
    }
}
