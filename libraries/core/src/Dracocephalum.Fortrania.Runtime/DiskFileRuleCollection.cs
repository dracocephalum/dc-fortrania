// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The rules of a <see cref="DiskFileProvider"/>, in the order they are
/// asked: a file is treated by the first that takes it.
/// </summary>
/// <remarks>
/// It may be read and changed from several threads at once, while
/// contexts run: a change puts a whole new list in place of the old, and
/// an <c>OPEN</c> that is asking reads the one it began with. A file a
/// unit is connected to is treated as the rule said that took it when it
/// was opened, whatever the rules are by then.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class DiskFileRuleCollection : IReadOnlyList<DiskFileRule>
{
    private readonly Lock _changing = new();

    // Never changed in place: a change puts a new array here.
    private volatile DiskFileRule[] _rules = [];

    internal DiskFileRuleCollection()
    {
    }

    /// <inheritdoc/>
    public int Count => _rules.Length;

    /// <inheritdoc/>
    public DiskFileRule this[int index] => _rules[index];

    /// <summary>Puts a rule after those there are, so that it is asked last.</summary>
    /// <param name="rule">The rule.</param>
    public void Add(DiskFileRule rule) => Insert(int.MaxValue, rule);

    /// <summary>
    /// Puts several rules after those there are, in the order given, as
    /// one change: an <c>OPEN</c> that is asking meanwhile finds either
    /// none of them or all.
    /// </summary>
    /// <param name="rules">The rules, one after another or as a list.</param>
    public void AddRange(params IEnumerable<DiskFileRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        lock (_changing)
        {
            var all = new List<DiskFileRule>(_rules);
            foreach (var rule in rules)
            {
                ArgumentNullException.ThrowIfNull(rule, nameof(rules));
                all.Add(rule);
            }

            _rules = [.. all];
        }
    }

    /// <summary>Puts a rule at a place among those there are.</summary>
    /// <param name="index">The place, counted from none; past the last is the end.</param>
    /// <param name="rule">The rule.</param>
    public void Insert(int index, DiskFileRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        lock (_changing)
        {
            var rules = new List<DiskFileRule>(_rules);
            rules.Insert(Math.Min(index, rules.Count), rule);
            _rules = [.. rules];
        }
    }

    /// <summary>Takes a rule out.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it was there.</returns>
    public bool Remove(DiskFileRule rule)
    {
        lock (_changing)
        {
            var rules = new List<DiskFileRule>(_rules);
            var removed = rules.Remove(rule);
            _rules = [.. rules];
            return removed;
        }
    }

    /// <summary>Takes every rule out.</summary>
    public void Clear()
    {
        lock (_changing)
        {
            _rules = [];
        }
    }

    /// <inheritdoc/>
    public IEnumerator<DiskFileRule> GetEnumerator() => ((IEnumerable<DiskFileRule>)_rules).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // The first rule that takes the request; none where none does.
    internal DiskFileRule? Find(in FortranFileRequest request)
    {
        foreach (var rule in _rules)
        {
            if (rule.Condition(in request))
            {
                return rule;
            }
        }

        return null;
    }
}
