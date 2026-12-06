// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A translated library as one program has it: an instance of a class the
/// translator emitted, made over a context. It is what every such
/// instance is, whatever its class, for code that holds libraries of
/// several classes; <see cref="IFortranLibrary{TSelf}"/> adds how a
/// context makes one of a class.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranLibrary
{
    /// <summary>Gets the context of the program the library is part of.</summary>
    FortranContext Context { get; }
}
