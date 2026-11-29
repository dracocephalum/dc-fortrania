// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a program unit of a translated library is, apart from any program
/// that runs it: its library and its name. The translator emits one, held
/// by a static field, for each program unit that has a statement naming a
/// unit or a file, and that statement passes it, so that whoever the
/// statement reaches can tell where it came from.
/// </summary>
/// <remarks>
/// <para>
/// It never changes and may be read from any thread. It is shared by every
/// context, so it says nothing of which program is running: that is the
/// context's to say.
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
    /// <summary>Initializes a new instance of the <see cref="FortranProgramUnit"/> class.</summary>
    /// <param name="library">The class the translator emitted for the library the program unit is of.</param>
    /// <param name="name">The name of the method the program unit became, which is its FORTRAN name unless the translation's settings name methods otherwise.</param>
    public FortranProgramUnit(Type library, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Library = FortranLibrary.Get(library);
        Name = name;
    }

    /// <summary>Gets the library the program unit is of.</summary>
    public FortranLibrary Library { get; }

    /// <summary>Gets the name of the method the program unit became, as a stack trace shows it.</summary>
    public string Name { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Library.Name}.{Name}";
}
