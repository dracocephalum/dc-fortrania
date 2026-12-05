// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A condition on a request for a file, given to a <see cref="FortranIO"/>
/// under a name: which requests a rule that names it takes,
/// <see cref="FortranFileRule.Condition"/>.
/// </summary>
/// <param name="request">Which file, and which statement of which program asks.</param>
/// <returns>Whether the request is one to answer.</returns>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
delegate bool FortranFileRequestPredicate(in FortranFileRequest request);
