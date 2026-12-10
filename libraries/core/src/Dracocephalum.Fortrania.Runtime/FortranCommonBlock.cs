// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.CompilerServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A common block of a program: storage that every program unit naming
/// the block shares, each laying it out with its own variables. A library
/// declares the blocks its units name, with the bytes they take of each,
/// when it is made; the storage is taken the first time a procedure uses
/// the block, as large as the most any library had declared by then, and
/// it is zero. From then on it never moves and never grows.
/// </summary>
/// <remarks>
/// Like the rest of what a context holds for its program, a block serves
/// one caller at a time and takes no lock.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class FortranCommonBlock
{
    // What a block's address is a multiple of, which serves any numeric
    // type.
    private const int Alignment = 16;

    private readonly FortranHeapContext _heap;
    private byte* _address;
    private string _largestDeclarer = string.Empty;

    // What stores the block's first values, run once when its storage is
    // taken, and the block data subprogram it was written from.
    private Action? _storeInitialValues;
    private string? _initialValuesFrom;

    internal FortranCommonBlock(FortranHeapContext heap, string scope, string name)
    {
        _heap = heap;
        Scope = scope;
        Name = name;
    }

    /// <summary>Gets what the block's name is known within: the project whose libraries share it.</summary>
    public string Scope { get; }

    /// <summary>Gets the block's name, in upper case; empty for blank common.</summary>
    public string Name { get; }

    /// <summary>Gets the bytes of the block: the most any library has declared, which is what it has once its storage is taken.</summary>
    public long Size { get; private set; }

    /// <summary>Gets the address of the block's first byte, or null while no procedure has used the block.</summary>
    public byte* Address => _address;

    /// <summary>Takes the block's storage where it has none yet. Its bytes are zero.</summary>
    /// <returns>The address of the block's first byte, which never changes.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public byte* Allocate()
    {
        if (_address == null)
        {
            _address = _heap.Allocate(FortranHeapUsage.CommonBlocks, Size, Alignment);

            // The address is set first: what stores the values asks for it.
            var store = _storeInitialValues;
            _storeInitialValues = null;
            store?.Invoke();
        }

        return _address;
    }

    /// <summary>
    /// Gives the block what stores its first values, those a block data
    /// subprogram has for it. It is run once, when the block's storage is
    /// taken, on storage that is zero.
    /// </summary>
    /// <param name="source">The block data subprogram, by a name that is the same for every library of its class.</param>
    /// <param name="store">What stores the values.</param>
    /// <exception cref="InvalidOperationException">
    /// Another block data subprogram gives the block its first values, or
    /// the block has its storage already and so will not be given these.
    /// </exception>
    /// <remarks>A second library of a class brings the values the first brought, and is given no say.</remarks>
    public void SetInitialValues(string source, Action store)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(store);
        if (_initialValuesFrom == source)
        {
            return;
        }

        var block = Name.Length == 0 ? "Blank common" : $"The common block {Name}";
        if (_initialValuesFrom is not null)
        {
            throw new InvalidOperationException(
                $"{block} of {Scope} is given its first values by {_initialValuesFrom}, and {source} would give them too. A block has them from one block data subprogram.");
        }

        if (_address != null)
        {
            throw new InvalidOperationException(
                $"{block} of {Scope} has its storage, and {source} comes with its first values, which it would never be given. "
                + "Make the library before any procedure that uses the block runs.");
        }

        _initialValuesFrom = source;
        _storeInitialValues = store;
    }

    // A library says how many bytes its units take of the block. One that
    // takes no more than the block has joins it, before its storage is
    // taken or after; one that takes more makes the block larger while it
    // has no storage, and is refused once it has.
    internal void Declare(long size, string library)
    {
        if (size <= Size)
        {
            return;
        }

        if (_address != null)
        {
            var block = Name.Length == 0 ? "Blank common" : $"The common block {Name}";
            throw new InvalidOperationException(
                $"{block} of {Scope} has its storage, {Size} bytes as {_largestDeclarer} declares it, and the library {library} declares it with {size}. "
                + "Storage that is in use cannot grow: make the library before any procedure that uses the block runs.");
        }

        Size = size;
        _largestDeclarer = library;
    }
}
