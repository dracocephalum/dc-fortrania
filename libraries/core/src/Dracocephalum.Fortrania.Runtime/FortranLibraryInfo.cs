// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a translated library is, apart from any program that runs it: the
/// class the translator emitted for it. There is one for a class in a
/// process, shared by every context, where an instance of the class is one
/// context's own.
/// </summary>
/// <remarks>
/// An instance of the class, a library as one program has it, is a
/// <see cref="FortranLibrary"/>. It never changes and may be read from any thread. Two of them are the
/// same library exactly when they are the same object.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranLibraryInfo
{
    private static readonly ConcurrentDictionary<Type, FortranLibraryInfo> Known = new();

    private IReadOnlyList<FortranProgramUnit>? _programUnits;

    private FortranLibraryInfo(Type type) => Type = type;

    /// <summary>Gets the class the translator emitted for the library.</summary>
    public Type Type { get; }

    /// <summary>Gets the library's name, which is its class's.</summary>
    public string Name => Type.Name;

    /// <summary>
    /// Gets the library's program units, by name. They are read from the
    /// classes nested in the library's the first time this is asked for,
    /// which makes the instance of each that no statement has made yet; a
    /// class that is no translated library has none.
    /// </summary>
    public IReadOnlyList<FortranProgramUnit> ProgramUnits => _programUnits ??= ReadProgramUnits();

    /// <summary>Gives the one description of a library there is in the process.</summary>
    /// <param name="type">The class the translator emitted for the library.</param>
    /// <returns>The same object each time it is asked for the same class.</returns>
    public static FortranLibraryInfo Get(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Known.GetOrAdd(type, static type => new FortranLibraryInfo(type));
    }

    /// <inheritdoc/>
    public override string ToString() => Name;

    private FortranProgramUnit[] ReadProgramUnits()
    {
        const BindingFlags Nested = BindingFlags.Public | BindingFlags.NonPublic;
        if (Type.GetNestedType(FortranProgramUnit.ContainerName, Nested) is not { } container)
        {
            return [];
        }

        var units = new List<FortranProgramUnit>();
        foreach (var type in container.GetNestedTypes(Nested))
        {
            if (type.IsSubclassOf(typeof(FortranProgramUnit))
                && type.GetField(FortranProgramUnit.InstanceName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is FortranProgramUnit unit)
            {
                units.Add(unit);
            }
        }

        units.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        return [.. units];
    }
}
