// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The providers of a <see cref="FortranIO"/>, in the order they are
/// asked. A request for a file goes to the first that can provide it.
/// </summary>
/// <remarks>
/// It may be changed while contexts are running, from any thread. A
/// statement that is asking when it changes is answered from the providers
/// as they were, and the next from the providers as they are.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranFileProviderCollection : IReadOnlyList<IFortranFileProvider>
{
    private readonly Lock _changing = new();

    // Never changed in place: a change puts a new array here, so that a
    // statement reading the old one reads it whole.
    private volatile IFortranFileProvider[] _providers;

    internal FortranFileProviderCollection(IFortranFileProvider[] providers) => _providers = providers;

    /// <inheritdoc/>
    public int Count => _providers.Length;

    /// <inheritdoc/>
    public IFortranFileProvider this[int index] => _providers[index];

    /// <summary>Adds a provider after all the others, to be asked last.</summary>
    /// <param name="provider">The provider.</param>
    public void Add(IFortranFileProvider provider) => Insert(int.MaxValue, provider);

    /// <summary>Adds a provider at a place among the others.</summary>
    /// <param name="index">The place it takes, counted from zero, which is asked first; the number of providers or more puts it last.</param>
    /// <param name="provider">The provider.</param>
    public void Insert(int index, IFortranFileProvider provider)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(provider);
        lock (_changing)
        {
            var before = _providers;
            var place = Math.Min(index, before.Length);
            var after = new IFortranFileProvider[before.Length + 1];
            before.AsSpan(0, place).CopyTo(after);
            after[place] = provider;
            before.AsSpan(place).CopyTo(after.AsSpan(place + 1));
            _providers = after;
        }
    }

    /// <summary>Takes a provider out. A unit whose file it opened stays connected, and is still closed and deleted through it.</summary>
    /// <param name="provider">The provider.</param>
    /// <returns>Whether it was there.</returns>
    public bool Remove(IFortranFileProvider provider)
    {
        lock (_changing)
        {
            var before = _providers;
            var place = Array.IndexOf(before, provider);
            if (place < 0)
            {
                return false;
            }

            var after = new IFortranFileProvider[before.Length - 1];
            before.AsSpan(0, place).CopyTo(after);
            before.AsSpan(place + 1).CopyTo(after.AsSpan(place));
            _providers = after;
            return true;
        }
    }

    /// <inheritdoc/>
    public IEnumerator<IFortranFileProvider> GetEnumerator() => ((IEnumerable<IFortranFileProvider>)_providers).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => _providers.GetEnumerator();

    // The first provider that takes a request, or none.
    internal IFortranFileProvider? Find(in FortranFileRequest request)
    {
        foreach (var provider in _providers)
        {
            if (provider.CanProvide(in request))
            {
                return provider;
            }
        }

        return null;
    }
}
