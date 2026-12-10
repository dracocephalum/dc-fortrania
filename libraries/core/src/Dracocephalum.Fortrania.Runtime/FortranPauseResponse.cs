// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>What is to become of a program that has reached a <c>PAUSE</c> statement.</summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranPauseResponse
{
    /// <summary>The program ends there, which is what happens where nothing answers.</summary>
    Stop,

    /// <summary>The program goes on with the statement after.</summary>
    Resume,
}
