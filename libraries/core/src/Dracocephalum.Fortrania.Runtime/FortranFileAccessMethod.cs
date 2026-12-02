// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>How a unit's records are reached, which an <c>OPEN</c> statement says with <c>ACCESS</c>.</summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranFileAccessMethod
{
    /// <summary>One record after another, which is what a statement that says nothing asks.</summary>
    Sequential,

    /// <summary>Any record by its number, each of the same length.</summary>
    Direct,
}
