// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a host has called when a unit of a context is closed:
/// <see cref="FortranIOContext.FileClosing"/>.
/// </summary>
/// <param name="closing">Which unit and which file, and the file to read while the call lasts.</param>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
delegate void FortranFileClosingHandler(in FortranFileClosing closing);
