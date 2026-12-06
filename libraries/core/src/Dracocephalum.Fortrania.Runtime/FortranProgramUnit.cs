// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program unit of a translated library is, apart from any program
/// that runs it: its library and its name. The translator emits a class
/// of this kind for every program unit, nested in the library's class
/// under <c>ProgramUnits</c> and named as the method the unit became. The
/// class holds the one instance there is of it, which a statement that
/// names a unit or a file passes, so that whoever the statement reaches
/// can tell where it came from.
/// </summary>
/// <remarks>
/// <para>
/// It never changes and may be read from any thread. The one instance is
/// made when its class is first used and shared by every context, so two
/// are the same program unit exactly when they are the same object, and it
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
abstract class FortranProgramUnit
{
    /// <summary>The name of the class, nested in a library's, that holds the classes of its program units.</summary>
    public const string ContainerName = "ProgramUnits";

    /// <summary>The name of the field of a program unit's class that holds its one instance.</summary>
    public const string InstanceName = "Value";

    private FortranLibraryInfo? _library;

    /// <summary>Initializes a new instance of the <see cref="FortranProgramUnit"/> class, which a program unit's own class does once.</summary>
    protected FortranProgramUnit()
    {
    }

    /// <summary>Gets the library the program unit is of.</summary>
    /// <exception cref="InvalidOperationException">The class is not nested as the translator nests a program unit's.</exception>
    public FortranLibraryInfo Library => _library ??= ReadLibrary();

    /// <summary>Gets the name of the method the program unit became, as a stack trace shows it: its FORTRAN name, unless the translation's settings name methods otherwise.</summary>
    public string Name => GetType().Name;

    /// <inheritdoc/>
    public override string ToString() => $"{Library.Name}.{Name}";

    // A program unit's class is nested in the one that holds them all, and
    // that one in the library's.
    private FortranLibraryInfo ReadLibrary() =>
        GetType().DeclaringType is { Name: ContainerName, DeclaringType: { } library }
            ? FortranLibraryInfo.Get(library)
            : throw new InvalidOperationException($"{GetType()} is not nested in a library's {ContainerName} as a program unit's class is.");
}
