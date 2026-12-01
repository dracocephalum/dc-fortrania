// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What is done to the rules of a <see cref="DiskFileProvider"/> by way of
/// what the collection itself offers.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
static class DiskFileRuleCollectionExtensions
{
    /// <summary>
    /// Puts several rules after those there are, in the order given. Each
    /// is put there by itself, so an <c>OPEN</c> that is asking meanwhile
    /// may find some of them and not yet the rest.
    /// </summary>
    /// <param name="rules">The collection.</param>
    /// <param name="added">The rules, one after another or as a list.</param>
    public static void AddRange(this DiskFileRuleCollection rules, params IEnumerable<DiskFileRule> added)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(added);
        foreach (var rule in added)
        {
            rules.Add(rule);
        }
    }
}
