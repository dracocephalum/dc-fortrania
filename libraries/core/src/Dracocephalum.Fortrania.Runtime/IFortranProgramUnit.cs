// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Marks the class that stands for a program unit of a translated library.
/// The translator emits one for every program unit, nested in the
/// library's class under <c>ProgramUnits</c> and named as the method the
/// unit became; it has no members and no instance is ever made of it. A
/// statement that names a unit or a file passes its type, and
/// <see cref="FortranProgramUnit.Get"/> gives what the type says.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranProgramUnit
{
}
